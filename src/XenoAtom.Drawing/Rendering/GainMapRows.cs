// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Applies a gain map or HDR highlight roll-off to the rows of a level. If there is enough to do, the thread pool helps.</summary>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
internal sealed unsafe class GainMapRows(int costPerHelper = SharedWork.DefaultCostPerHelper) : SharedWork(maxHelpers: 0, costPerHelper)
{
    private const int RowsPerChunk = 16;

    // One for each thread, keeping row buffers across frames so moving headroom allocates nothing.
    private Worker[] _workers = [new()];
    private int[] _x0s = [];
    private int[] _x1s = [];
    private float[] _fxs = [];

    private GainMapApplyContext _context;
    private ImagePixels _rollOffBase;
    private Vector4 _rollOffParams;
    private bool _isRollOff;
    private int _paddedWidth;
    private byte* _destination;

    /// <summary>Applies a gain map to one level of the base image, and returns when all rows are written.</summary>
    public void Apply(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMapping mapping,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight,
        Span<byte> destination)
    {
        var (bw, bh) = (baseLevel.Size.Width, baseLevel.Size.Height);
        var paddedWidth = (bw + 3) & ~3;
        var context = GainMapApplyContext.Create(baseLevel, mapLevel, mapping, metadata, baseFormat, weight);
        EnsureLength(ref _x0s, paddedWidth);
        EnsureLength(ref _x1s, paddedWidth);
        EnsureLength(ref _fxs, paddedWidth);
        GainMapKernels.FillHorizontalCoords(bw, mapLevel.Size.Width, mapping.OriginX, mapping.ScaleX,
            _x0s.AsSpan(0, paddedWidth), _x1s.AsSpan(0, paddedWidth), _fxs.AsSpan(0, paddedWidth));

        _context = context;
        _isRollOff = false;
        Run(bw, bh, paddedWidth, context.IsUniformChannel && context.IsAllUnitGamma ? 4L : 12L, destination);
    }

    /// <summary>Applies HDR highlight roll-off to one level of an HDR bitmap, and returns when all rows are written.</summary>
    public void ApplyRollOff(in ImagePixels baseLevel, double headroom, double peakLuminance, Span<byte> destination)
    {
        var (bw, bh) = (baseLevel.Size.Width, baseLevel.Size.Height);
        _rollOffBase = baseLevel;
        _rollOffParams = GainMapFormula.GetRollOffParameters(headroom, peakLuminance);
        _isRollOff = true;
        Run(bw, bh, (bw + 3) & ~3, costOfPixel: 4L, destination);
    }

    private void Run(int bw, int bh, int paddedWidth, long costOfPixel, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, checked(bw * bh * 8), nameof(destination));
        var chunkCount = (bh + RowsPerChunk - 1) / RowsPerChunk;
        var helperCount = GetHelperCount(chunkCount, (long)bw * bh * costOfPixel / 10);
        while (_workers.Length <= helperCount)
        {
            ObjectArray.Add(ref _workers, new());
        }
        foreach (var worker in _workers)
        {
            worker.Prepare(paddedWidth);
        }

        _paddedWidth = paddedWidth;
        fixed (byte* dst = destination)
        {
            _destination = dst;
            try
            {
                DoAll(chunkCount, helperCount);
            }
            finally
            {
                _context = default;
                _rollOffBase = default;
                _isRollOff = false;
                _destination = null;
            }
        }
    }

    protected override void Work(int chunk, int worker)
    {
        var baseLevel = _isRollOff ? _rollOffBase : _context.BaseLevel;
        var bw = baseLevel.Size.Width;
        var bh = baseLevel.Size.Height;
        var yStart = chunk * RowsPerChunk;
        var yEnd = Math.Min(yStart + RowsPerChunk, bh);
        var dstStride = bw * 8;
        var offset = (nint)yStart * dstStride;
        var length = (yEnd - yStart) * dstStride;
        var dstRows = new Span<byte>(_destination + offset, length);
        if (_isRollOff)
        {
            GainMapKernels.ApplyRollOffRows(
                _rollOffBase,
                _rollOffParams,
                _workers[worker].BaseRow.AsSpan(0, _paddedWidth),
                yStart,
                yEnd,
                dstRows);
            return;
        }
        GainMapKernels.ApplyRows(
            _context,
            _x0s.AsSpan(0, _paddedWidth),
            _x1s.AsSpan(0, _paddedWidth),
            _fxs.AsSpan(0, _paddedWidth),
            _workers[worker].BaseRow.AsSpan(0, _paddedWidth),
            yStart,
            yEnd,
            dstRows);
    }

    private static void EnsureLength<T>(ref T[] array, int length)
    {
        if (array.Length < length)
        {
            array = GC.AllocateUninitializedArray<T>(length);
        }
    }

    private sealed class Worker
    {
        public Vector4[] BaseRow = [];

        public void Prepare(int width) => EnsureLength(ref BaseRow, width);
    }
}
