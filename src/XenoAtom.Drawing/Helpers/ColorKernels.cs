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

    // A pixel with so much alpha is opaque in every format. Where shapes are blended, their sums can be a little below 1.
    private const float OpaqueAlpha = 1 - 1 / 65536f;

    // The linear light of all numbers with 10 bits, the smallest linear light that is rounded to each of them, and to what the first number of
    // each group is rounded.
    private static readonly float[] s_linear10 = CreateLinear10();
    private static readonly float[] s_thresholds10 = CreateThresholds10();
    private static readonly ushort[] s_groups10 = CreateGroups10();

    // The matrices between the primaries, column by column.
    private static readonly Vector128<float>[] s_fromDisplayP3 = GetColumns(ColorSpaceMatrix.DisplayP3ToSrgb);
    private static readonly Vector128<float>[] s_toDisplayP3 = GetColumns(ColorSpaceMatrix.SrgbToDisplayP3);
    private static readonly Vector128<float>[] s_fromRec2020 = GetColumns(ColorSpaceMatrix.Rec2020ToSrgb);
    private static readonly Vector128<float>[] s_toRec2020 = GetColumns(ColorSpaceMatrix.SrgbToRec2020);

    /// <summary>Turns linear light with the primaries of Display P3 into the one of sRGB, also if it is multiplied by an alpha. This one stays.</summary>
    /// <param name="colors">The colors.</param>
    public static void FromDisplayP3(Span<Vector128<float>> colors) => Multiply(colors, s_fromDisplayP3);

    /// <summary>Turns linear light with the primaries of sRGB into the one of Display P3. The alpha stays.</summary>
    public static void ToDisplayP3(Span<Vector128<float>> colors) => Multiply(colors, s_toDisplayP3);

    /// <summary>The same as <see cref="FromDisplayP3(Span{Vector128{float}})"/> for four colors.</summary>
    public static PixelColors FromDisplayP3(in PixelColors colors) => Multiply(colors, s_fromDisplayP3);

    /// <summary>The same as <see cref="ToDisplayP3(Span{Vector128{float}})"/> for four colors.</summary>
    public static PixelColors ToDisplayP3(in PixelColors colors) => Multiply(colors, s_toDisplayP3);

    private static PixelColors Multiply(in PixelColors colors, Vector128<float>[] columns)
    {
        var (first, second, third) = (columns[0], columns[1], columns[2]);
        return new(
            colors.Red * first[0] + colors.Green * second[0] + colors.Blue * third[0],
            colors.Red * first[1] + colors.Green * second[1] + colors.Blue * third[1],
            colors.Red * first[2] + colors.Green * second[2] + colors.Blue * third[2], colors.Alpha);
    }

    /// <summary>Turns linear light with the primaries of Rec. 2020 into the one of sRGB. The alpha stays.</summary>
    public static void FromRec2020(Span<Vector128<float>> colors) => Multiply(colors, s_fromRec2020);

    /// <summary>Turns linear light with the primaries of sRGB into the one of Rec. 2020. The alpha stays.</summary>
    public static void ToRec2020(Span<Vector128<float>> colors) => Multiply(colors, s_toRec2020);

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
                ReadFourBytes(row, alpha, colors);
                break;
            case BitmapFormat.Rgba8DisplayP3:
                ReadFourBytes(row, alpha, colors);
                FromDisplayP3(result);
                break;
            case BitmapFormat.Bgra8Srgb:
                ReadFourBytes(row, alpha, colors);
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
                if (Vector256.IsHardwareAccelerated)
                {
                    var wide = MemoryMarshal.Cast<Color, Vector256<float>>(colors)[..pairs.Length];
                    for (var i = 0; i < wide.Length; i++)
                    {
                        wide[i] = HalfKernels.ToSingle(pairs[i]);
                    }
                }
                else
                {
                    for (var i = 0; i < pairs.Length; i++)
                    {
                        var target = result.Slice(i * 2, 2);
                        target[0] = HalfKernels.ToSingle(Vector128.WidenLower(pairs[i]));
                        target[1] = HalfKernels.ToSingle(Vector128.WidenUpper(pairs[i]));
                    }
                }
                if ((result.Length & 1) != 0)
                {
                    result[^1] = HalfKernels.ToSingle(Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<ulong>(row[^8..])).AsUInt16()));
                }
                break;
        }

        if (IsMultipliedLight(format, alpha))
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
        if (IsMultipliedLight(format, alpha))
        {
            foreach (ref var color in colors)
            {
                color = Color.FromLinear(color.ToPremultiplied());
            }
        }

        switch (format)
        {
            case BitmapFormat.Rgba8Srgb:
                WriteFourBytes(colors, alpha, row);
                break;
            case BitmapFormat.Rgba8DisplayP3:
                Multiply(source, s_toDisplayP3);
                WriteFourBytes(colors, alpha, row);
                break;
            case BitmapFormat.Bgra8Srgb:
                foreach (ref var color in source)
                {
                    color = Vector128.Shuffle(color, Vector128.Create(2, 1, 0, 3));
                }
                WriteFourBytes(colors, alpha, row);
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
                if (Vector256.IsHardwareAccelerated)
                {
                    var wide = MemoryMarshal.Cast<Color, Vector256<float>>(colors)[..pairs.Length];
                    for (var i = 0; i < wide.Length; i++)
                    {
                        pairs[i] = HalfKernels.ToFiniteHalf(wide[i]);
                    }
                }
                else
                {
                    for (var i = 0; i < pairs.Length; i++)
                    {
                        var pair = source.Slice(i * 2, 2);
                        pairs[i] = HalfKernels.ToFiniteHalf(pair[0], pair[1]);
                    }
                }
                if ((source.Length & 1) != 0)
                {
                    MemoryMarshal.Write(row[^8..], HalfKernels.ToFiniteHalf(source[^1], source[^1]).AsUInt64().ToScalar());
                }
                break;
        }

        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(row, format);
        }
    }

    /// <summary>Reads pixels as encoded numbers of <paramref name="blendSpace"/>, and not as linear light. The colors do not depend on the alpha afterwards.</summary>
    /// <param name="row">The pixels.</param>
    /// <param name="format">Their format.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="colors">The result, as many as there are pixels.</param>
    /// <param name="blendSpace">The encoded blend space.</param>
    /// <param name="isEncodedFloat">Whether <see cref="BitmapFormat.RgbaF16Linear"/> holds encoded half floats instead of linear light.</param>
    public static void ReadEncoded(ReadOnlySpan<byte> row, BitmapFormat format, BitmapAlpha alpha, Span<Color> colors, BlendSpace blendSpace = BlendSpace.EncodedSrgb, bool isEncodedFloat = false)
    {
        var isDirectByte = !isEncodedFloat && (blendSpace == BlendSpace.EncodedDisplayP3
            ? format == BitmapFormat.Rgba8DisplayP3
            : format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb);
        if (!isDirectByte || alpha == BitmapAlpha.PremultipliedLinear)
        {
            ReadEncodedSlow(row, format, alpha, colors, blendSpace, isEncodedFloat);
            return;
        }

        var result = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        for (var i = 0; i < pixels.Length; i++)
        {
            var bits = format == BitmapFormat.Bgra8Srgb ? SwapRedBlue(pixels[i]) : pixels[i];
            result[i] = GetNumbers(bits) / 255;
        }
        if (alpha == BitmapAlpha.PremultipliedEncoded)
        {
            foreach (ref var color in result)
            {
                color = color[3] < 1 ? Divide(color) : color;
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ReadEncodedSlow(ReadOnlySpan<byte> row, BitmapFormat format, BitmapAlpha alpha, Span<Color> colors, BlendSpace blendSpace, bool isEncodedFloat)
    {
        var result = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        if (isEncodedFloat && format == BitmapFormat.RgbaF16Linear)
        {
            Read(row, format, BitmapAlpha.Straight, colors);
            if (alpha == BitmapAlpha.PremultipliedEncoded)
            {
                foreach (ref var color in result)
                {
                    var a = color[3];
                    color = a > 0 ? (color / a).WithElement(3, Math.Clamp(a, 0f, 1f)) : Vector128<float>.Zero;
                }
            }
            else if (alpha == BitmapAlpha.Opaque)
            {
                foreach (ref var color in result)
                {
                    color = color.WithElement(3, 1f);
                }
            }
            return;
        }

        Read(row, format, alpha, colors);
        if (blendSpace.IsDisplayP3())
        {
            ToDisplayP3(result);
        }
        ref var lines = ref SrgbLines.Reference;
        foreach (ref var color in result)
        {
            color = Encode(color, ref lines).WithElement(3, color[3]);
        }
    }

    /// <summary>Writes pixels whose colors are encoded numbers of <paramref name="blendSpace"/>, and not linear light. What is outside of 0 to 1 is clipped for 8-bit formats, and NaN is 0.</summary>
    /// <param name="colors">The colors, not multiplied by their alpha. They are used for intermediate results, and contain anything afterwards.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <param name="alpha">What to do with the alpha. With <see cref="BitmapAlpha.Opaque"/>, it is lost.</param>
    /// <param name="row">The pixels.</param>
    /// <param name="blendSpace">The encoded blend space.</param>
    /// <param name="isEncodedFloat">Whether <see cref="BitmapFormat.RgbaF16Linear"/> holds encoded half floats instead of linear light.</param>
    public static void WriteEncoded(Span<Color> colors, BitmapFormat format, BitmapAlpha alpha, Span<byte> row, BlendSpace blendSpace = BlendSpace.EncodedSrgb, bool isEncodedFloat = false)
    {
        var isDirectByte = !isEncodedFloat && (blendSpace == BlendSpace.EncodedDisplayP3
            ? format == BitmapFormat.Rgba8DisplayP3
            : format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb);
        if (!isDirectByte)
        {
            WriteEncodedSlow(colors, format, alpha, row, blendSpace, isEncodedFloat);
            return;
        }
        var source = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        if (alpha == BitmapAlpha.PremultipliedLinear)
        {
            // The alpha multiplies light, and not the numbers of sRGB. An opaque pixel keeps them.
            ref var lines = ref SrgbLines.Reference;
            foreach (ref var color in source)
            {
                if (!(color[3] >= OpaqueAlpha))
                {
                    color = Encode(Decode(color) * color[3], ref lines).WithElement(3, color[3]);
                }
            }
        }
        else if (alpha == BitmapAlpha.PremultipliedEncoded)
        {
            foreach (ref var color in source)
            {
                // Even the next 16-bit alpha below 1 can change which byte is nearest.
                color = color[3] >= 1 ? color : MultiplyByAlpha(color);
            }
        }

        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        var i = 0;
        for (; i + 4 <= source.Length; i += 4)
        {
            var four = source.Slice(i, 4);
            var lower = Vector128Helper.NarrowFitting(GetSteps(four[0]), GetSteps(four[1]));
            var upper = Vector128Helper.NarrowFitting(GetSteps(four[2]), GetSteps(four[3]));
            Vector128Helper.NarrowFitting(lower.AsUInt16(), upper.AsUInt16()).AsUInt32().CopyTo(pixels[i..]);
        }
        for (; i < source.Length; i++)
        {
            var values = Vector128.Narrow(GetSteps(source[i]), Vector128<int>.Zero);
            pixels[i] = Vector128.Narrow(values, values).AsUInt32().ToScalar();
        }
        if (format == BitmapFormat.Bgra8Srgb)
        {
            foreach (ref var pixel in pixels)
            {
                pixel = SwapRedBlue(pixel);
            }
        }
        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(row, format);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WriteEncodedSlow(Span<Color> colors, BitmapFormat format, BitmapAlpha alpha, Span<byte> row, BlendSpace blendSpace, bool isEncodedFloat)
    {
        var source = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        if (isEncodedFloat && format == BitmapFormat.RgbaF16Linear)
        {
            if (alpha == BitmapAlpha.PremultipliedEncoded)
            {
                foreach (ref var color in source)
                {
                    var a = Math.Clamp(color[3], 0f, 1f);
                    color = a > 0 ? (color * a).WithElement(3, a) : Vector128<float>.Zero;
                }
            }
            Write(colors, format, alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.Straight, row);
            return;
        }
        foreach (ref var color in source)
        {
            color = Decode(color).WithElement(3, color[3]);
        }
        if (blendSpace.IsDisplayP3())
        {
            FromDisplayP3(source);
        }
        Write(colors, format, alpha, row);
    }

    /// <summary>Writes opaque colors in linear light with the bytes that <see cref="WriteEncoded"/> gives for their numbers of sRGB.</summary>
    /// <param name="colors">The colors. Each alpha is 1, or was rounded beside it.</param>
    /// <param name="format">The format of the pixels, with four numbers of 8 bits.</param>
    /// <param name="row">The pixels.</param>
    /// <remarks>
    /// The table for bytes is faster than the lines that give a number of sRGB. It is exact, and the lines nearly: for all floats, they give another byte only up to
    /// 72 floats beside the middle of two bytes. There the lines decide, as they do for all other images.
    /// </remarks>
    public static void WriteLightAsEncoded(ReadOnlySpan<Vector4> colors, BitmapFormat format, Span<byte> row)
    {
        Debug.Assert(format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb);
        var pixels = MemoryMarshal.Cast<byte, uint>(row)[..colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i].AsVector128();
            var pixel = SrgbKernels.EncodeOpaque(color, out var isNearMiddle);
            pixels[i] = isNearMiddle ? EncodeOpaque(color) : pixel;
        }
        if (format == BitmapFormat.Bgra8Srgb)
        {
            PixelKernels.SwapRedBlue(row, row);
        }

        // As GradientKernels.ToTarget and WriteEncoded do it for a whole cell.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static uint EncodeOpaque(Vector128<float> color)
        {
            var alpha = Vector128.Create(color[3]);
            var steps = GetSteps(SrgbLines.Encode(color / alpha, ref SrgbLines.Reference) * alpha);
            var values = Vector128.Narrow(steps, steps);
            return Vector128.Narrow(values, values).AsUInt32().ToScalar() | 0xFF000000;
        }
    }

    // Whether the numbers are light that is multiplied by the alpha, and encoded afterwards. Light that is not encoded has only one way to do it.
    private static bool IsMultipliedLight(BitmapFormat format, BitmapAlpha alpha)
        => alpha == BitmapAlpha.PremultipliedLinear || alpha == BitmapAlpha.PremultipliedEncoded && format.IsLinear;

    private static void ReadFourBytes(ReadOnlySpan<byte> row, BitmapAlpha alpha, Span<Color> colors)
    {
        var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(row);
        if (alpha != BitmapAlpha.PremultipliedEncoded)
        {
            Color.FromSrgb(pixels, colors);
            return;
        }

        // Pixels that are opaque keep the exact light of their numbers.
        for (var i = 0; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            if (pixel.A == 255)
            {
                colors[i] = pixel;
            }
            else if (pixel.A == 0)
            {
                colors[i] = default;
            }
            else
            {
                var numbers = Divide(GetNumbers(pixel.Value) / 255);
                colors[i] = Color.FromLinear(VectorMath.DecodeSrgb(numbers).WithElement(3, numbers[3]).AsVector4());
            }
        }
    }

    private static void WriteFourBytes(Span<Color> colors, BitmapAlpha alpha, Span<byte> row)
    {
        if (alpha != BitmapAlpha.PremultipliedEncoded)
        {
            Color.ToSrgb(colors, MemoryMarshal.Cast<byte, ColorRgba8>(row));
            return;
        }

        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        ref var lines = ref SrgbLines.Reference;
        for (var i = 0; i < pixels.Length; i++)
        {
            var color = colors[i].ToLinear().AsVector128();
            if (color[3] >= 1)
            {
                pixels[i] = SrgbKernels.Encode(color);
            }
            else if (!(color[3] > 0))
            {
                pixels[i] = 0;
            }
            else
            {
                var steps = GetSteps(MultiplyByAlpha(Encode(color, ref lines).WithElement(3, color[3])));
                var values = Vector128.Narrow(steps, steps);
                pixels[i] = Vector128.Narrow(values, values).AsUInt32().ToScalar();
            }
        }
    }

    // Four bytes as numbers
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetNumbers(uint bits)
        => Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(bits).AsByte())).AsInt32());

    // From numbers that are multiplied by their alpha to ones that are not. None is larger than the alpha, and without an alpha there is no color.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Divide(Vector128<float> color)
    {
        var alpha = color[3];
        return alpha > 0 ? (Vector128.MinNative(color, Vector128.Create(alpha)) / alpha).WithElement(3, alpha) : Vector128<float>.Zero;
    }

    // The other way, for numbers that can be anything
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> MultiplyByAlpha(Vector128<float> color)
    {
        color = Vector128.MinNative(Vector128Helper.ClipNegative(color), Vector128<float>.One);
        return (color * color[3]).WithElement(3, color[3]);
    }

    // Most pixels only have numbers from 0 to 1.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Encode(Vector128<float> light, ref float lines)
    {
        return Vector128.GreaterThanOrEqualAll(light, Vector128<float>.Zero) && Vector128.LessThanOrEqualAll(light, Vector128<float>.One) ? SrgbLines.Encode(light, ref lines) : EncodeAny(light);

        // The functions for sRGB give any number for NaN. Here it stays, so that it becomes 0 at the end.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Vector128<float> EncodeAny(Vector128<float> light) => Vector128.ConditionalSelect(Vector128.Equals(light, light), VectorMath.EncodeSrgb(light), light);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> EncodeSrgb(Vector128<float> light)
    {
        ref var lines = ref SrgbLines.Reference;
        return Encode(light, ref lines);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Decode(Vector128<float> numbers) => Vector128.ConditionalSelect(Vector128.Equals(numbers, numbers), VectorMath.DecodeSrgb(numbers), numbers);

    // The nearest of 255 steps.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> GetSteps(Vector128<float> numbers)
    {
        numbers = Vector128.MinNative(Vector128Helper.ClipNegative(numbers), Vector128<float>.One);
        return Vector128.ConvertToInt32Native(numbers * 255 + Vector128.Create(0.5f));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint SwapRedBlue(uint pixel) => (pixel & 0xFF00FF00) | BitOperations.RotateLeft(pixel & 0x00FF00FF, 16);

    private static void Multiply(Span<Vector128<float>> colors, Vector128<float>[] matrix)
    {
        var (column0, column1, column2) = (matrix[0], matrix[1], matrix[2]);
        foreach (ref var color in colors)
        {
            color = (column0 * color[0] + column1 * color[1] + column2 * color[2]).WithElement(3, color[3]);
        }
    }

    private static Vector128<float>[] GetColumns(ColorSpaceMatrix matrix) => [ToVector(matrix.Column0), ToVector(matrix.Column1), ToVector(matrix.Column2)];

    private static Vector128<float> ToVector(ColorVector column) => Vector128.Create((float)column.X, (float)column.Y, (float)column.Z, 0);

    // The light that the eye sees: the second row of the matrix from the primaries of sRGB to XYZ.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float GetLuminance(Vector128<float> color)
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
