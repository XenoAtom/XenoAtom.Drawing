// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// The pixels that an opaque image with an opacity gives over one color, such as a photo that fades in. Each number of a pixel depends only on the same one
/// of the image, so the 256 values of a byte are computed once, and then looked up. Each thread needs one of its own.
/// </summary>
internal sealed class FadedImage
{
    private const int Count = byte.MaxValue + 1;

    // For each of the first three bytes of a pixel in the target, the pixel with only this byte. The first ones also have the alpha.
    private readonly uint[] _table = new uint[3 * Count];

    // What the table is for. No image has a negative opacity.
    private float _opacity = -1;
    private Vector4 _color;

    /// <summary>Forgets the table, because the next one can be for another target.</summary>
    public void Clear() => _opacity = -1;

    /// <summary>Gets the table that <see cref="Write"/> needs.</summary>
    /// <param name="target">The target, with 8 bits for each number.</param>
    /// <param name="paintTarget">What it gets instead of colors in linear light.</param>
    /// <param name="opacity">The opacity of the image.</param>
    /// <param name="color">The opaque color that is below it.</param>
    public ReadOnlySpan<uint> GetTable(in CellTarget target, GpuPaintTarget paintTarget, float opacity, Vector4 color)
    {
        if (opacity != _opacity || color != _color)
        {
            CreateTable(target, paintTarget, opacity, color);
        }
        return _table;
    }

    // The 256 grays fill exactly one cell. It is drawn as each other one, so the bytes are the same.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CreateTable(in CellTarget target, GpuPaintTarget paintTarget, float opacity, Vector4 color)
    {
        Span<uint> pixels = stackalloc uint[Count];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = 0xFF000000 | (uint)i * 0x010101;
        }
        Span<Vector4> colors = stackalloc Vector4[Count];
        ImageShrinker.ReadRow(MemoryMarshal.AsBytes(pixels), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, colors);

        Span<float> image = stackalloc float[TileBlendKernels.CellLength], cell = stackalloc float[TileBlendKernels.CellLength];
        TileBlendKernels.WriteRows(colors, TileBox.All, image);
        GradientKernels.ToTarget(image, TileBox.All, paintTarget);
        GradientKernels.Multiply(image, TileBox.All, opacity);
        TileBlendKernels.Fill(cell, color);
        TileBlendKernels.Blend(cell, image, isOpaque: true);
        for (var row = 0; row < TileBuilder.TileSize; row += 4)
        {
            TileBlendKernels.ReadRows(cell, row, colors.Slice(row * TileBuilder.TileSize, 4 * TileBuilder.TileSize));
        }
        target.ConvertOpaque(colors, MemoryMarshal.AsBytes(pixels));

        for (var i = 0; i < pixels.Length; i++)
        {
            _table[i] = pixels[i] & 0xFF0000FF;
            _table[i + Count] = pixels[i] & 0x0000FF00;
            _table[i + 2 * Count] = pixels[i] & 0x00FF0000;
        }
        (_opacity, _color) = (opacity, color);
    }

    /// <summary>Writes pixels.</summary>
    /// <param name="table">The table.</param>
    /// <param name="image">The pixels of the image.</param>
    /// <param name="target">Gets as many pixels.</param>
    /// <param name="isSwapped">Whether red and blue have the other order in the target.</param>
    public static void Write(ReadOnlySpan<uint> table, ReadOnlySpan<byte> image, Span<byte> target, bool isSwapped)
    {
        var source = MemoryMarshal.Cast<byte, uint>(image);
        var pixels = MemoryMarshal.Cast<byte, uint>(target)[..source.Length];
        ref var values = ref MemoryMarshal.GetReference(table[..(3 * Count)]);
        for (var i = 0; i < source.Length; i++)
        {
            var pixel = source[i];
            uint first = (byte)pixel, last = (byte)(pixel >> 16);
            if (isSwapped)
            {
                (first, last) = (last, first);
            }
            pixels[i] = Unsafe.Add(ref values, first) | Unsafe.Add(ref values, Count + (uint)(byte)(pixel >> 8)) | Unsafe.Add(ref values, 2 * Count + last);
        }
    }
}
