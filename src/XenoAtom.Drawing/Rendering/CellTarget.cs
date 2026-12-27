// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Brings finished cells into the pixels of a target, over what is there or instead of it.</summary>
/// <param name="target">The pixels.</param>
/// <param name="area">The ones that can be read and written, in the target.</param>
/// <param name="blendSpace">What the cells mix.</param>
/// <param name="background">The color that replaces what is there, as the cells have it, or null to draw over it.</param>
/// <param name="output">The resolved non-default output conversion, or null for the target format's own colors.</param>
/// <param name="isEncodedFloat">Whether half-float pixels store encoded products of an encoded float surface.</param>
internal readonly ref partial struct CellTarget(BitmapSpan target, Rect32 area, BlendSpace blendSpace, Vector4? background, OutputPlan? output = null, bool isEncodedFloat = false)
{
    private const int TileSize = TileBuilder.TileSize;
    private const int BlockSize = 4;

    /// <summary>The most bytes that a pixel can have.</summary>
    public const int MaxBytesPerPixel = 8;

    // A pixel with less alpha counts as not touched: the areas of slanted edges beside a pixel add up to almost 0, but not exactly. With 10 bits,
    // even white over black is still rounded to 0 there.
    private const float MinAlpha = 1 / 32768f;

    private readonly Span<byte> _pixels = target.Pixels;
    private readonly int _stride = target.Stride;
    private readonly Rect32 _area = area;
    private readonly BitmapFormat _format = target.Format;
    private readonly BitmapAlpha _alpha = target.Alpha;
    private readonly int _bytesPerPixel = target.Format.BytesPerPixel;
    private readonly BlendSpace _blendSpace = blendSpace;
    private readonly OutputPlan? _output = output;
    private readonly bool _isEncodedFloat = isEncodedFloat;

    // Whether the target has the numbers of a cell. Then a color without an alpha, which only adds light, stays too.
    // A matrix of primaries can act on products of linear light. For encoded products the color must first go through the matrix and the curve.
    private readonly bool _isPremultiplied = target.Alpha switch
    {
        BitmapAlpha.PremultipliedLinear => !blendSpace.IsEncoded() && (output is null || output.Curve == OutputCurve.Srgb && target.Format != BitmapFormat.RgbaF16Linear),
        BitmapAlpha.PremultipliedEncoded => output is null && (isEncodedFloat || (blendSpace == BlendSpace.EncodedDisplayP3 ? target.Format == BitmapFormat.Rgba8DisplayP3
            : blendSpace.IsEncoded() ? target.Format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb : target.Format.IsLinear)),
        _ => false,
    };

    // What gets the numbers of the cells instead of a bitmap, or null. The pixels of the cells are this far from its own.
    private readonly LightSurface? _surface;
    private readonly Size32 _way;

    /// <summary>
    /// Gets the color with which each cell begins, multiplied by its alpha, or null if what is in the target stays below. With a color, the target needs all
    /// its cells. If it has no alpha, a transparent color is over black.
    /// </summary>
    public Vector4? Background { get; private init; } = background is { } color && target.Alpha == BitmapAlpha.Opaque ? color with { W = 1 } : background;

    /// <summary>Gets whether root modes read the bitmap before the first draw.</summary>
    public bool ContinuesTarget { get; init; }

    /// <summary>Gets whether each mode at the root must leave its result over black.</summary>
    public bool KeepsAlpha => ContinuesTarget && _alpha == BitmapAlpha.Opaque;

    /// <summary>Gets the format of the pixels.</summary>
    public BitmapFormat Format => _format;

    /// <summary>Gets what the cells mix.</summary>
    public BlendSpace BlendSpace => _blendSpace;

    /// <summary>Gets whether <see cref="TryDrawGlyph"/> can be used.</summary>
    public bool HasPixelsOfFourBytes => _bytesPerPixel == 4 && _surface is null && _output is null;

    /// <summary>
    /// Gets whether <see cref="TryDrawGlyph"/> can also be used for glyphs that have a coverage for each color. This one is for the primaries of sRGB, so it
    /// cannot choose between the bits of others.
    /// </summary>
    public bool HasSubpixelsOfFourBytes => HasPixelsOfFourBytes && _format != BitmapFormat.Rgba8DisplayP3 && !_blendSpace.IsDisplayP3();

    /// <summary>Gets whether the pixels are the ones of a bitmap, and not of a <see cref="LightSurface"/>.</summary>
    public bool IsBitmap => _surface is null;

    /// <summary>Gets whether <see cref="WriteLight"/> can be used.</summary>
    public bool CanWriteLight => IsBitmap && _output is null && !_isEncodedFloat && !_blendSpace.IsDisplayP3()
        && (!_blendSpace.IsEncoded() || _format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb);

    /// <summary>Replaces cells beside each other with one color.</summary>
    /// <param name="column">The first cell.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="count">The number of cells.</param>
    /// <param name="color">The color, multiplied by its alpha. This is 1, or the color has the <see cref="Background"/> in it.</param>
    [SkipLocalsInit]
    public void Fill(int column, int row, int count, Vector4 color)
    {
        if (_surface is not null)
        {
            FillSurface(GetArea(column, row, count), color);
            return;
        }

        // One pixel is converted, as it would be in a cell, and then copied.
        var isOpaque = color.W >= 1;
        Span<Vector4> colors = [color];
        Span<byte> bytes = stackalloc byte[MaxBytesPerPixel];
        bytes = bytes[.._bytesPerPixel];
        if (isOpaque)
        {
            Convert(colors, BitmapAlpha.Opaque, bytes);
        }
        else
        {
            WritePremultiplied(colors, bytes);
        }

        var area = GetArea(column, row, count);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var pixels = GetPixels(area.Left, y, area.Width);
            switch (_bytesPerPixel)
            {
                case 1:
                    pixels.Fill(bytes[0]);
                    break;
                case 4:
                    MemoryMarshal.Cast<byte, uint>(pixels).Fill(MemoryMarshal.Read<uint>(bytes));
                    break;
                default:
                    MemoryMarshal.Cast<byte, ulong>(pixels).Fill(MemoryMarshal.Read<ulong>(bytes));
                    break;
            }
        }
    }

    /// <summary>Writes a cell whose pixels are all opaque.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">Its pixels, as <see cref="TileBlendKernels"/> has them. Their alpha is not read.</param>
    [SkipLocalsInit]
    public void Write(int column, int row, ReadOnlySpan<float> cell)
    {
        if (_surface is not null)
        {
            WriteToSurface(column, row, cell, isOpaque: true);
            return;
        }

        // Most cells have parts with one color, and a conversion takes longer than to look for them.
        Span<Vector4> colors = stackalloc Vector4[TileSize * TileSize];
        Span<byte> bytes = stackalloc byte[TileSize * TileSize * MaxBytesPerPixel];
        colors = colors[..TileBlendKernels.ReadBlocks(cell, colors, out var flatBlocks)];
        bytes = bytes[..(colors.Length * _bytesPerPixel)];
        Convert(colors, BitmapAlpha.Opaque, bytes);
        switch (_bytesPerPixel)
        {
            case 1:
                WriteBlocks<byte>(column, row, bytes, flatBlocks);
                break;
            case 4:
                WriteBlocks<uint>(column, row, bytes, flatBlocks);
                break;
            default:
                WriteBlocks<ulong>(column, row, bytes, flatBlocks);
                break;
        }
    }

    /// <summary>Converts the first column of an opaque cell, as <see cref="Write"/> does.</summary>
    /// <param name="cell">The pixels of the cell. Only the first column is read.</param>
    /// <param name="pixels">Gets the pixels of this column.</param>
    [SkipLocalsInit]
    public void ConvertRows(ReadOnlySpan<float> cell, Span<byte> pixels)
    {
        Span<Vector4> colors = stackalloc Vector4[TileSize];
        for (var y = 0; y < TileSize; y++)
        {
            colors[y] = new(cell[y], cell[y + TileSize], cell[y + 2 * TileSize], 1);
        }
        Convert(colors, BitmapAlpha.Opaque, pixels[..(TileSize * _bytesPerPixel)]);
    }

    /// <summary>Writes a cell whose rows have one color each.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="pixels">A pixel for each row, from <see cref="ConvertRows"/>.</param>
    public void WriteRows(int column, int row, ReadOnlySpan<byte> pixels)
    {
        switch (_bytesPerPixel)
        {
            case 1:
                WriteRowsOf<byte>(column, row, pixels);
                break;
            case 4:
                WriteRowsOf<uint>(column, row, pixels);
                break;
            default:
                WriteRowsOf<ulong>(column, row, pixels);
                break;
        }
    }

    private void WriteRowsOf<T>(int column, int row, ReadOnlySpan<byte> pixels) where T : unmanaged
    {
        var colors = MemoryMarshal.Cast<byte, T>(pixels);
        var (area, top) = (GetArea(column, row), row * TileSize);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            MemoryMarshal.Cast<byte, T>(GetPixels(area.Left, y, area.Width)).Fill(colors[y - top]);
        }
    }

    /// <summary>Writes an opaque cell whose columns have one color each.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">The pixels of the cell. Only the first row is read.</param>
    [SkipLocalsInit]
    public void WriteColumns(int column, int row, ReadOnlySpan<float> cell)
    {
        Span<Vector4> colors = stackalloc Vector4[TileSize];
        for (var x = 0; x < TileSize; x++)
        {
            var i = x * 4 * TileSize;
            colors[x] = new(cell[i], cell[i + TileSize], cell[i + 2 * TileSize], 1);
        }
        Span<byte> pixels = stackalloc byte[TileSize * MaxBytesPerPixel];
        pixels = pixels[..(TileSize * _bytesPerPixel)];
        Convert(colors, BitmapAlpha.Opaque, pixels);
        var area = GetArea(column, row);
        pixels = pixels.Slice((area.Left - column * TileSize) * _bytesPerPixel, area.Width * _bytesPerPixel);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            pixels.CopyTo(GetPixels(area.Left, y, area.Width));
        }
    }

    /// <summary>Replaces a cell with opaque colors in linear light. The bytes are the ones of <see cref="Write"/>, also if the cells have the numbers of sRGB.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="colors">The 256 colors, row by row. Their alpha is not read. They contain anything afterwards.</param>
    [SkipLocalsInit]
    public void WriteLight(int column, int row, Span<Vector4> colors)
    {
        Span<byte> pixels = stackalloc byte[TileSize * TileSize * MaxBytesPerPixel];
        pixels = pixels[..(colors.Length * _bytesPerPixel)];
        if (_blendSpace.IsEncoded())
        {
            ColorKernels.WriteLightAsEncoded(colors, _format, pixels);
        }
        else
        {
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _format, BitmapAlpha.Opaque, pixels);
        }
        var area = GetArea(column, row);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var first = (y - row * TileSize) * TileSize + area.Left - column * TileSize;
            pixels.Slice(first * _bytesPerPixel, area.Width * _bytesPerPixel).CopyTo(GetPixels(area.Left, y, area.Width));
        }
    }

    /// <summary>Replaces a cell with pixels of an opaque image, if they need no computation: only the order of red and blue can be another one.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="image">The image. Its alpha is not read.</param>
    /// <param name="part">Its pixels that can be read.</param>
    /// <param name="way">How far they are from the pixels of the target.</param>
    /// <returns><c>false</c> if the image has another format, or does not have all pixels of the cell. Then nothing is written.</returns>
    public bool TryCopy(int column, int row, in ImagePixels image, Rect32 part, Point32 way)
    {
        var isSwapped = image.Format != _format;
        var area = GetArea(column, row);
        if (!IsBitmap || _output is not null || _bytesPerPixel == MaxBytesPerPixel || isSwapped && !(Has8BitColors(image.Format) && Has8BitColors(_format)) || !HasAllPixels(area, part, way))
        {
            return false;
        }
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var from = image.GetRow(y + way.Y).Slice((area.Left + way.X) * _bytesPerPixel, area.Width * _bytesPerPixel);
            var to = GetPixels(area.Left, y, area.Width);
            if (isSwapped)
            {
                PixelKernels.SwapRedBlue(from, to);
            }
            else
            {
                from.CopyTo(to);
            }
            PixelKernels.FillAlpha(to, _format);
        }
        return true;
    }

    /// <summary>Replaces a cell with one color and the pixels of an image with an opacity over it, if they can be looked up.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="image">The image.</param>
    /// <param name="part">Its pixels that can be read.</param>
    /// <param name="way">How far they are from the pixels of the target.</param>
    /// <param name="faded">Has the table.</param>
    /// <param name="paintTarget">What the target gets instead of colors in linear light.</param>
    /// <param name="opacity">The opacity.</param>
    /// <param name="color">The color, which is opaque.</param>
    /// <returns>
    /// <c>false</c> if the image is not opaque, one of both formats does not have three numbers with 8 bits for sRGB, or the image does not have all pixels of
    /// the cell. Then nothing is written.
    /// </returns>
    public bool TryCopyFaded(int column, int row, in ImagePixels image, Rect32 part, Point32 way, FadedImage faded, GpuPaintTarget paintTarget, float opacity, Vector4 color)
    {
        var area = GetArea(column, row);
        if (!IsBitmap || _output is not null || _blendSpace.IsDisplayP3() || image.Alpha != BitmapAlpha.Opaque || !Has8BitColors(image.Format) || !Has8BitColors(_format) || !HasAllPixels(area, part, way))
        {
            return false;
        }
        var table = faded.GetTable(this, paintTarget, opacity, color);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var from = image.GetRow(y + way.Y).Slice((area.Left + way.X) * _bytesPerPixel, area.Width * _bytesPerPixel);
            FadedImage.Write(table, from, GetPixels(area.Left, y, area.Width), image.Format != _format);
        }
        return true;
    }

    private static bool Has8BitColors(BitmapFormat format) => format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb;

    // Whether a part of an image has all pixels of an area. Then none of them is outside of an int.
    private static bool HasAllPixels(Rect32 area, Rect32 part, Point32 way)
    {
        long left = (long)area.Left + way.X, top = (long)area.Top + way.Y;
        return left >= part.Left && top >= part.Top && left + area.Width <= part.Right && top + area.Height <= part.Bottom;
    }

    /// <summary>Converts opaque colors to pixels, as <see cref="Write"/> does.</summary>
    /// <param name="colors">The colors. They contain anything afterwards.</param>
    /// <param name="pixels">Gets the pixels.</param>
    public void ConvertOpaque(Span<Vector4> colors, Span<byte> pixels) => Convert(colors, BitmapAlpha.Opaque, pixels);

    /// <summary>Draws a small glyph over cells with one color, by looking up its pixels.</summary>
    /// <param name="area">The pixels of the glyph in these cells. At least one, and all of them are in <see cref="GetArea"/>.</param>
    /// <param name="top">The first row of these pixels, from the first one of the cells.</param>
    /// <param name="image">The image.</param>
    /// <param name="coverage">Its bytes from the upper left pixel of the area on, as <see cref="CellGlyphs.GetBytes"/> gives them.</param>
    /// <param name="colors">The pixel for each value of a byte. The first one is the color of the cells.</param>
    /// <param name="coveredRows">For each column of the area, a bit for each row of the cells that another glyph has covered. This one adds its own.</param>
    /// <returns><c>false</c> if one of these is covered again. Then the cells are not right, and all of them have to be drawn in another way.</returns>
    public bool TryDrawGlyph(Rect32 area, int top, in CellGlyph image, ReadOnlySpan<byte> coverage, ReadOnlySpan<uint> colors, Span<ushort> coveredRows)
    {
        // These end with the last pixel that is read or written.
        int width = area.Width, height = area.Height;
        coverage = coverage[..((image.PartCount - 1) * image.SizeOfPart + (width - 1) * image.Stride + TileSize)];
        var pixels = _pixels.Slice((int)((long)area.Top * _stride) + area.Left * sizeof(uint), (height - 1) * _stride + width * sizeof(uint));
        coveredRows = coveredRows[..width];
        return image.PartCount > 1
            ? TryDrawGlyph(pixels, coverage, image.Stride, new SubpixelColors(colors, image.SizeOfPart, _format), coveredRows, top, height)
            : TryDrawGlyph(pixels, coverage, image.Stride, new GlyphColors(colors), coveredRows, top, height);
    }

    private bool TryDrawGlyph<T>(Span<byte> pixels, ReadOnlySpan<byte> coverage, int stride, T colors, Span<ushort> coveredRows, int top, int height)
        where T : struct, IGlyphColors, allows ref struct
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        ref var bytes = ref MemoryMarshal.GetReference(coverage);
        var rows = (1u << height) - 1;
        foreach (ref var covered in coveredRows)
        {
            var ofOthers = (uint)covered >> top & rows;
            var ofThis = colors.GetCoveredRows(ref bytes) & rows;
            if ((ofOthers & ofThis) != 0)
            {
                return false;
            }
            covered |= (ushort)(ofThis << top);
            if (ofOthers == 0)
            {
                // Where nothing is covered, this writes the color that is there.
                ref var pixel = ref first;
                for (var y = 0; y < height; y++)
                {
                    Unsafe.WriteUnaligned(ref pixel, colors.GetPixel(ref Unsafe.Add(ref bytes, y)));
                    pixel = ref Unsafe.Add(ref pixel, _stride);
                }
            }
            else
            {
                for (; ofThis != 0; ofThis &= ofThis - 1)
                {
                    var y = BitOperations.TrailingZeroCount(ofThis);
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref first, (nint)y * _stride), colors.GetPixel(ref Unsafe.Add(ref bytes, y)));
                }
            }
            bytes = ref Unsafe.Add(ref bytes, stride);
            first = ref Unsafe.Add(ref first, sizeof(uint));
        }
        return true;
    }

    [SkipLocalsInit]
    private void WriteBlocks<T>(int column, int row, ReadOnlySpan<byte> bytes, uint flatBlocks) where T : unmanaged
    {
        var area = GetArea(column, row);
        if (area.Width == TileSize && area.Height == TileSize)
        {
            var first = (int)((long)area.Top * _stride) + area.Left * _bytesPerPixel;
            WriteBlocks<T>(bytes, flatBlocks, _pixels.Slice(first, (TileSize - 1) * _stride + TileSize * _bytesPerPixel), _stride);
            return;
        }

        // Only a part of the cell is in the target.
        var stride = TileSize * _bytesPerPixel;
        Span<byte> pixels = stackalloc byte[TileSize * TileSize * MaxBytesPerPixel];
        WriteBlocks<T>(bytes, flatBlocks, pixels, stride);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var first = (y - row * TileSize) * stride + (area.Left - column * TileSize) * _bytesPerPixel;
            pixels.Slice(first, area.Width * _bytesPerPixel).CopyTo(GetPixels(area.Left, y, area.Width));
        }
    }

    // Writes all pixels of a cell. The blocks are in the order of TileBlendKernels.ReadBlocks, with one pixel for a block that has only one color.
    private static void WriteBlocks<T>(ReadOnlySpan<byte> bytes, uint flatBlocks, Span<byte> pixels, int stride) where T : unmanaged
    {
        ref var source = ref MemoryMarshal.GetReference(bytes);
        ref var target = ref MemoryMarshal.GetReference(pixels);
        for (var block = 0; block < TileSize; block++, flatBlocks >>= 1)
        {
            ref var first = ref Unsafe.Add(ref target, (nint)(block / BlockSize * BlockSize) * stride + block % BlockSize * Unsafe.SizeOf<FourPixels<T>>());
            if ((flatBlocks & 1) != 0)
            {
                var color = Vector256.Create(Unsafe.ReadUnaligned<T>(ref source));
                ref readonly var colors = ref Unsafe.As<Vector256<T>, FourPixels<T>>(ref color);
                for (var y = 0; y < BlockSize; y++)
                {
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref first, (nint)y * stride), colors);
                }
                source = ref Unsafe.Add(ref source, Unsafe.SizeOf<T>());
                continue;
            }
            for (var y = 0; y < BlockSize; y++)
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref first, (nint)y * stride), Unsafe.ReadUnaligned<FourPixels<T>>(ref source));
                source = ref Unsafe.Add(ref source, Unsafe.SizeOf<FourPixels<T>>());
            }
        }
    }

    // Four pixels beside each other, which are moved at once.
    [InlineArray(BlockSize)]
    private struct FourPixels<T> where T : unmanaged
    {
        private T _first;
    }

    /// <summary>Draws a cell over the pixels that are there, or replaces them if there is a <see cref="Background"/>.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">Its pixels, as <see cref="TileBlendKernels"/> has them.</param>
    [SkipLocalsInit]
    public void Blend(int column, int row, ReadOnlySpan<float> cell)
    {
        if (_surface is not null)
        {
            WriteToSurface(column, row, cell, isOpaque: false);
            return;
        }

        const int rowsAtOnce = 4;
        Span<Vector4> colors = stackalloc Vector4[TileSize * rowsAtOnce];
        Span<byte> bytes = stackalloc byte[TileSize * MaxBytesPerPixel];
        var (area, left, top) = (GetArea(column, row), column * TileSize, row * TileSize);
        for (var y = 0; y < TileSize; y += rowsAtOnce)
        {
            int first = Math.Max(top + y, area.Top), end = Math.Min(top + y + rowsAtOnce, area.Bottom);
            if (first >= end)
            {
                continue;
            }
            TileBlendKernels.ReadRows(cell, y, colors);
            for (var i = first; i < end; i++)
            {
                var pixels = GetPixels(area.Left, i, area.Width);
                var colorsOfRow = colors.Slice((i - top - y) * TileSize + area.Left - left, area.Width);
                if (Background is null)
                {
                    BlendRow(pixels, colorsOfRow, bytes);
                    continue;
                }
                WritePremultiplied(colorsOfRow, pixels);
            }
        }
    }

    /// <summary>Puts what is in the target below the pixels of a cell. This is needed before something is drawn that mixes each color in another way.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">Its pixels, as <see cref="TileBlendKernels"/> has them, which get the ones of the target below them.</param>
    /// <param name="below">Gets the pixels of the target alone, for <see cref="WriteChanges"/>.</param>
    [SkipLocalsInit]
    public void ReadBelow(int column, int row, Span<float> cell, Span<float> below)
    {
        var (area, left, top) = (GetArea(column, row), column * TileSize, row * TileSize);
        Span<Vector4> colors = stackalloc Vector4[TileSize];
        colors = colors[..area.Width];
        below = below[..TileBlendKernels.CellLength];
        below.Clear();
        for (var y = area.Top; y < area.Bottom; y++)
        {
            ReadPremultiplied(GetPixels(area.Left, y, area.Width), colors);
            for (var x = area.Left; x < area.Right; x++)
            {
                for (var i = 0; i < 4; i++)
                {
                    below[((x - left) * 4 + i) * TileSize + y - top] = colors[x - area.Left][i];
                }
            }
        }
        for (var x = 0; x < TileSize; x++)
        {
            var alphas = cell.Slice((x * 4 + 3) * TileSize, TileSize);
            for (var i = 0; i < 4; i++) // The alpha is the last one, so the others still see the old one
            {
                var first = (x * 4 + i) * TileSize;
                for (var y = 0; y < TileSize; y++)
                {
                    cell[first + y] += below[first + y] * (1 - alphas[y]);
                }
            }
        }
    }

    /// <summary>Writes the pixels of a cell that are not the ones of the target any more.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">Its pixels.</param>
    /// <param name="below">What <see cref="ReadBelow"/> gave.</param>
    [SkipLocalsInit]
    public void WriteChanges(int column, int row, ReadOnlySpan<float> cell, ReadOnlySpan<float> below)
    {
        Span<Vector4> colors = stackalloc Vector4[1];
        var (area, left, top) = (GetArea(column, row), column * TileSize, row * TileSize);
        for (var x = area.Left; x < area.Right; x++)
        {
            for (var y = area.Top; y < area.Bottom; y++)
            {
                var i = (x - left) * 4 * TileSize + y - top;
                var color = new Vector4(cell[i], cell[i + TileSize], cell[i + 2 * TileSize], cell[i + 3 * TileSize]);
                var previous = new Vector4(below[i], below[i + TileSize], below[i + 2 * TileSize], below[i + 3 * TileSize]);
                // A tiny change in premultiplied color can replace a full byte in a straight bitmap. Only text needs the edge tolerance.
                if (ContinuesTarget ? color != previous : IsVisible(color - previous))
                {
                    colors[0] = color;
                    WritePremultiplied(colors, GetPixels(x, y, 1), exact: ContinuesTarget);
                }
            }
        }
    }

    // Draws the pixels of a row over the ones that are there. One that nothing has touched keeps its bytes, also a color behind an alpha of 0.
    [SkipLocalsInit]
    private void BlendRow(Span<byte> pixels, Span<Vector4> colors, Span<byte> bytes)
    {
        // A draw on a continued target must give the same numbers with or without a mode beside it.
        var threshold = ContinuesTarget ? 0 : MinAlpha;
        var (touched, opaque) = (0u, 0u);
        for (var i = 0; i < colors.Length; i++)
        {
            touched |= (IsVisible(colors[i], threshold) ? 1u : 0) << i;
            opaque |= (colors[i].W >= 1 ? 1u : 0) << i;
        }
        if (touched == 0)
        {
            return;
        }

        var all = (1u << colors.Length) - 1;
        if (opaque != all)
        {
            Span<Vector4> below = stackalloc Vector4[TileSize];
            below = below[..colors.Length];
            ReadPremultiplied(pixels, below);
            for (var i = 0; i < colors.Length; i++)
            {
                colors[i] += below[i] * (1 - colors[i].W);
            }
        }

        bytes = bytes[..pixels.Length];
        WritePremultiplied(colors, bytes, exact: ContinuesTarget);
        if (touched == all)
        {
            bytes.CopyTo(pixels);
            return;
        }
        for (; touched != 0; touched &= touched - 1)
        {
            var i = BitOperations.TrailingZeroCount(touched) * _bytesPerPixel;
            bytes.Slice(i, _bytesPerPixel).CopyTo(pixels[i..]);
        }
    }

    // Beside a slanted edge, a pixel can have a coverage of nearly nothing. A color without an alpha is one: it only adds light.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsVisible(Vector4 color, float threshold = MinAlpha)
        => Vector128.GreaterThanAny(Vector128.Abs(color.AsVector128()), Vector128.Create(threshold));

    // Reads pixels as a cell has them.
    private void ReadPremultiplied(ReadOnlySpan<byte> pixels, Span<Vector4> colors)
    {
        var numbers = MemoryMarshal.Cast<Vector4, Color>(colors);
        var kind = _isPremultiplied ? BitmapAlpha.Straight : _alpha; // This leaves the numbers as they are
        if (_output is not null)
        {
            OutputEncoder.Read(pixels, _format, kind, numbers, _output, _blendSpace);
        }
        else if (_blendSpace.IsEncoded())
        {
            ColorKernels.ReadEncoded(pixels, _format, kind, numbers, _blendSpace, _isEncodedFloat);
        }
        else
        {
            ColorKernels.Read(pixels, _format, kind, numbers);
        }
        if (_isPremultiplied)
        {
            if (_blendSpace.IsEncoded() && !_isEncodedFloat)
            {
                ClipToAlpha(colors);
            }
            return;
        }
        foreach (ref var color in colors)
        {
            // Without an alpha, its byte can be anything in pixels that belong to somebody else.
            var alpha = _alpha == BitmapAlpha.Opaque ? 1 : color.W;
            color = (color * alpha) with { W = alpha };
        }
    }

    // Encoded products stop at the alpha on both read and write. Linear light can be brighter.
    private static void ClipToAlpha(Span<Vector4> colors)
    {
        foreach (ref var color in colors)
        {
            color = Vector4.Min(color, new(color.W));
        }
    }

    // Writes pixels as a cell has them. They contain anything afterwards.
    private void WritePremultiplied(Span<Vector4> colors, Span<byte> bytes, bool exact = false)
    {
        if (_isPremultiplied)
        {
            if (_blendSpace.IsEncoded() && !_isEncodedFloat)
            {
                ClipToAlpha(colors);
            }
            else if (!exact)
            {
                foreach (ref var color in colors)
                {
                    color = IsVisible(color) ? color : default;
                }
            }
            Convert(colors, BitmapAlpha.Straight, bytes); // This leaves the numbers as they are
            return;
        }
        var threshold = exact ? 0 : MinAlpha;
        foreach (ref var color in colors)
        {
            color = color.W > threshold ? Color.FromPremultiplied(color).ToLinear() : default;
        }
        Convert(colors, _alpha, bytes);
    }

    private void Convert(Span<Vector4> colors, BitmapAlpha alpha, Span<byte> bytes)
    {
        if (_output is not null)
        {
            OutputEncoder.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _format, alpha, bytes, _output, _blendSpace);
            return;
        }
        if (_blendSpace.IsEncoded())
        {
            ColorKernels.WriteEncoded(MemoryMarshal.Cast<Vector4, Color>(colors), _format, alpha, bytes, _blendSpace, _isEncodedFloat);
        }
        else
        {
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _format, alpha, bytes);
        }
    }

    /// <summary>Gets the pixels of cells beside each other that can be read and written. All cells have at least one.</summary>
    /// <param name="column">The first cell.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="count">The number of cells. The last ones can end after the largest <see cref="int"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 GetArea(int column, int row, int count = 1)
    {
        int left = column * TileSize, top = row * TileSize;
        return new(Math.Max(left, _area.Left), Math.Max(top, _area.Top), left + Math.Min(count * TileSize, _area.Right - left), top + Math.Min(TileSize, _area.Bottom - top));
    }

    private Span<byte> GetPixels(int left, int y, int width)
        => _pixels.Slice((int)((long)y * _stride) + left * _bytesPerPixel, width * _bytesPerPixel);

    private interface IGlyphColors
    {
        /// <summary>Gets a bit for each of 16 pixels below each other that is covered.</summary>
        uint GetCoveredRows(ref byte coverage);

        uint GetPixel(ref byte coverage);
    }

    /// <summary>One coverage for all colors of a pixel.</summary>
    private readonly ref struct GlyphColors(ReadOnlySpan<uint> pixels) : IGlyphColors
    {
        private readonly ref uint _pixels = ref MemoryMarshal.GetReference(pixels[..(byte.MaxValue + 1)]);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetCoveredRows(ref byte coverage)
            => ~Vector128.Equals(Vector128.LoadUnsafe(ref coverage), Vector128<byte>.Zero).ExtractMostSignificantBits();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetPixel(ref byte coverage) => Unsafe.Add(ref _pixels, (int)coverage);
    }

    /// <summary>A coverage for each color. Each one takes only its own bits of a pixel, and the alpha has the same ones in all pixels.</summary>
    private readonly ref struct SubpixelColors(ReadOnlySpan<uint> pixels, int sizeOfPart, BitmapFormat format) : IGlyphColors
    {
        private readonly ref uint _pixels = ref MemoryMarshal.GetReference(pixels[..(byte.MaxValue + 1)]);
        private readonly uint _red = format switch { BitmapFormat.Rgba8Srgb => 0xFF, BitmapFormat.Bgra8Srgb => 0xFF0000, _ => 0x3FF };
        private readonly uint _green = format == BitmapFormat.Rgb10Srgb ? 0xFFC00 : 0xFF00u;
        private readonly int _sizeOfPart = sizeOfPart;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetCoveredRows(ref byte coverage)
        {
            var all = Vector128.LoadUnsafe(ref coverage) | Vector128.LoadUnsafe(ref coverage, (nuint)_sizeOfPart) | Vector128.LoadUnsafe(ref coverage, (nuint)_sizeOfPart * 2);
            return ~Vector128.Equals(all, Vector128<byte>.Zero).ExtractMostSignificantBits();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint GetPixel(ref byte coverage)
        {
            var red = Unsafe.Add(ref _pixels, (int)coverage);
            var green = Unsafe.Add(ref _pixels, (int)Unsafe.Add(ref coverage, _sizeOfPart));
            var blue = Unsafe.Add(ref _pixels, (int)Unsafe.Add(ref coverage, _sizeOfPart * 2));
            return red & _red | green & _green | blue & ~(_red | _green);
        }
    }
}
