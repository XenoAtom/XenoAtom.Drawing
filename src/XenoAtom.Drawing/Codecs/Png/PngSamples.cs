// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Makes samples with 8 or 16 bits from those of a file, which can have fewer bits, a palette, or one transparent color.</summary>
internal static class PngSamples
{
    /// <summary>Gets the simplest layout that has all that is in the file.</summary>
    public static RowLayout GetLayout(PngHeader header) => header.ColorType switch
    {
        PngColorType.Palette => RowLayout.Rgba8,
        PngColorType.Gray or PngColorType.GrayAlpha => (header.HasAlpha, header.BitDepth == 16) switch
        {
            (false, false) => RowLayout.Gray8,
            (true, false) => RowLayout.GrayAlpha8,
            (false, true) => RowLayout.Gray16,
            (true, true) => RowLayout.GrayAlpha16,
        },
        _ => (header.HasAlpha, header.BitDepth == 16) switch
        {
            (false, false) => RowLayout.Rgb8,
            (true, false) => RowLayout.Rgba8,
            (false, true) => RowLayout.Rgb16,
            (true, true) => RowLayout.Rgba16,
        },
    };

    /// <summary>Converts a row.</summary>
    /// <param name="header">What the file has.</param>
    /// <param name="source">The row without its filter.</param>
    /// <param name="destination">The pixels in the layout of <see cref="GetLayout"/>. Its length gives their number.</param>
    public static void Expand(PngHeader header, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        switch (header.ColorType)
        {
            case PngColorType.Palette:
                ExpandPalette(source, header.BitDepth, header.Palette, MemoryMarshal.Cast<byte, uint>(destination));
                break;
            case PngColorType.Gray when header.TransparentColor is var (gray, _, _):
                ExpandGrayWithKey(source, header.BitDepth, gray, destination);
                break;
            case PngColorType.Gray when header.BitDepth < 8:
                ExpandGray(source, header.BitDepth, destination);
                break;
            case PngColorType.Rgb when header.TransparentColor is var (red, green, blue):
                if (header.BitDepth == 8)
                {
                    ExpandRgb8WithKey(source, (byte)red, (byte)green, (byte)blue, destination);
                }
                else
                {
                    ExpandRgb16WithKey(source, red, green, blue, MemoryMarshal.Cast<byte, ushort>(destination));
                }
                break;
            case var _ when header.BitDepth == 16:
                PixelKernels.SwapBytes16(source, destination);
                break;
            default:
                source.CopyTo(destination);
                break;
        }
    }

    /// <summary>Gets a sample that has fewer than 8 bits. The first one is in the highest bits.</summary>
    private static int GetSmallSample(ReadOnlySpan<byte> source, int index, int bitDepth)
    {
        var perByte = 8 / bitDepth;
        return source[index / perByte] >> ((perByte - 1 - index % perByte) * bitDepth) & ((1 << bitDepth) - 1);
    }

    private static void ExpandPalette(ReadOnlySpan<byte> source, int bitDepth, ReadOnlySpan<byte> palette, Span<uint> destination)
    {
        // An index has 8 bits at most, so it is always in the palette.
        var colors = MemoryMarshal.Cast<byte, uint>(palette)[..256];
        if (bitDepth == 8)
        {
            source = source[..destination.Length];
            for (var x = 0; x < destination.Length; x++)
            {
                destination[x] = colors[source[x]];
            }
            return;
        }

        for (var x = 0; x < destination.Length; x++)
        {
            destination[x] = colors[GetSmallSample(source, x, bitDepth)];
        }
    }

    private static void ExpandGray(ReadOnlySpan<byte> source, int bitDepth, Span<byte> destination)
    {
        // The largest sample is white: 255, 85 or 17 times the sample.
        var scale = 255 / ((1 << bitDepth) - 1);
        for (var x = 0; x < destination.Length; x++)
        {
            destination[x] = (byte)(GetSmallSample(source, x, bitDepth) * scale);
        }
    }

    private static void ExpandGrayWithKey(ReadOnlySpan<byte> source, int bitDepth, int key, Span<byte> destination)
    {
        // Only the lowest bits of the key count.
        key &= (1 << bitDepth) - 1;
        if (bitDepth == 16)
        {
            var pixels = MemoryMarshal.Cast<byte, ushort>(destination);
            for (var x = 0; x < pixels.Length / 2; x++)
            {
                var gray = source[x * 2] << 8 | source[x * 2 + 1];
                pixels[x * 2] = (ushort)gray;
                pixels[x * 2 + 1] = gray == key ? (ushort)0 : ushort.MaxValue;
            }
            return;
        }

        var scale = 255 / ((1 << bitDepth) - 1);
        for (var x = 0; x < destination.Length / 2; x++)
        {
            var gray = bitDepth == 8 ? source[x] : GetSmallSample(source, x, bitDepth);
            destination[x * 2] = (byte)(gray * scale);
            destination[x * 2 + 1] = gray == key ? (byte)0 : (byte)255;
        }
    }

    private static void ExpandRgb8WithKey(ReadOnlySpan<byte> source, byte red, byte green, byte blue, Span<byte> destination)
    {
        PixelKernels.Rgb8ToRgba8(source, destination);
        var key = MemoryMarshal.Read<uint>([red, green, blue, 255]);
        var transparent = MemoryMarshal.Read<uint>([red, green, blue, 0]);
        foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(destination))
        {
            if (pixel == key)
            {
                pixel = transparent;
            }
        }
    }

    private static void ExpandRgb16WithKey(ReadOnlySpan<byte> source, ushort red, ushort green, ushort blue, Span<ushort> destination)
    {
        for (var x = 0; x < destination.Length / 4; x++)
        {
            var from = source.Slice(x * 6, 6);
            var to = destination.Slice(x * 4, 4);
            to[0] = (ushort)(from[0] << 8 | from[1]);
            to[1] = (ushort)(from[2] << 8 | from[3]);
            to[2] = (ushort)(from[4] << 8 | from[5]);
            to[3] = to[0] == red && to[1] == green && to[2] == blue ? (ushort)0 : ushort.MaxValue;
        }
    }
}
