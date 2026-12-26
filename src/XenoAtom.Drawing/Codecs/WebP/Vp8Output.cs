// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Takes the macroblocks of an image row by row, makes their edges smooth, and writes rows of colors as soon as they do not change any more.</summary>
/// <remarks>
/// A row of macroblocks is in memory with the last rows of pixels before it. Its edges change up to three of these, and the colors of a pixel need
/// samples of the row below, so the last rows wait until the next ones are there.
/// </remarks>
internal sealed class Vp8Output : IDisposable
{
    private const int BlockSize = Vp8Decoder.BlockSize;

    // How many rows of pixels come before the macroblocks, of which only the last ones are used.
    private const int RowsBefore = BlockSize;

    // How many rows wait for the filter of the next macroblocks, and how many for their samples
    private const int FilterRowCount = 8;
    private const int SampleRowCount = 1;

    // The place of the first sample of a color difference in its row
    private const int ColorStart = 8;

    private readonly Size32 _size;
    private readonly int _columnCount;
    private readonly int _stride;
    private readonly int _colorStride;
    private readonly byte[] _y;
    private readonly byte[] _u;
    private readonly byte[] _v;

    // How each macroblock of the current row is filtered
    private readonly (Vp8LoopFilter.Strength Strength, bool HasInnerEdges)[] _filters;
    private readonly int _delay;
    private readonly bool _isSimple;
    private int _rowCount;

    /// <summary>Allocates the rows.</summary>
    /// <param name="size">The size of the image.</param>
    /// <param name="isFiltered">Whether any edge is filtered.</param>
    /// <param name="isSimple">Whether only the brightness is filtered.</param>
    public Vp8Output(Size32 size, bool isFiltered, bool isSimple)
    {
        _size = size;
        _columnCount = Vp8Decoder.GetBlockCount(size.Width);
        _isSimple = isSimple;
        _delay = isFiltered ? FilterRowCount : 0;
        _stride = _columnCount * BlockSize;
        _colorStride = _columnCount * BlockSize / 2 + 2 * ColorStart;
        _y = ArrayPool<byte>.Shared.Rent(_stride * (RowsBefore + BlockSize));
        _u = ArrayPool<byte>.Shared.Rent(_colorStride * (RowsBefore + BlockSize) / 2);
        _v = ArrayPool<byte>.Shared.Rent(_colorStride * (RowsBefore + BlockSize) / 2);
        _filters = ArrayPool<(Vp8LoopFilter.Strength, bool)>.Shared.Rent(_columnCount);
    }

