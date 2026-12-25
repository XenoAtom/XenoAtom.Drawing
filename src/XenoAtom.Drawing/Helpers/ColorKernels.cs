// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Conversions between rows of pixels in any format and colors in linear light.</summary>
internal static class ColorKernels
{
    // The linear light of all numbers with 10 bits, and the smallest linear light that is rounded to each of them.
    private static readonly float[] s_linear10 = CreateLinear10();
    private static readonly float[] s_thresholds10 = CreateThresholds10();

    /// <summary>Reads pixels. The colors do not depend on the alpha afterwards.</summary>
    /// <param name="row">The pixels.</param>
    /// <param name="format">Their format.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="colors">The result, as many as there are pixels.</param>
    public static void Read(ReadOnlySpan<byte> row, BitmapFormat format, BitmapAlpha alpha, Span<Color> colors)
    {
        Debug.Assert(row.Length == colors.Length * format.BytesPerPixel);
        var result = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        switch (format)
        {
            case BitmapFormat.Rgba8Srgb:
                Color.FromSrgb(MemoryMarshal.Cast<byte, ColorRgba8>(row), colors);
                break;
            case BitmapFormat.Bgra8Srgb:
                Color.FromSrgb(MemoryMarshal.Cast<byte, ColorRgba8>(row), colors);
                foreach (ref var color in result)
                {
                    color = Vector128.Shuffle(color, Vector128.Create(2, 1, 0, 3));
                }
                break;
            case BitmapFormat.Gray8Srgb:
                for (var i = 0; i < result.Length; i++)
                {
                    result[i] = Color.FromSrgb(row[i], row[i], row[i]).ToLinear().AsVector128();
                }
                break;
            case BitmapFormat.Rgb10Srgb:
                var packed = MemoryMarshal.Cast<byte, uint>(row);
                for (var i = 0; i < result.Length; i++)
                {
                    var bits = packed[i];
                    result[i] = Vector128.Create(s_linear10[bits & 1023], s_linear10[bits >> 10 & 1023], s_linear10[bits >> 20 & 1023], 1);
                }
                break;
            default:
                var halves = MemoryMarshal.Cast<byte, ulong>(row);
                for (var i = 0; i < result.Length; i++)
                {
                    result[i] = HalfKernels.ToSingle(Vector128.WidenLower(Vector128.CreateScalarUnsafe(halves[i]).AsUInt16()));
                }
                break;
        }

        if (alpha == BitmapAlpha.Premultiplied)
        {
            foreach (ref var color in colors)
            {
                color = Color.FromPremultiplied(color.ToLinear());
            }
        }
    }

    /// <summary>Writes pixels. Colors that a format does not have are clipped.</summary>
    /// <param name="colors">The colors, not multiplied by their alpha. They are used for intermediate results, and contain anything afterwards.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <param name="alpha">What to do with the alpha. With <see cref="BitmapAlpha.Opaque"/>, it is lost.</param>
    /// <param name="row">The pixels.</param>
    public static void Write(Span<Color> colors, BitmapFormat format, BitmapAlpha alpha, Span<byte> row)
    {
        Debug.Assert(row.Length == colors.Length * format.BytesPerPixel);
        var source = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        if (alpha == BitmapAlpha.Premultiplied)
        {
            foreach (ref var color in colors)
            {
                color = Color.FromLinear(color.ToPremultiplied());
            }
        }

        switch (format)
        {
            case BitmapFormat.Rgba8Srgb:
                Color.ToSrgb(colors, MemoryMarshal.Cast<byte, ColorRgba8>(row));
                break;
            case BitmapFormat.Bgra8Srgb:
                foreach (ref var color in source)
                {
                    color = Vector128.Shuffle(color, Vector128.Create(2, 1, 0, 3));
                }
                Color.ToSrgb(colors, MemoryMarshal.Cast<byte, ColorRgba8>(row));
                break;
            case BitmapFormat.Gray8Srgb:
                for (var i = 0; i < source.Length; i++)
                {
                    var luminance = GetLuminance(source[i]);
                    row[i] = ((ColorRgba8)Color.FromLinear(luminance, luminance, luminance)).R;
                }
                break;
            case BitmapFormat.Rgb10Srgb:
                var packed = MemoryMarshal.Cast<byte, uint>(row);
                for (var i = 0; i < source.Length; i++)
                {
                    var color = source[i];
                    packed[i] = 0xC0000000 | Encode10(color[2]) << 20 | Encode10(color[1]) << 10 | Encode10(color[0]);
                }
                break;
            default:
                var halves = MemoryMarshal.Cast<byte, ulong>(row);
                for (var i = 0; i < source.Length; i++)
                {
                    var bits = HalfKernels.ToHalf(source[i]);
                    halves[i] = Vector128.Narrow(bits, bits).AsUInt64().ToScalar();
                }
                break;
        }

        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(row, format);
        }
    }

    /// <summary>Gets whether no color is transparent.</summary>
    public static bool IsOpaque(ReadOnlySpan<Color> colors)
    {
        foreach (var color in colors)
        {
            if (color.A < 1)
            {
                return false;
            }
        }
        return true;
    }

    // The light that the eye sees: the second row of the matrix from the primaries of sRGB to XYZ.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetLuminance(Vector128<float> color) => Vector128.Dot(color, Vector128.Create(0.21263901f, 0.71516868f, 0.07219232f, 0));

    // The number of thresholds that the value reaches, minus 1.
    private static uint Encode10(float value)
    {
        var (from, to) = (0, 1024);
        while (to - from > 1)
        {
            var middle = (from + to) >> 1;
            if (value >= s_thresholds10[middle])
            {
                from = middle;
            }
            else
            {
                to = middle;
            }
        }
        return (uint)from;
    }

    private static float[] CreateLinear10()
    {
        var result = new float[1024];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (float)ToneCurve.DecodeSrgb(i / 1023.0);
        }
        return result;
    }

    private static float[] CreateThresholds10()
    {
        var result = new float[1024];
        for (var i = 1; i < result.Length; i++)
        {
            result[i] = (float)ToneCurve.DecodeSrgb((i - 0.5) / 1023);
        }
        return result;
    }
}
