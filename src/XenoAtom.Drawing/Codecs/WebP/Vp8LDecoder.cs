// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Decodes a VP8L image, the lossless format of WebP.</summary>
internal sealed class Vp8LDecoder : IDisposable
{
    /// <summary>The number of bytes that tell the size of the image.</summary>
    public const int HeaderLength = 5;

    // How many rows are decoded before they are written.
    private const int BatchRowCount = 16;

    private readonly Vp8LPixels _pixels = new();
    private readonly Vp8LPixels _images = new();
    private readonly Vp8LTransforms _transforms = new();
    private Size32 _size;
    private int _start;
    private bool _hasAlpha;
    private long _maxMemory;
    private Vp8LBitReader _reader;

    // Whether the pixels have begun, and if not, how much data there was at the last try
    private bool _isStarted;
    private int _triedLength;
    private int _rowCount;

    /// <summary>Gets the number of bytes that an image can need while it is decoded, without its prefix codes.</summary>
    public static long GetMemory(Size32 size)
        => GetWindowLength(size.Width, size.Height) * sizeof(uint) + Vp8LTransforms.GetMemory(size)
            + 2L * sizeof(uint) * Vp8LPixels.GetSquareCount(size.Width, 2) * Vp8LPixels.GetSquareCount(size.Height, 2);

    /// <summary>Reads the size of an image, and whether its alpha counts.</summary>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">This is not such an image.</exception>
    public static bool TryReadSize(ReadOnlySpan<byte> data, out Size32 size, out bool hasAlpha)
    {
        (size, hasAlpha) = (default, false);
        if (data.Length < HeaderLength)
        {
            return false;
        }
        var bits = data[1] | (uint)data[2] << 8 | (uint)data[3] << 16 | (uint)data[4] << 24;
        if (data[0] != 0x2F || bits >> 29 != 0)
        {
            throw WebPHeader.Damaged("Its image is not a VP8L image.");
        }
        size = new((int)(bits & 0x3FFF) + 1, (int)(bits >> 14 & 0x3FFF) + 1);
        hasAlpha = (bits >> 28 & 1) != 0;
        return true;
    }

    /// <summary>Begins with an image.</summary>
    /// <param name="size">Its size.</param>
    /// <param name="start">Where its bits start in the data.</param>
    /// <param name="hasAlpha">Whether its alpha counts. Otherwise, all pixels are opaque.</param>
    /// <param name="maxMemory">The number of bytes that its prefix codes can need.</param>
    public void Start(Size32 size, int start, bool hasAlpha, long maxMemory)
    {
        _size = size;
        _start = start;
        _hasAlpha = hasAlpha;
        _maxMemory = maxMemory;
        _isStarted = false;
        _triedLength = 0;
        _rowCount = 0;
    }

    /// <summary>Decodes the rows that are new.</summary>
    /// <param name="data">The image, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <param name="sink">Where the rows go, as red, green, blue and alpha.</param>
    /// <param name="cancellationToken">Stops the work between some rows.</param>
    /// <returns>Whether all rows were written.</returns>
    /// <exception cref="BitmapDecodeException">The image is damaged, or ends too early.</exception>
    public bool Read(ReadOnlySpan<byte> data, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        if (!_isStarted && !TryStart(data, isComplete))
        {
            return isComplete ? throw Missing() : false;
        }

        var width = _pixels.Width;
        while (_rowCount < _size.Height)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Math.Min(_rowCount + BatchRowCount, _size.Height);
            if ((end - _pixels.ForgottenRowCount) * (long)width + Vp8LPixels.MaxLength > _pixels.Pixels.Length)
            {
                // Pixels that are farther away cannot be copied any more.
                var kept = Vp8LPixels.MaxDistance / width + 1;
                if (_rowCount - _pixels.ForgottenRowCount > kept)
                {
                    _pixels.Forget(_rowCount - _pixels.ForgottenRowCount - kept);
                }
            }

            var first = _pixels.ForgottenRowCount;
            var isEnough = false;
            try
            {
                isEnough = _pixels.Read(ref _reader, data, isComplete, (end - first) * width, (_size.Height - first) * (long)width);
            }
            finally
            {
                // Also after an exception: the rows before the damage are the same ones as if the file had arrived in parts.
                for (end = first + _pixels.Position / width; _rowCount < end; _rowCount++)
                {
                    WriteRow(_transforms.Undo(_rowCount, _pixels.Pixels.Slice((_rowCount - first) * width, width)), sink);
                }
            }
            if (!isEnough)
            {
                return isComplete ? throw Missing() : false;
            }
        }
        return true;
    }

    public void Dispose()
    {
        _pixels.Dispose();
        _images.Dispose();
        _transforms.Dispose();
    }

    private static BitmapDecodeException Missing() => WebPHeader.Damaged("Some of its pixels are missing.");

    // The memory for the pixels has all of a small image. For a large one, it has two times as many as can be copied, so that they are seldom moved.
    private static long GetWindowLength(int width, int height)
        => Math.Min(width * (long)height, 2L * Vp8LPixels.MaxDistance + (BatchRowCount + 2L) * width) + Vp8LPixels.MaxLength;

    // Reads what comes before the pixels. This always begins at the start, so it waits until there is a good part more than the last time.
    private bool TryStart(ReadOnlySpan<byte> data, bool isComplete)
    {
        if (!isComplete && data.Length < _triedLength + _triedLength / 4)
        {
            return false;
        }
        _triedLength = Math.Max(1, data.Length);
        if (data.Length < _start)
        {
            return false;
        }
        _reader = new(_start);
        if (!_transforms.TryRead(ref _reader, data, _size, _images, _maxMemory, out var width))
        {
            return false;
        }
        _pixels.Start(width, (int)GetWindowLength(width, _size.Height));
        return _isStarted = _pixels.TryReadHeader(ref _reader, data, _images, _size.Height, _maxMemory);
    }

    private void WriteRow(ReadOnlySpan<uint> pixels, RowSink sink)
    {
        var row = sink.GetRow();
        PixelKernels.SwapRedBlue(MemoryMarshal.AsBytes(pixels), row);
        if (!_hasAlpha)
        {
            PixelKernels.FillAlpha(row, BitmapFormat.Rgba8Srgb);
        }
        sink.EndRow();
    }
}
