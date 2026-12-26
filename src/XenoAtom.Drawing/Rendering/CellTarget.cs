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
/// <param name="isEncoded">Whether the colors of the cells have the numbers of sRGB, and not linear light. Then these numbers are mixed here too.</param>
/// <param name="background">The color that replaces what is there, as the cells have it, or null to draw over it.</param>
internal readonly ref struct CellTarget(BitmapSpan target, bool isEncoded, Vector4? background)
{
    private const int TileSize = TileBuilder.TileSize;
    private const int BlockSize = 4;
    private const int MaxBytesPerPixel = 8;

    // A pixel with less alpha counts as not touched: the areas of slanted edges beside a pixel add up to almost 0, but not exactly. With 10 bits,
    // even white over black is still rounded to 0 there.
    private const float MinAlpha = 1 / 32768f;

    private readonly Span<byte> _pixels = target.Pixels;
    private readonly int _stride = target.Stride;
    private readonly Size32 _size = target.Size;
    private readonly BitmapFormat _format = target.Format;
    private readonly BitmapAlpha _alpha = target.Alpha;
    private readonly int _bytesPerPixel = target.Format.BytesPerPixel;
    private readonly bool _isEncoded = isEncoded;

    // Whether the target has the numbers of a cell. Then a color without an alpha, which only adds light, stays too.
    private readonly bool _isPremultiplied = target.Alpha == BitmapAlpha.Premultiplied && !isEncoded;

    /// <summary>Gets the size of the target.</summary>
    public Size32 Size => _size;

    /// <summary>
    /// Gets the color with which each cell begins, multiplied by its alpha, or null if what is in the target stays below. Then the target needs all
    /// its cells. If it has no alpha, a transparent color is over black.
    /// </summary>
    public Vector4? Background { get; } = background is { } color && target.Alpha == BitmapAlpha.Opaque ? color with { W = 1 } : background;

    /// <summary>Replaces cells beside each other with one color.</summary>
    /// <param name="column">The first cell.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="count">The number of cells.</param>
    /// <param name="color">The color, multiplied by its alpha. This is 1, or the color has the <see cref="Background"/> in it.</param>
    [SkipLocalsInit]
    public void Fill(int column, int row, int count, Vector4 color)
    {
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

        int left = column * TileSize, top = row * TileSize;
        int width = Math.Min(count * TileSize, _size.Width - left), bottom = Math.Min(top + TileSize, _size.Height);
        for (var y = top; y < bottom; y++)
        {
            var pixels = GetPixels(left, y, width);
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

    // The blocks are in the order of TileBlendKernels.ReadBlocks.
    [SkipLocalsInit]
    private void WriteBlocks<T>(int column, int row, ReadOnlySpan<byte> bytes, uint flatBlocks) where T : unmanaged
    {
        var source = MemoryMarshal.Cast<byte, T>(bytes);
        Span<T> rows = stackalloc T[TileSize * BlockSize];
        int left = column * TileSize, top = row * TileSize;
        int width = Math.Min(TileSize, _size.Width - left), height = Math.Min(TileSize, _size.Height - top);
        for (var y = 0; y < TileSize; y += BlockSize)
        {
            for (var x = 0; x < TileSize; x += BlockSize)
            {
                var isFlat = (flatBlocks & 1) != 0;
                flatBlocks >>= 1;
                for (var i = 0; i < BlockSize; i++)
                {
                    var pixels = rows.Slice(i * TileSize + x, BlockSize);
                    if (isFlat)
                    {
                        pixels.Fill(source[0]);
                    }
                    else
                    {
                        source.Slice(i * BlockSize, BlockSize).CopyTo(pixels);
                    }
                }
                source = source[(isFlat ? 1 : BlockSize * BlockSize)..];
            }
            for (var i = y; i < Math.Min(y + BlockSize, height); i++)
            {
                rows.Slice((i - y) * TileSize, width).CopyTo(MemoryMarshal.Cast<byte, T>(GetPixels(left, top + i, width)));
            }
        }
    }

    /// <summary>Draws a cell over the pixels that are there, or replaces them if there is a <see cref="Background"/>.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">Its pixels, as <see cref="TileBlendKernels"/> has them.</param>
    [SkipLocalsInit]
    public void Blend(int column, int row, ReadOnlySpan<float> cell)
    {
        const int rowsAtOnce = 4;
        Span<Vector4> colors = stackalloc Vector4[TileSize * rowsAtOnce];
        Span<byte> bytes = stackalloc byte[TileSize * MaxBytesPerPixel];
        int left = column * TileSize, top = row * TileSize;
        int width = Math.Min(TileSize, _size.Width - left), height = Math.Min(TileSize, _size.Height - top);
        for (var y = 0; y < height; y += rowsAtOnce)
        {
            TileBlendKernels.ReadRows(cell, y, colors);
            for (var i = 0; i < Math.Min(rowsAtOnce, height - y); i++)
            {
                var pixels = GetPixels(left, top + y + i, width);
                var colorsOfRow = colors.Slice(i * TileSize, width);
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
        Span<Vector4> colors = stackalloc Vector4[TileSize];
        int left = column * TileSize, top = row * TileSize;
        int width = Math.Min(TileSize, _size.Width - left), height = Math.Min(TileSize, _size.Height - top);
        below = below[..TileBlendKernels.CellLength];
        below.Clear();
        for (var y = 0; y < height; y++)
        {
            ReadPremultiplied(GetPixels(left, top + y, width), colors[..width]);
            for (var x = 0; x < width; x++)
            {
                for (var i = 0; i < 4; i++)
                {
                    below[(x * 4 + i) * TileSize + y] = colors[x][i];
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
        int left = column * TileSize, top = row * TileSize;
        int width = Math.Min(TileSize, _size.Width - left), height = Math.Min(TileSize, _size.Height - top);
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var i = x * 4 * TileSize + y;
                var color = new Vector4(cell[i], cell[i + TileSize], cell[i + 2 * TileSize], cell[i + 3 * TileSize]);
                if (IsVisible(color - new Vector4(below[i], below[i + TileSize], below[i + 2 * TileSize], below[i + 3 * TileSize])))
                {
                    colors[0] = color;
                    WritePremultiplied(colors, GetPixels(left + x, top + y, 1));
                }
            }
        }
    }

    // Draws the pixels of a row over the ones that are there. One that nothing has touched keeps its bytes, also a color behind an alpha of 0.
    [SkipLocalsInit]
    private void BlendRow(Span<byte> pixels, Span<Vector4> colors, Span<byte> bytes)
    {
        var (touched, opaque) = (0u, 0u);
        for (var i = 0; i < colors.Length; i++)
        {
            touched |= (IsVisible(colors[i]) ? 1u : 0) << i;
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
        WritePremultiplied(colors, bytes);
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
    private static bool IsVisible(Vector4 color) => Vector128.GreaterThanAny(Vector128.Abs(color.AsVector128()), Vector128.Create(MinAlpha));

    // Reads pixels as a cell has them.
    private void ReadPremultiplied(ReadOnlySpan<byte> pixels, Span<Vector4> colors)
    {
        var numbers = MemoryMarshal.Cast<Vector4, Color>(colors);
        if (_isPremultiplied)
        {
            ColorKernels.Read(pixels, _format, BitmapAlpha.Straight, numbers); // This leaves the numbers as they are
            return;
        }
        if (_isEncoded)
        {
            ColorKernels.ReadEncoded(pixels, _format, _alpha, numbers);
        }
        else
        {
            ColorKernels.Read(pixels, _format, _alpha, numbers);
        }
        foreach (ref var color in colors)
        {
            // Without an alpha, its byte can be anything in pixels that belong to somebody else.
            var alpha = _alpha == BitmapAlpha.Opaque ? 1 : color.W;
            color = (color * alpha) with { W = alpha };
        }
    }

    // Writes pixels as a cell has them. They contain anything afterwards.
    private void WritePremultiplied(Span<Vector4> colors, Span<byte> bytes)
    {
        if (_isPremultiplied)
        {
            foreach (ref var color in colors)
            {
                color = IsVisible(color) ? color : default;
            }
            Convert(colors, BitmapAlpha.Straight, bytes); // This leaves the numbers as they are
            return;
        }
        foreach (ref var color in colors)
        {
            color = color.W > MinAlpha ? Color.FromPremultiplied(color).ToLinear() : default;
        }
        Convert(colors, _alpha, bytes);
    }

    private void Convert(Span<Vector4> colors, BitmapAlpha alpha, Span<byte> bytes)
    {
        if (_isEncoded)
        {
            ColorKernels.WriteEncoded(MemoryMarshal.Cast<Vector4, Color>(colors), _format, alpha, bytes);
        }
        else
        {
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _format, alpha, bytes);
        }
    }

    private Span<byte> GetPixels(int left, int y, int width)
        => _pixels.Slice((int)((long)y * _stride) + left * _bytesPerPixel, width * _bytesPerPixel);
}
