// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs;

/// <summary>Takes the stored rows of an image from top to bottom, in the format of the bitmap, and turns them upright.</summary>
internal sealed class UprightBitmapBuilder : IDisposable
{
    // Rows that become columns are collected first. One column at a time would touch another cache line for each pixel.
    private const int BandHeight = 16;

    private readonly Size32 _storedSize;
    private readonly BitmapFormat _format;
    private readonly BitmapOrientation _orientation;
    private readonly int _bytesPerPixel;
    private readonly int _rowLength;
    private byte[] _pixels;
    private readonly byte[]? _band;
    private int _y;

    /// <summary>Allocates the bitmap.</summary>
    /// <param name="storedSize">The size of the image before it is turned.</param>
    /// <param name="orientation">How to turn it.</param>
    /// <param name="format">The format of the rows and of the bitmap.</param>
    /// <exception cref="BitmapDecodeException">One bitmap cannot have so many pixels.</exception>
    public UprightBitmapBuilder(Size32 storedSize, BitmapOrientation orientation, BitmapFormat format)
        : this(storedSize, orientation, format, Allocate(storedSize, orientation, format))
    {
    }

    /// <summary>Writes into pixels that exist.</summary>
    /// <param name="storedSize">The size of the image before it is turned.</param>
    /// <param name="orientation">How to turn it.</param>
    /// <param name="format">The format of the rows and of the pixels.</param>
    /// <param name="pixels">All pixels of the upright image.</param>
    public UprightBitmapBuilder(Size32 storedSize, BitmapOrientation orientation, BitmapFormat format, byte[] pixels)
    {
        Debug.Assert(pixels.LongLength == (long)storedSize.Width * storedSize.Height * format.BytesPerPixel);
        _storedSize = storedSize;
        _orientation = orientation;
        _format = format;
        _bytesPerPixel = format.BytesPerPixel;
        _rowLength = storedSize.Width * _bytesPerPixel;
        _pixels = pixels;
        if (orientation.IsTransposed)
        {
            _band = ArrayPool<byte>.Shared.Rent(Math.Min(BandHeight, storedSize.Height) * _rowLength);
        }
    }

    public void Dispose()
    {
        if (_band is not null)
        {
            ArrayPool<byte>.Shared.Return(_band);
        }
    }

    /// <summary>Follows a bitmap that took another array after a snapshot.</summary>
    public void SetPixels(byte[] pixels)
    {
        Debug.Assert(pixels.Length == _pixels.Length);
        _pixels = pixels;
    }

    /// <summary>Gets the number of rows that were written.</summary>
    public int RowCount => _y;

