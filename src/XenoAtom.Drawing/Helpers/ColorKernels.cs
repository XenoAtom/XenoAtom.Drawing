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
    // The smallest linear light that is looked up, and its bits. All below it is rounded to 0 with 10 bits.
    private const float Smallest10 = 1 / 32768f;
    private const int Smallest10Bits = (127 - 15) << 23;

    // Numbers with the same exponent and the same first 9 bits after it are together. They differ by less than one step of the 10 bits.
    private const int GroupShift10 = 23 - 9;

    // The linear light of all numbers with 10 bits, the smallest linear light that is rounded to each of them, and to what the first number of
    // each group is rounded.
    private static readonly float[] s_linear10 = CreateLinear10();
    private static readonly float[] s_thresholds10 = CreateThresholds10();
    private static readonly ushort[] s_groups10 = CreateGroups10();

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
                // Two pixels at a time, because a vector that is loaded as a whole does not wait for the old value of its register.
                var pairs = MemoryMarshal.Cast<byte, Vector128<ushort>>(row);
                for (var i = 0; i < pairs.Length; i++)
                {
                    var target = result.Slice(i * 2, 2);
                    target[0] = HalfKernels.ToSingle(Vector128.WidenLower(pairs[i]));
                    target[1] = HalfKernels.ToSingle(Vector128.WidenUpper(pairs[i]));
                }
                if ((result.Length & 1) != 0)
                {
                    result[^1] = HalfKernels.ToSingle(Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<ulong>(row[^8..])).AsUInt16()));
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
                var pairs = MemoryMarshal.Cast<byte, Vector128<ushort>>(row);
                for (var i = 0; i < pairs.Length; i++)
                {
                    var pair = source.Slice(i * 2, 2);
                    pairs[i] = Vector128.Narrow(HalfKernels.ToHalf(pair[0]), HalfKernels.ToHalf(pair[1]));
                }
                if ((source.Length & 1) != 0)
                {
                    var bits = HalfKernels.ToHalf(source[^1]);
                    MemoryMarshal.Write(row[^8..], Vector128.Narrow(bits, bits).AsUInt64().ToScalar());
                }
                break;
        }

        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(row, format);
        }
    }

    // The light that the eye sees: the second row of the matrix from the primaries of sRGB to XYZ.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetLuminance(Vector128<float> color)
        // A straight alpha is not part of the color. Even multiplying it by zero would carry a NaN into the result.
        => Vector128.Dot(color.WithElement(3, 0), Vector128.Create(0.21263901f, 0.71516868f, 0.07219232f, 0));

    /// <summary>Encodes linear light for sRGB and rounds it to 10 bits. <c>NaN</c> becomes 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Encode10(float value)
    {
        if (!(value >= Smallest10))
        {
            return 0;
        }
        if (value >= 1)
        {
            return 1023;
        }

        // A group has one threshold at most.
        var first = s_groups10[(BitConverter.SingleToInt32Bits(value) - Smallest10Bits) >> GroupShift10];
        return value >= s_thresholds10[first + 1] ? first + 1u : first;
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
        // The last one is never reached.
        var result = new float[1025];
        for (var i = 1; i < 1024; i++)
        {
            // The first float at or above the middle, not the nearest one, which can still round down.
            var middle = ToneCurve.DecodeSrgb((i - 0.5) / 1023);
            var nearest = (float)middle;
            result[i] = nearest < middle ? float.BitIncrement(nearest) : nearest;
        }
        result[1024] = float.PositiveInfinity;
        return result;
    }

    private static ushort[] CreateGroups10()
    {
        var result = new ushort[15 << (23 - GroupShift10)];
        var value = 0;
        for (var i = 0; i < result.Length; i++)
        {
            var first = BitConverter.Int32BitsToSingle(Smallest10Bits + (i << GroupShift10));
            while (first >= s_thresholds10[value + 1])
            {
                value++;
            }
            result[i] = (ushort)value;
        }
        return result;
    }
}