    /// <summary>Takes the pixels of the next macroblock of the current row.</summary>
    /// <param name="column">Its number.</param>
    /// <param name="block">The buffer with its pixels.</param>
    /// <param name="strength">How its edges are filtered. They are not if the limit is 0.</param>
    /// <param name="hasInnerEdges">Whether the edges inside of it are filtered too.</param>
    public void AddBlock(int column, ReadOnlySpan<byte> block, Vp8LoopFilter.Strength strength, bool hasInnerEdges)
    {
        ref var from = ref MemoryMarshal.GetReference(block[..Vp8Decoder.BufferLength]);
        ref var toY = ref MemoryMarshal.GetReference(_y.AsSpan(RowsBefore * _stride + column * BlockSize, (BlockSize - 1) * _stride + BlockSize));
        for (var y = 0; y < BlockSize; y++)
        {
            Vector128.LoadUnsafe(ref from, (nuint)(Vp8Decoder.StartY + y * Vp8Predictor.Stride)).StoreUnsafe(ref toY, (nuint)(y * _stride));
        }

        var colorStart = GetColorStart(0) + column * BlockSize / 2;
        var colorLength = (BlockSize / 2 - 1) * _colorStride + BlockSize / 2;
        ref var toU = ref MemoryMarshal.GetReference(_u.AsSpan(colorStart, colorLength));
        ref var toV = ref MemoryMarshal.GetReference(_v.AsSpan(colorStart, colorLength));
        for (var y = 0; y < BlockSize / 2; y++)
        {
            var row = y * Vp8Predictor.Stride;
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref toU, y * _colorStride), Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref from, Vp8Decoder.StartU + row)));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref toV, y * _colorStride), Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref from, Vp8Decoder.StartV + row)));
        }
        _filters[column] = (strength, hasInnerEdges);
    }

    /// <summary>Filters the current row of macroblocks, writes the rows of pixels that are finished, and goes to the next one.</summary>
    /// <param name="row">The number of the row of macroblocks.</param>
    /// <param name="alpha">The alpha of all pixels of the image, or nothing if they are opaque.</param>
    /// <param name="sink">Where the pixels go, as red, green, blue and alpha.</param>
    public void EndRow(int row, ReadOnlySpan<byte> alpha, RowSink sink)
    {
        if (_delay > 0)
        {
            for (var column = 0; column < _columnCount; column++)
            {
                if (_filters[column].Strength.Limit > 0)
                {
                    Filter(column, row);
                }
            }
        }

        var end = (row + 1) * BlockSize;
        end = end >= _size.Height ? _size.Height : end - _delay - SampleRowCount;
        WriteRows(row, end, alpha, sink);

        // Keep the rows that the next ones need.
        const int KeptRowCount = FilterRowCount + 2 * SampleRowCount;
        _y.AsSpan((RowsBefore + BlockSize - KeptRowCount) * _stride, KeptRowCount * _stride).CopyTo(_y.AsSpan((RowsBefore - KeptRowCount) * _stride));
        foreach (var plane in (ReadOnlySpan<byte[]>)[_u, _v])
        {
            plane.AsSpan((RowsBefore + BlockSize - KeptRowCount) / 2 * _colorStride, KeptRowCount / 2 * _colorStride).CopyTo(plane.AsSpan((RowsBefore - KeptRowCount) / 2 * _colorStride));
        }
    }

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_y);
        ArrayPool<byte>.Shared.Return(_u);
        ArrayPool<byte>.Shared.Return(_v);
        ArrayPool<(Vp8LoopFilter.Strength, bool)>.Shared.Return(_filters);
    }

    // The place of the first sample in a row of color differences, which starts with the first row of the macroblocks
    private int GetColorStart(int y) => (RowsBefore / 2 + y) * _colorStride + ColorStart;

    private void WriteRows(int row, int end, ReadOnlySpan<byte> alpha, RowSink sink)
    {
        var colorWidth = (_size.Width + 1) / 2;
        var colorHeight = (_size.Height + 1) / 2;
        var firstColorRow = row * BlockSize / 2;
        for (; _rowCount < end; _rowCount++)
        {
            // The rows of color differences above and below the row of pixels. At the ends of the image, both are the same.
            var near = _rowCount / 2;
            var far = Math.Clamp((_rowCount & 1) == 0 ? near - 1 : near + 1, 0, colorHeight - 1);
            Vp8Colors.Convert(_y.AsSpan((RowsBefore + _rowCount - row * BlockSize) * _stride, _stride),
                GetColorRow(_u, near), GetColorRow(_u, far), GetColorRow(_v, near), GetColorRow(_v, far),
                alpha.IsEmpty ? default : alpha.Slice(_rowCount * _size.Width, _size.Width), sink.GetRow());
            sink.EndRow();
        }

        // One more sample at both ends, which repeats the last one. Nothing else needs those that are overwritten, because the row is finished.
        ReadOnlySpan<byte> GetColorRow(byte[] plane, int y)
        {
            var samples = plane.AsSpan(GetColorStart(y - firstColorRow) - 1, _columnCount * BlockSize / 2 + 2);
            samples[0] = samples[1];
            samples[colorWidth + 1] = samples[colorWidth];
            return samples;
        }
    }

    // First the vertical edges and then the horizontal ones, each time beginning with the one to the macroblock before.
    private void Filter(int column, int row)
    {
        var (strength, hasInnerEdges) = _filters[column];
        var outerStrength = strength.ForOuterEdge;
        var stride = _stride;
        ref var y = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_y), RowsBefore * stride + column * BlockSize);
        if (_isSimple)
        {
            if (column > 0)
            {
                Vp8LoopFilter.FilterColumnsSimple(ref y, stride, outerStrength.Limit);
            }
            for (var i = 4; hasInnerEdges && i < BlockSize; i += 4)
            {
                Vp8LoopFilter.FilterColumnsSimple(ref Unsafe.Add(ref y, i), stride, strength.Limit);
            }
            if (row > 0)
            {
                Vp8LoopFilter.FilterRowsSimple(ref y, stride, outerStrength.Limit);
            }
            for (var i = 4; hasInnerEdges && i < BlockSize; i += 4)
            {
                Vp8LoopFilter.FilterRowsSimple(ref Unsafe.Add(ref y, i * stride), stride, strength.Limit);
            }
            return;
        }

        // The two color differences are filtered together.
        var colorStride = _colorStride;
        var colorStart = GetColorStart(0) + column * BlockSize / 2;
        ref var u = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_u), colorStart);
        ref var v = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_v), colorStart);
        if (column > 0)
        {
            Vp8LoopFilter.FilterColumns(ref y, ref Unsafe.Add(ref y, 8 * stride), stride, outerStrength, isOuter: true);
            Vp8LoopFilter.FilterColumns(ref u, ref v, colorStride, outerStrength, isOuter: true);
        }
        if (hasInnerEdges)
        {
            for (var i = 4; i < BlockSize; i += 4)
            {
                ref var edge = ref Unsafe.Add(ref y, i);
                Vp8LoopFilter.FilterColumns(ref edge, ref Unsafe.Add(ref edge, 8 * stride), stride, strength, isOuter: false);
            }
            Vp8LoopFilter.FilterColumns(ref Unsafe.Add(ref u, 4), ref Unsafe.Add(ref v, 4), colorStride, strength, isOuter: false);
        }
        if (row > 0)
        {
            Vp8LoopFilter.FilterRows(ref y, ref Unsafe.Add(ref y, 8), stride, outerStrength, isOuter: true);
            Vp8LoopFilter.FilterRows(ref u, ref v, colorStride, outerStrength, isOuter: true);
        }
        if (hasInnerEdges)
        {
            for (var i = 4; i < BlockSize; i += 4)
            {
                ref var edge = ref Unsafe.Add(ref y, i * stride);
                Vp8LoopFilter.FilterRows(ref edge, ref Unsafe.Add(ref edge, 8), stride, strength, isOuter: false);
            }
            Vp8LoopFilter.FilterRows(ref Unsafe.Add(ref u, 4 * colorStride), ref Unsafe.Add(ref v, 4 * colorStride), colorStride, strength, isOuter: false);
        }
    }
}