    /// <summary>Refuses an image that has too many pixels for one bitmap.</summary>
    /// <exception cref="BitmapDecodeException">One bitmap cannot have so many pixels.</exception>
    public static void CheckSize(Size32 size, BitmapFormat format)
    {
        if ((long)size.Width * size.Height * format.BytesPerPixel > Array.MaxLength)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, $"The image has {size.Width} × {size.Height} pixels, too many for one bitmap.");
        }
    }

    private static byte[] Allocate(Size32 storedSize, BitmapOrientation orientation, BitmapFormat format)
    {
        CheckSize(storedSize, format);
        return BitmapMemory.Allocate(orientation.Turn(storedSize), format, BitmapAlpha.Opaque);
    }

    /// <summary>Gets where to write the next row. It contains anything.</summary>
    public Span<byte> GetRow()
    {
        Debug.Assert(_y < _storedSize.Height);
        if (_band is not null)
        {
            return _band.AsSpan(_y % BandHeight * _rowLength, _rowLength);
        }
        var y = _orientation is BitmapOrientation.Rotate180 or BitmapOrientation.MirrorVertical ? _storedSize.Height - 1 - _y : _y;
        return _pixels.AsSpan(y * _rowLength, _rowLength);
    }

    /// <summary>Turns the row that was written into <see cref="GetRow"/>.</summary>
    public void EndRow()
    {
        if (_orientation == BitmapOrientation.Normal)
        {
            _y++;
            return;
        }

        switch (_bytesPerPixel)
        {
            case 1:
                EndRow<byte>();
                break;
            case 4:
                EndRow<uint>();
                break;
            default:
                EndRow<ulong>();
                break;
        }
    }

    /// <summary>Goes back to the first row, to write all of them again.</summary>
    public void Restart() => _y = 0;

    /// <summary>Goes to any row, to write it and those after it again. <see cref="Flush"/> has to follow after the last one.</summary>
    /// <returns>The first row to write. It can be before the one that was asked for, because rows that become columns are written together.</returns>
    public int MoveTo(int row) => _y = _band is null ? row : row - row % BandHeight;

    /// <summary>Writes the rows that wait for others because they become columns. The next rows can follow.</summary>
    public void Flush()
    {
        if (_band is null || _y % BandHeight == 0)
        {
            return;
        }

        switch (_bytesPerPixel)
        {
            case 1:
                WriteBand<byte>();
                break;
            case 4:
                WriteBand<uint>();
                break;
            default:
                WriteBand<ulong>();
                break;
        }
    }

    /// <summary>Gets where stored rows are in the upright image.</summary>
    /// <param name="start">The first row.</param>
    /// <param name="end">The row after the last one.</param>
    public Rect32 GetArea(int start, int end) => start < end ? _orientation.Turn(new Rect32(0, start, _storedSize.Width, end), _storedSize) : Rect32.Empty;

    /// <summary>Makes the pixels of stored rows transparent, or black if they are opaque.</summary>
    /// <param name="start">The first row.</param>
    /// <param name="end">The row after the last one.</param>
    /// <param name="alpha">What the alpha of the pixels means.</param>
    public void Clear(int start, int end, BitmapAlpha alpha)
    {
        var area = GetArea(start, end);
        var stride = _orientation.Turn(_storedSize).Width * _bytesPerPixel;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var row = _pixels.AsSpan(y * stride + area.Left * _bytesPerPixel, area.Width * _bytesPerPixel);
            row.Clear();
            if (alpha == BitmapAlpha.Opaque)
            {
                PixelKernels.FillAlpha(row, _format);
            }
        }
    }

    /// <summary>Gets the bitmap, after all rows were written.</summary>
    public Bitmap ToBitmap(BitmapAlpha alpha, double? peakLuminance = null)
    {
        return Bitmap.FromArray(_pixels, _orientation.Turn(_storedSize), _format, alpha, peakLuminance);
    }

    private void EndRow<T>() where T : unmanaged
    {
        if (_orientation is BitmapOrientation.MirrorHorizontal or BitmapOrientation.Rotate180)
        {
            MemoryMarshal.Cast<byte, T>(GetRow()).Reverse();
        }
        _y++;
        if (_band is not null && (_y % BandHeight == 0 || _y == _storedSize.Height))
        {
            WriteBand<T>();
        }
    }

    private void WriteBand<T>() where T : unmanaged
    {
        var rowCount = (_y - 1) % BandHeight + 1;
        Transpose(MemoryMarshal.Cast<byte, T>(_band.AsSpan(0, rowCount * _rowLength)), _y - rowCount, rowCount);
    }

    // Writes the rows of the band as columns. Each row of the bitmap gets as many pixels as the band has rows.
    private void Transpose<T>(ReadOnlySpan<T> band, int firstRow, int rowCount) where T : unmanaged
    {
        var pixels = MemoryMarshal.Cast<byte, T>(_pixels.AsSpan());

        // The bitmap is as wide as the stored image is high.
        var (width, stride) = _storedSize;
        var isMirrored = _orientation is BitmapOrientation.Rotate90 or BitmapOrientation.Transverse;
        var isFlipped = _orientation is BitmapOrientation.Transverse or BitmapOrientation.Rotate270;
        var column = isMirrored ? stride - firstRow - rowCount : firstRow;
        var x = 0;
        if (typeof(T) == typeof(uint) && Vector128.IsHardwareAccelerated && rowCount == BandHeight)
        {
            for (; x + 4 <= width; x += 4)
            {
                for (var y = 0; y < BandHeight; y += 4)
                {
                    var block = MemoryMarshal.Cast<T, uint>(band[(y * width + x)..]);
                    var a = Vector128.Create(block);
                    var b = Vector128.Create(block[width..]);
                    var c = Vector128.Create(block[(2 * width)..]);
                    var d = Vector128.Create(block[(3 * width)..]);
                    if (isMirrored)
                    {
                        (a, b, c, d) = (d, c, b, a);
                    }

                    var ab0 = Vector128Helper.ZipLower(a, b);
                    var ab1 = Vector128Helper.ZipUpper(a, b);
                    var cd0 = Vector128Helper.ZipLower(c, d);
                    var cd1 = Vector128Helper.ZipUpper(c, d);
                    var left = column + (isMirrored ? BandHeight - 4 - y : y);
                    Store(Vector128.Create(ab0.GetLower(), cd0.GetLower()), pixels, GetRowOf(x) * stride + left);
                    Store(Vector128.Create(ab0.GetUpper(), cd0.GetUpper()), pixels, GetRowOf(x + 1) * stride + left);
                    Store(Vector128.Create(ab1.GetLower(), cd1.GetLower()), pixels, GetRowOf(x + 2) * stride + left);
                    Store(Vector128.Create(ab1.GetUpper(), cd1.GetUpper()), pixels, GetRowOf(x + 3) * stride + left);
                }
            }
        }

        for (; x < width; x++)
        {
            var row = pixels.Slice(GetRowOf(x) * stride + column, rowCount);
            for (var y = 0; y < row.Length; y++)
            {
                row[isMirrored ? row.Length - 1 - y : y] = band[y * width + x];
            }
        }

        int GetRowOf(int x) => isFlipped ? width - 1 - x : x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Store(Vector128<uint> value, Span<T> pixels, int index) => value.CopyTo(MemoryMarshal.Cast<T, uint>(pixels.Slice(index, 4)));
    }
}
