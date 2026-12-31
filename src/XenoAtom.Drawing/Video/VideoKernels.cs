// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The loops over the rows of a video frame. The numbers of a row have 16 bits, whatever the video has.</summary>
/// <remarks>All loops do whole blocks, so the rows with 16 bits need place for <see cref="BlockWidth"/> numbers after the last one.</remarks>
internal static class VideoKernels
{
    /// <summary>The largest number of pixels that a loop does at once.</summary>
    public const int BlockWidth = 16;

    /// <summary>Reads the samples of a plane.</summary>
    /// <param name="source">The bytes of the row.</param>
    /// <param name="format">How they are stored.</param>
    /// <param name="target">Gets a number for each sample.</param>
    public static void Load(ReadOnlySpan<byte> source, in VideoFormat format, Span<ushort> target)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        if (format.BytesPerSample == 1)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, source.Length);
            ref var from = ref MemoryMarshal.GetReference(source);
            var i = 0;
            for (; i <= source.Length - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                var samples = Vector128.LoadUnsafe(ref from, (nuint)i);
                Vector128.WidenLower(samples).StoreUnsafe(ref to, (nuint)i);
                Vector128.WidenUpper(samples).StoreUnsafe(ref to, (nuint)i + 8);
            }
            for (; i < source.Length; i++)
            {
                target[i] = source[i];
            }
        }
        else
        {
            var numbers = MemoryMarshal.Cast<byte, ushort>(source);
            ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, numbers.Length);
            ref var from = ref MemoryMarshal.GetReference(numbers);
            var (shift, mask) = GetBits(format);
            var i = 0;
            for (; i <= numbers.Length - Vector128<ushort>.Count; i += Vector128<ushort>.Count)
            {
                ((Vector128.LoadUnsafe(ref from, (nuint)i) >>> shift) & Vector128.Create(mask)).StoreUnsafe(ref to, (nuint)i);
            }
            for (; i < numbers.Length; i++)
            {
                target[i] = (ushort)(numbers[i] >> shift & mask);
            }
        }
    }

    /// <summary>Reads a plane with pairs of samples.</summary>
    /// <param name="source">The bytes of the row.</param>
    /// <param name="format">How they are stored.</param>
    /// <param name="first">Gets the first sample of each pair.</param>
    /// <param name="second">Gets the second one.</param>
    public static void LoadPairs(ReadOnlySpan<byte> source, in VideoFormat format, Span<ushort> first, Span<ushort> second)
    {
        ref var toFirst = ref MemoryMarshal.GetReference(first);
        ref var toSecond = ref MemoryMarshal.GetReference(second);
        var i = 0;
        if (format.BytesPerSample == 1)
        {
            var pairs = MemoryMarshal.Cast<byte, ushort>(source);
            ArgumentOutOfRangeException.ThrowIfLessThan(Math.Min(first.Length, second.Length), pairs.Length);
            ref var from = ref MemoryMarshal.GetReference(pairs);
            for (; i <= pairs.Length - Vector128<ushort>.Count; i += Vector128<ushort>.Count)
            {
                var samples = Vector128.LoadUnsafe(ref from, (nuint)i);
                (samples & Vector128.Create((ushort)0xFF)).StoreUnsafe(ref toFirst, (nuint)i);
                (samples >>> 8).StoreUnsafe(ref toSecond, (nuint)i);
            }
            for (; i < pairs.Length; i++)
            {
                (first[i], second[i]) = ((ushort)(pairs[i] & 0xFF), (ushort)(pairs[i] >> 8));
            }
        }
        else
        {
            var pairs = MemoryMarshal.Cast<byte, uint>(source);
            ArgumentOutOfRangeException.ThrowIfLessThan(Math.Min(first.Length, second.Length), pairs.Length);
            ref var from = ref MemoryMarshal.GetReference(pairs);
            var (shift, mask) = GetBits(format);
            for (; i <= pairs.Length - Vector128<ushort>.Count; i += Vector128<ushort>.Count)
            {
                var (lower, upper) = (Vector128.LoadUnsafe(ref from, (nuint)i), Vector128.LoadUnsafe(ref from, (nuint)i + 4));
                var samples = Vector128Helper.NarrowFitting(lower & Vector128.Create(0xFFFFu), upper & Vector128.Create(0xFFFFu));
                ((samples >>> shift) & Vector128.Create(mask)).StoreUnsafe(ref toFirst, (nuint)i);
                samples = Vector128Helper.NarrowFitting(lower >>> 16, upper >>> 16);
                ((samples >>> shift) & Vector128.Create(mask)).StoreUnsafe(ref toSecond, (nuint)i);
            }
            for (; i < pairs.Length; i++)
            {
                (first[i], second[i]) = ((ushort)((ushort)pairs[i] >> shift & mask), (ushort)(pairs[i] >> 16 >> shift & mask));
            }
        }
    }

    /// <summary>Mixes two rows: <c>near · (4 − weight) + far · weight</c>.</summary>
    /// <param name="near">The first row.</param>
    /// <param name="far">The second row.</param>
    /// <param name="farWeight">The weight of the second row, from 0 to 4.</param>
    /// <param name="target">Gets as many numbers as it has place for, 4 times as large as the samples.</param>
    public static void Mix(ReadOnlySpan<ushort> near, ReadOnlySpan<ushort> far, int farWeight, Span<ushort> target)
    {
        Debug.Assert(target.Length >= Vector128<ushort>.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(near.Length, target.Length);
        ArgumentOutOfRangeException.ThrowIfLessThan(far.Length, target.Length);
        ref var fromNear = ref MemoryMarshal.GetReference(near);
        ref var fromFar = ref MemoryMarshal.GetReference(far);
        ref var to = ref MemoryMarshal.GetReference(target);
        var (weight, otherWeight) = (Vector128.Create((ushort)farWeight), Vector128.Create((ushort)(4 - farWeight)));
        for (var i = 0; i <= target.Length - Vector128<ushort>.Count; i += Vector128<ushort>.Count)
        {
            (Vector128.LoadUnsafe(ref fromNear, (nuint)i) * otherWeight + Vector128.LoadUnsafe(ref fromFar, (nuint)i) * weight).StoreUnsafe(ref to, (nuint)i);
        }
    }

    /// <summary>Makes two numbers out of each sample, for the two pixels at it. They are 4 times as large as the samples.</summary>
    /// <param name="source">The samples. The first one is at 1, and there is one more before it and after the last one.</param>
    /// <param name="evenWeight">The weight of a sample for the left pixel. The rest to 4 has the sample before it.</param>
    /// <param name="oddWeight">The weight of a sample for the right pixel. The rest to 4 has the sample after it.</param>
    /// <param name="count">The number of samples.</param>
    /// <param name="target">Gets the numbers for the pixels.</param>
    public static void Enlarge(ReadOnlySpan<ushort> source, int evenWeight, int oddWeight, int count, Span<ushort> target)
    {
        var roundedCount = (count + 7) & -8;
        ArgumentOutOfRangeException.ThrowIfLessThan(source.Length, roundedCount + 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, roundedCount * 2);
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(target);
        var (even, before) = (Vector128.Create((ushort)evenWeight), Vector128.Create((ushort)(4 - evenWeight)));
        var (odd, after) = (Vector128.Create((ushort)oddWeight), Vector128.Create((ushort)(4 - oddWeight)));
        for (var i = 0; i < roundedCount; i += 8)
        {
            var samples = Vector128.LoadUnsafe(ref from, (nuint)i + 1);
            var left = samples * even + Vector128.LoadUnsafe(ref from, (nuint)i) * before;
            var right = samples * odd + Vector128.LoadUnsafe(ref from, (nuint)i + 2) * after;
            Vector128Helper.ZipLower(left, right).StoreUnsafe(ref to, (nuint)i * 2);
            Vector128Helper.ZipUpper(left, right).StoreUnsafe(ref to, (nuint)i * 2 + 8);
        }
    }

    /// <summary>Converts a row to red, green, blue and alpha.</summary>
    /// <param name="y">The brightness of each pixel.</param>
    /// <param name="u">The first color difference.</param>
    /// <param name="v">The second one.</param>
    /// <param name="alpha">The alpha, or nothing if all pixels are opaque.</param>
    /// <param name="bitDepth">How many bits the samples had.</param>
    /// <param name="coefficients">What to do with them, for colors from 0 to 1.</param>
    /// <param name="target">Gets four bytes for each pixel.</param>
    public static void ToRgba8(ReadOnlySpan<ushort> y, ReadOnlySpan<ushort> u, ReadOnlySpan<ushort> v, ReadOnlySpan<ushort> alpha, int bitDepth, in VideoCoefficients coefficients, Span<byte> target)
    {
        if (bitDepth == 8 && !coefficients.IsIdentity)
        {
            ConvertBytes(y, u, v, alpha, coefficients, target);
        }
        else if (coefficients.IsIdentity)
        {
            Convert<ToBytes, NoMatrix>(y, u, v, alpha, coefficients.ScaleAndRound(byte.MaxValue), target);
        }
        else
        {
            Convert<ToBytes, WithMatrix>(y, u, v, alpha, coefficients.ScaleAndRound(byte.MaxValue), target);
        }
    }

    /// <summary>Converts a row to red, green, blue and alpha with 16 bits each.</summary>
    /// <inheritdoc cref="ToRgba8"/>
    /// <param name="y"/>
    /// <param name="u"/>
    /// <param name="v"/>
    /// <param name="alpha"/>
    /// <param name="coefficients"/>
    /// <param name="target">Gets eight bytes for each pixel.</param>
    public static void ToRgba16(ReadOnlySpan<ushort> y, ReadOnlySpan<ushort> u, ReadOnlySpan<ushort> v, ReadOnlySpan<ushort> alpha, in VideoCoefficients coefficients, Span<byte> target)
    {
        if (coefficients.IsIdentity)
        {
            Convert<ToNumbers, NoMatrix>(y, u, v, alpha, coefficients.ScaleAndRound(ushort.MaxValue), target);
        }
        else
        {
            Convert<ToNumbers, WithMatrix>(y, u, v, alpha, coefficients.ScaleAndRound(ushort.MaxValue), target);
        }
    }

    /// <summary>Divides colors by their alpha, in whole numbers as the shader does. A color that is larger than its alpha becomes the largest one.</summary>
    /// <param name="colors">Red, green, blue and alpha for each pixel. Without an alpha, a pixel becomes black.</param>
    public static void DivideByAlpha(Span<ushort> colors)
    {
        for (var i = 0; i <= colors.Length - 4; i += 4)
        {
            var pixel = colors.Slice(i, 4);
            uint alpha = pixel[3];
            if (alpha == ushort.MaxValue)
            {
                continue;
            }
            for (var channel = 0; channel < 3; channel++)
            {
                pixel[channel] = alpha == 0 ? (ushort)0 : (ushort)Math.Min((pixel[channel] * (uint)ushort.MaxValue + alpha / 2) / alpha, ushort.MaxValue);
            }
        }
    }

    /// <summary>Converts red, green, blue and alpha from 16 to 8 bits.</summary>
    /// <param name="colors">Four numbers for each pixel.</param>
    /// <param name="table">What a color becomes, for all of its numbers. An alpha becomes the nearest number.</param>
    /// <param name="target">Gets four bytes for each pixel.</param>
    public static void Color16ToRgba8(ReadOnlySpan<ushort> colors, ReadOnlySpan<byte> table, Span<byte> target)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(table.Length, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, colors.Length);
        ref var values = ref MemoryMarshal.GetReference(table);
        for (var i = 0; i <= colors.Length - 4; i += 4)
        {
            var pixel = colors.Slice(i, 4);
            uint red = Unsafe.Add(ref values, pixel[0]), green = Unsafe.Add(ref values, pixel[1]), blue = Unsafe.Add(ref values, pixel[2]), alpha = (pixel[3] + 128u) / 257;
            BinaryPrimitives.WriteUInt32LittleEndian(target[i..], red | green << 8 | blue << 16 | alpha << 24);
        }
    }

    // Most videos have 8 bits, and whole numbers do them faster than floats. The factors are rounded, which moves a color by about 0.001 of its steps at most.
    // With more bits, it would be up to 0.02, because the samples are larger.
    private static void ConvertBytes(ReadOnlySpan<ushort> y, ReadOnlySpan<ushort> u, ReadOnlySpan<ushort> v, ReadOnlySpan<ushort> alpha, in VideoCoefficients coefficients, Span<byte> target)
    {
        var width = target.Length / 4;
        var roundedWidth = (width + BlockWidth - 1) & -BlockWidth;
        ArgumentOutOfRangeException.ThrowIfLessThan(y.Length, roundedWidth);
        ArgumentOutOfRangeException.ThrowIfLessThan(u.Length, roundedWidth);
        ArgumentOutOfRangeException.ThrowIfLessThan(v.Length, roundedWidth);
        if (!alpha.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(alpha.Length, roundedWidth);
        }
        ref var fromY = ref MemoryMarshal.GetReference(y);
        ref var fromU = ref MemoryMarshal.GetReference(u);
        ref var fromV = ref MemoryMarshal.GetReference(v);
        ref var to = ref MemoryMarshal.GetReference(target);
        var matrix = new WholeMatrix(coefficients);
        Span<byte> last = stackalloc byte[BlockWidth * 4];
        for (var x = 0; x < width; x += BlockWidth)
        {
            var opacity = alpha.IsEmpty ? Vector128<byte>.AllBitsSet
                : Vector128Helper.NarrowFitting(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(alpha), (nuint)x), Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(alpha), (nuint)x + 8));
            var (red0, red1, green0, green1, blue0, blue1) = Multiply(ref Unsafe.Add(ref fromY, x), ref Unsafe.Add(ref fromU, x), ref Unsafe.Add(ref fromV, x), matrix);
            var (red2, red3, green2, green3, blue2, blue3) = Multiply(ref Unsafe.Add(ref fromY, x + 8), ref Unsafe.Add(ref fromU, x + 8), ref Unsafe.Add(ref fromV, x + 8), matrix);
            var isWhole = x + BlockWidth <= width;
            WriteBytes(Narrow(red0, red1, red2, red3), Narrow(green0, green1, green2, green3), Narrow(blue0, blue1, blue2, blue3), opacity,
                ref (isWhole ? ref Unsafe.Add(ref to, x * 4) : ref MemoryMarshal.GetReference(last)));
            if (!isWhole)
            {
                last[..((width - x) * 4)].CopyTo(target[(x * 4)..]);
            }
        }

        // 8 pixels
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<int> Red0, Vector128<int> Red1, Vector128<int> Green0, Vector128<int> Green1, Vector128<int> Blue0, Vector128<int> Blue1) Multiply(ref ushort y, ref ushort u, ref ushort v, in WholeMatrix matrix)
        {
            var (y0, y1) = Widen(ref y);
            var (u0, u1) = Widen(ref u);
            var (v0, v1) = Widen(ref v);
            var (brightness0, brightness1) = (y0 * matrix.Luma, y1 * matrix.Luma);
            return (
                brightness0 + matrix.RedOffset + v0 * matrix.RedV, brightness1 + matrix.RedOffset + v1 * matrix.RedV,
                brightness0 + matrix.GreenOffset + u0 * matrix.GreenU + v0 * matrix.GreenV, brightness1 + matrix.GreenOffset + u1 * matrix.GreenU + v1 * matrix.GreenV,
                brightness0 + matrix.BlueOffset + u0 * matrix.BlueU, brightness1 + matrix.BlueOffset + u1 * matrix.BlueU);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<int>, Vector128<int>) Widen(ref ushort numbers)
        {
            var values = Vector128.LoadUnsafe(ref numbers);
            return (Vector128.WidenLower(values).AsInt32(), Vector128.WidenUpper(values).AsInt32());
        }

        // Drops what is behind the point, and clips.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> Narrow(Vector128<int> a, Vector128<int> b, Vector128<int> c, Vector128<int> d) => AdvSimd.Arm64.IsSupported
            ? Vector128Helper.NarrowToBytes(AdvSimd.Arm64.UnzipOdd(a.AsInt16(), b.AsInt16()), AdvSimd.Arm64.UnzipOdd(c.AsInt16(), d.AsInt16()), WholeMatrix.FractionBits - 16)
            : Vector128Helper.NarrowToBytes(Vector128Helper.NarrowFitting(a >> WholeMatrix.FractionBits, b >> WholeMatrix.FractionBits), Vector128Helper.NarrowFitting(c >> WholeMatrix.FractionBits, d >> WholeMatrix.FractionBits));
    }

    // Writes 16 pixels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteBytes(Vector128<byte> red, Vector128<byte> green, Vector128<byte> blue, Vector128<byte> alpha, ref byte target)
    {
        var (redGreen0, redGreen1) = (Vector128Helper.ZipLower(red, green).AsUInt16(), Vector128Helper.ZipUpper(red, green).AsUInt16());
        var (blueAlpha0, blueAlpha1) = (Vector128Helper.ZipLower(blue, alpha).AsUInt16(), Vector128Helper.ZipUpper(blue, alpha).AsUInt16());
        Vector128Helper.ZipLower(redGreen0, blueAlpha0).AsByte().StoreUnsafe(ref target);
        Vector128Helper.ZipUpper(redGreen0, blueAlpha0).AsByte().StoreUnsafe(ref target, 16);
        Vector128Helper.ZipLower(redGreen1, blueAlpha1).AsByte().StoreUnsafe(ref target, 32);
        Vector128Helper.ZipUpper(redGreen1, blueAlpha1).AsByte().StoreUnsafe(ref target, 48);
    }

    private static void Convert<TWriter, TMatrix>(ReadOnlySpan<ushort> y, ReadOnlySpan<ushort> u, ReadOnlySpan<ushort> v, ReadOnlySpan<ushort> alpha, in VideoCoefficients coefficients, Span<byte> target)
        where TWriter : struct, IWriter where TMatrix : struct, IMatrix
    {
        var width = target.Length / TWriter.BytesPerPixel;
        var roundedWidth = (width + BlockWidth - 1) & -BlockWidth;
        ArgumentOutOfRangeException.ThrowIfLessThan(y.Length, roundedWidth);
        ArgumentOutOfRangeException.ThrowIfLessThan(u.Length, roundedWidth);
        ArgumentOutOfRangeException.ThrowIfLessThan(v.Length, roundedWidth);
        if (!alpha.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(alpha.Length, roundedWidth);
        }
        ref var fromY = ref MemoryMarshal.GetReference(y);
        ref var fromU = ref MemoryMarshal.GetReference(u);
        ref var fromV = ref MemoryMarshal.GetReference(v);
        ref var to = ref MemoryMarshal.GetReference(target);
        var matrix = new Matrix(coefficients);
        var x = 0;
        for (; x + BlockWidth <= width; x += BlockWidth)
        {
            var (alpha0, alpha1) = alpha.IsEmpty ? (TWriter.Opaque, TWriter.Opaque) : GetAlpha(ref Unsafe.Add(ref MemoryMarshal.GetReference(alpha), x), matrix);
            ConvertBlock(ref Unsafe.Add(ref fromY, x), ref Unsafe.Add(ref fromU, x), ref Unsafe.Add(ref fromV, x), alpha0, alpha1, matrix, ref Unsafe.Add(ref to, x * TWriter.BytesPerPixel));
        }
        if (x < width)
        {
            Span<byte> last = stackalloc byte[BlockWidth * TWriter.BytesPerPixel];
            var (alpha0, alpha1) = alpha.IsEmpty ? (TWriter.Opaque, TWriter.Opaque) : GetAlpha(ref Unsafe.Add(ref MemoryMarshal.GetReference(alpha), x), matrix);
            ConvertBlock(ref Unsafe.Add(ref fromY, x), ref Unsafe.Add(ref fromU, x), ref Unsafe.Add(ref fromV, x), alpha0, alpha1, matrix, ref MemoryMarshal.GetReference(last));
            last[..((width - x) * TWriter.BytesPerPixel)].CopyTo(target[(x * TWriter.BytesPerPixel)..]);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void ConvertBlock(ref ushort y, ref ushort u, ref ushort v, Vector128<short> alpha0, Vector128<short> alpha1, in Matrix matrix, ref byte target)
        {
            var (r0, g0, b0) = ConvertPart(ref y, ref u, ref v, matrix);
            var (r1, g1, b1) = ConvertPart(ref Unsafe.Add(ref y, 8), ref Unsafe.Add(ref u, 8), ref Unsafe.Add(ref v, 8), matrix);
            TWriter.Write(r0, r1, g0, g1, b0, b1, alpha0, alpha1, ref target);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<short>, Vector128<short>) GetAlpha(ref ushort alpha, in Matrix matrix)
        {
            var (a0, a1) = Widen(ref alpha);
            var (a2, a3) = Widen(ref Unsafe.Add(ref alpha, 8));
            var half = Vector128.Create(0.5f);
            return (TWriter.Round(a0 * matrix.Alpha + half, a1 * matrix.Alpha + half), TWriter.Round(a2 * matrix.Alpha + half, a3 * matrix.Alpha + half));
        }

        // 8 pixels
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<short> Red, Vector128<short> Green, Vector128<short> Blue) ConvertPart(ref ushort y, ref ushort u, ref ushort v, in Matrix matrix)
        {
            var (y0, y1) = Widen(ref y);
            var (u0, u1) = Widen(ref u);
            var (v0, v1) = Widen(ref v);
            var (red0, green0, blue0) = TMatrix.Apply(y0, u0, v0, matrix);
            var (red1, green1, blue1) = TMatrix.Apply(y1, u1, v1, matrix);
            return (TWriter.Round(red0, red1), TWriter.Round(green0, green1), TWriter.Round(blue0, blue1));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<float>, Vector128<float>) Widen(ref ushort numbers)
        {
            var values = Vector128.LoadUnsafe(ref numbers);
            return (Vector128.ConvertToSingle(Vector128.WidenLower(values).AsInt32()), Vector128.ConvertToSingle(Vector128.WidenUpper(values).AsInt32()));
        }
    }

    // How far the samples are shifted, and which bits then count
    private static (int Shift, ushort Mask) GetBits(in VideoFormat format) => (format.UsesUpperBits ? 16 - format.BitDepth : 0, (ushort)((1 << format.BitDepth) - 1));

    // The numbers of VideoCoefficients, each in all elements of a vector
    private readonly struct Matrix(in VideoCoefficients coefficients)
    {
        public readonly Vector128<float> Luma = Vector128.Create(coefficients.Luma);
        public readonly Vector128<float> RedV = Vector128.Create(coefficients.IsIdentity ? coefficients.ColorLuma : coefficients.RedV);
        public readonly Vector128<float> GreenU = Vector128.Create(coefficients.GreenU);
        public readonly Vector128<float> GreenV = Vector128.Create(coefficients.GreenV);
        public readonly Vector128<float> BlueU = Vector128.Create(coefficients.IsIdentity ? coefficients.ColorLuma : coefficients.BlueU);
        public readonly Vector128<float> Alpha = Vector128.Create(coefficients.Alpha);
        public readonly Vector128<float> RedOffset = Vector128.Create(coefficients.RedOffset);
        public readonly Vector128<float> GreenOffset = Vector128.Create(coefficients.GreenOffset);
        public readonly Vector128<float> BlueOffset = Vector128.Create(coefficients.BlueOffset);
    }

    // The same as whole numbers, for colors from 0 to 255 and samples with 8 bits. Black, white and gray have no error from the color differences, because the
    // offsets come from the rounded factors. No sum is larger than 32 bits: the colors are between -300 and 850.
    private readonly struct WholeMatrix
    {
        public const int FractionBits = 21;

        public readonly Vector128<int> Luma;
        public readonly Vector128<int> RedV;
        public readonly Vector128<int> GreenU;
        public readonly Vector128<int> GreenV;
        public readonly Vector128<int> BlueU;
        public readonly Vector128<int> RedOffset;
        public readonly Vector128<int> GreenOffset;
        public readonly Vector128<int> BlueOffset;

        public WholeMatrix(in VideoCoefficients coefficients)
        {
            var (luma, redV, greenU, greenV, blueU) = (Scale(coefficients.Luma), Scale(coefficients.RedV), Scale(coefficients.GreenU), Scale(coefficients.GreenV), Scale(coefficients.BlueU));
            var offset = (1 << (FractionBits - 1)) - coefficients.Black * luma;
            (Luma, RedV, GreenU, GreenV, BlueU) = (Vector128.Create(luma), Vector128.Create(redV), Vector128.Create(greenU), Vector128.Create(greenV), Vector128.Create(blueU));
            RedOffset = Vector128.Create(offset - coefficients.Middle * redV);
            GreenOffset = Vector128.Create(offset - coefficients.Middle * (greenU + greenV));
            BlueOffset = Vector128.Create(offset - coefficients.Middle * blueU);

            static int Scale(float factor) => (int)Math.Round((double)factor * byte.MaxValue * (1 << FractionBits));
        }
    }

    private interface IMatrix
    {
        static abstract (Vector128<float> Red, Vector128<float> Green, Vector128<float> Blue) Apply(Vector128<float> y, Vector128<float> u, Vector128<float> v, in Matrix matrix);
    }

    private readonly struct WithMatrix : IMatrix
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static (Vector128<float> Red, Vector128<float> Green, Vector128<float> Blue) Apply(Vector128<float> y, Vector128<float> u, Vector128<float> v, in Matrix matrix)
        {
            var brightness = y * matrix.Luma;
            return (brightness + v * matrix.RedV + matrix.RedOffset, brightness + u * matrix.GreenU + v * matrix.GreenV + matrix.GreenOffset, brightness + u * matrix.BlueU + matrix.BlueOffset);
        }
    }

    // The planes are green, blue and red.
    private readonly struct NoMatrix : IMatrix
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static (Vector128<float> Red, Vector128<float> Green, Vector128<float> Blue) Apply(Vector128<float> y, Vector128<float> u, Vector128<float> v, in Matrix matrix)
            => (v * matrix.RedV + matrix.RedOffset, y * matrix.Luma + matrix.GreenOffset, u * matrix.BlueU + matrix.BlueOffset);
    }

    private interface IWriter
    {
        static abstract int BytesPerPixel { get; }

        // The full alpha
        static abstract Vector128<short> Opaque { get; }

        // Drops what is behind the point. Numbers with 16 bits are clipped to what a pixel can have, and those with 8 bits by Write.
        static abstract Vector128<short> Round(Vector128<float> lower, Vector128<float> upper);

        // Writes 16 pixels.
        static abstract void Write(Vector128<short> red0, Vector128<short> red1, Vector128<short> green0, Vector128<short> green1, Vector128<short> blue0, Vector128<short> blue1,
            Vector128<short> alpha0, Vector128<short> alpha1, ref byte target);
    }

    private readonly struct ToBytes : IWriter
    {
        public static int BytesPerPixel => 4;

        public static Vector128<short> Opaque => Vector128.Create((short)byte.MaxValue);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<short> Round(Vector128<float> lower, Vector128<float> upper)
            => Vector128Helper.NarrowFitting(Vector128.ConvertToInt32Native(lower), Vector128.ConvertToInt32Native(upper));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Write(Vector128<short> red0, Vector128<short> red1, Vector128<short> green0, Vector128<short> green1, Vector128<short> blue0, Vector128<short> blue1,
            Vector128<short> alpha0, Vector128<short> alpha1, ref byte target)
            => WriteBytes(Vector128Helper.NarrowToBytes(red0, red1), Vector128Helper.NarrowToBytes(green0, green1), Vector128Helper.NarrowToBytes(blue0, blue1), Vector128Helper.NarrowToBytes(alpha0, alpha1), ref target);
    }

    private readonly struct ToNumbers : IWriter
    {
        public static int BytesPerPixel => 8;

        public static Vector128<short> Opaque => Vector128<short>.AllBitsSet;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<short> Round(Vector128<float> lower, Vector128<float> upper)
        {
            return Vector128Helper.NarrowFitting(Clip(lower), Clip(upper)).AsInt16();

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static Vector128<uint> Clip(Vector128<float> numbers)
                => Vector128.ConvertToInt32Native(VectorHelper.Min(Vector128Helper.ClipNegative(numbers), Vector128.Create((float)ushort.MaxValue))).AsUInt32();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Write(Vector128<short> red0, Vector128<short> red1, Vector128<short> green0, Vector128<short> green1, Vector128<short> blue0, Vector128<short> blue1,
            Vector128<short> alpha0, Vector128<short> alpha1, ref byte target)
        {
            Write8(red0.AsUInt16(), green0.AsUInt16(), blue0.AsUInt16(), alpha0.AsUInt16(), ref target);
            Write8(red1.AsUInt16(), green1.AsUInt16(), blue1.AsUInt16(), alpha1.AsUInt16(), ref Unsafe.Add(ref target, 64));

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static void Write8(Vector128<ushort> red, Vector128<ushort> green, Vector128<ushort> blue, Vector128<ushort> alpha, ref byte target)
            {
                var (redGreen0, redGreen1) = (Vector128Helper.ZipLower(red, green).AsUInt32(), Vector128Helper.ZipUpper(red, green).AsUInt32());
                var (blueAlpha0, blueAlpha1) = (Vector128Helper.ZipLower(blue, alpha).AsUInt32(), Vector128Helper.ZipUpper(blue, alpha).AsUInt32());
                Vector128Helper.ZipLower(redGreen0, blueAlpha0).AsByte().StoreUnsafe(ref target);
                Vector128Helper.ZipUpper(redGreen0, blueAlpha0).AsByte().StoreUnsafe(ref target, 16);
                Vector128Helper.ZipLower(redGreen1, blueAlpha1).AsByte().StoreUnsafe(ref target, 32);
                Vector128Helper.ZipUpper(redGreen1, blueAlpha1).AsByte().StoreUnsafe(ref target, 48);
            }
        }
    }
}
