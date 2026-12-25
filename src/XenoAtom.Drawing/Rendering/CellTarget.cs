// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Brings finished cells into the pixels of a target, over what is there.</summary>
/// <param name="target">The pixels.</param>
/// <param name="isEncoded">Whether the colors of the cells have the numbers of sRGB, and not linear light. Then these numbers are mixed here too.</param>
internal readonly ref struct CellTarget(BitmapSpan target, bool isEncoded)
{
    private const int TileSize = TileBuilder.TileSize;
    private const int MaxBytesPerPixel = 8;

    private readonly Span<byte> _pixels = target.Pixels;
    private readonly int _stride = target.Stride;
    private readonly Size32 _size = target.Size;
    private readonly BitmapFormat _format = target.Format;
    private readonly BitmapAlpha _alpha = target.Alpha;
    private readonly int _bytesPerPixel = target.Format.BytesPerPixel;
    private readonly bool _isEncoded = isEncoded;

    /// <summary>Gets the pixels of the target.</summary>
    public Size32 Size => _size;

    /// <summary>Gives cells beside each other one opaque color.</summary>
    /// <param name="column">The first cell.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="count">The number of cells.</param>
    /// <param name="color">The color.</param>
    [SkipLocalsInit]
    public void Fill(int column, int row, int count, Vector4 color)
    {
        // One pixel is converted, as it would be in a cell, and then copied.
        color.W = 1;
        Span<Color> colors = [Color.FromLinear(color)];
        Decode(colors);
        Span<byte> bytes = stackalloc byte[MaxBytesPerPixel];
        bytes = bytes[.._bytesPerPixel];
        ColorKernels.Write(colors, _format, _alpha, bytes);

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

    /// <summary>Writes a cell.</summary>
    /// <param name="column">The cell in its row.</param>
    /// <param name="row">The row of cells.</param>
    /// <param name="cell">Its pixels, as <see cref="TileBlendKernels"/> has them.</param>
    /// <param name="isOpaque">Whether all of them are opaque. Otherwise the pixels below are read.</param>
    [SkipLocalsInit]
    public void Write(int column, int row, ReadOnlySpan<float> cell, bool isOpaque)
    {
        const int rowsAtOnce = 4;
        Span<Vector4> colors = stackalloc Vector4[TileSize * rowsAtOnce];
        Span<byte> bytes = stackalloc byte[TileSize * rowsAtOnce * MaxBytesPerPixel];
        int left = column * TileSize, top = row * TileSize;
        int width = Math.Min(TileSize, _size.Width - left), height = Math.Min(TileSize, _size.Height - top);
        var rowLength = TileSize * _bytesPerPixel;
        for (var y = 0; y < height; y += rowsAtOnce)
        {
            TileBlendKernels.ReadRows(cell, y, colors);
            var rowCount = Math.Min(rowsAtOnce, height - y);
            if (!isOpaque)
            {
                for (var i = 0; i < rowCount; i++)
                {
                    BlendRow(GetPixels(left, top + y + i, width), colors.Slice(i * TileSize, width), bytes);
                }
                continue;
            }

            Decode(MemoryMarshal.Cast<Vector4, Color>(colors));
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _format, _alpha, bytes[..(rowsAtOnce * rowLength)]);
            for (var i = 0; i < rowCount; i++)
            {
                bytes.Slice(i * rowLength, width * _bytesPerPixel).CopyTo(GetPixels(left, top + y + i, width));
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
            touched |= (colors[i].W > 0 ? 1u : 0) << i;
            opaque |= (colors[i].W >= 1 ? 1u : 0) << i;
        }
        if (touched == 0)
        {
            return;
        }

        var all = (1u << colors.Length) - 1;
        if (opaque != all)
        {
            Span<Color> below = stackalloc Color[TileSize];
            below = below[..colors.Length];
            ColorKernels.Read(pixels, _format, _alpha, below);
            Encode(below);
            for (var i = 0; i < colors.Length; i++)
            {
                // Without an alpha, its byte can be anything in pixels that belong to somebody else.
                var color = _alpha == BitmapAlpha.Opaque ? below[i].WithAlpha(1) : below[i];
                colors[i] = Color.FromPremultiplied(colors[i] + color.ToPremultiplied() * (1 - colors[i].W)).ToLinear();
            }
        }

        bytes = bytes[..pixels.Length];
        Decode(MemoryMarshal.Cast<Vector4, Color>(colors));
        ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _format, _alpha, bytes);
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

    // From linear light to the numbers of the cells, if these are encoded, and back.
    private void Encode(Span<Color> colors)
    {
        if (_isEncoded)
        {
            foreach (ref var color in colors)
            {
                var (red, green, blue) = color.ToSrgbF32();
                color = Color.FromLinear(red, green, blue, color.A);
            }
        }
    }

    private void Decode(Span<Color> colors)
    {
        if (_isEncoded)
        {
            foreach (ref var color in colors)
            {
                color = Color.FromSrgbF32(color.R, color.G, color.B, color.A);
            }
        }
    }

    private Span<byte> GetPixels(int left, int y, int width)
        => _pixels.Slice((int)((long)y * _stride) + left * _bytesPerPixel, width * _bytesPerPixel);
}
