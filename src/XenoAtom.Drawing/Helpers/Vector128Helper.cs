// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Operations that <see cref="Vector128"/> does not have, as one or a few instructions on ARM64 and x64.</summary>
internal static class Vector128Helper
{
    /// <summary>Takes elements from the lower halves in turn: a0, b0, a1, b1...</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<uint> ZipLower(Vector128<uint> a, Vector128<uint> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(a, b)
            : Sse2.IsSupported ? Sse2.UnpackLow(a, b)
            : Vector128.Create(a[0], b[0], a[1], b[1]);

    /// <summary>Takes elements from the upper halves in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<uint> ZipUpper(Vector128<uint> a, Vector128<uint> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(a, b)
            : Sse2.IsSupported ? Sse2.UnpackHigh(a, b)
            : Vector128.Create(a[2], b[2], a[3], b[3]);

    /// <summary>Puts the lower halves into one vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> ZipLower(Vector128<ulong> a, Vector128<ulong> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(a, b)
            : Sse2.IsSupported ? Sse2.UnpackLow(a, b)
            : Vector128.Create(a[0], b[0]);

    /// <summary>Puts the upper halves into one vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> ZipUpper(Vector128<ulong> a, Vector128<ulong> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(a, b)
            : Sse2.IsSupported ? Sse2.UnpackHigh(a, b)
            : Vector128.Create(a[1], b[1]);

    /// <inheritdoc cref="ZipLower(Vector128{uint}, Vector128{uint})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> ZipLower(Vector128<ushort> a, Vector128<ushort> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(a, b)
            : Sse2.IsSupported ? Sse2.UnpackLow(a, b)
            : Vector128.Create(a[0], b[0], a[1], b[1], a[2], b[2], a[3], b[3]);

    /// <inheritdoc cref="ZipUpper(Vector128{uint}, Vector128{uint})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> ZipUpper(Vector128<ushort> a, Vector128<ushort> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(a, b)
            : Sse2.IsSupported ? Sse2.UnpackHigh(a, b)
            : Vector128.Create(a[4], b[4], a[5], b[5], a[6], b[6], a[7], b[7]);

    /// <inheritdoc cref="ZipLower(Vector128{uint}, Vector128{uint})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> ZipLower(Vector128<byte> a, Vector128<byte> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(a, b)
            : Sse2.IsSupported ? Sse2.UnpackLow(a, b)
            : (Vector128.WidenLower(a) | Vector128.WidenLower(b) << 8).AsByte();

    /// <inheritdoc cref="ZipUpper(Vector128{uint}, Vector128{uint})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> ZipUpper(Vector128<byte> a, Vector128<byte> b)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(a, b)
            : Sse2.IsSupported ? Sse2.UnpackHigh(a, b)
            : (Vector128.WidenUpper(a) | Vector128.WidenUpper(b) << 8).AsByte();

    /// <summary>Makes negative numbers and <c>NaN</c> 0.</summary>
    /// <param name="numbers">The numbers.</param>
    /// <returns>The numbers that are not below 0. No 0 has a sign.</returns>
    /// <remarks>On x64, the maximum is its second number when one of the two is <c>NaN</c>, and also when both are 0.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> ClipNegative(Vector128<float> numbers)
        => Sse.IsSupported ? Sse.Max(numbers, Vector128<float>.Zero) : numbers & Vector128.GreaterThan(numbers, Vector128<float>.Zero);

    /// <summary>Computes <c>a * factorA + b * factorB</c> with 32 bits.</summary>
    /// <param name="a">The first numbers.</param>
    /// <param name="b">The second numbers.</param>
    /// <param name="factorA">What the first numbers are multiplied by. Give a constant.</param>
    /// <param name="factorB">What the second numbers are multiplied by. Give a constant.</param>
    /// <returns>The sums of the lower halves, and of the upper ones.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (Vector128<int> Lower, Vector128<int> Upper) MultiplyAdd(Vector128<short> a, Vector128<short> b, short factorA, short factorB)
    {
        if (AdvSimd.IsSupported)
        {
            var (vectorA, vectorB) = (Vector128.Create(factorA), Vector128.Create(factorB));
            return (AdvSimd.MultiplyWideningLowerAndAdd(AdvSimd.MultiplyWideningLower(a.GetLower(), vectorA.GetLower()), b.GetLower(), vectorB.GetLower()),
                AdvSimd.MultiplyWideningUpperAndAdd(AdvSimd.MultiplyWideningUpper(a, vectorA), b, vectorB));
        }
        if (Sse2.IsSupported)
        {
            var factors = Vector128.Create((factorB << 16) | (ushort)factorA).AsInt16();
            return (Sse2.MultiplyAddAdjacent(Sse2.UnpackLow(a, b), factors), Sse2.MultiplyAddAdjacent(Sse2.UnpackHigh(a, b), factors));
        }
        return (Vector128.WidenLower(a) * factorA + Vector128.WidenLower(b) * factorB, Vector128.WidenUpper(a) * factorA + Vector128.WidenUpper(b) * factorB);
    }

    /// <summary>Multiplies, and gives the upper 16 bits of the products.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> MultiplyHigh(Vector128<ushort> a, Vector128<ushort> b)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.UnzipOdd(AdvSimd.MultiplyWideningLower(a.GetLower(), b.GetLower()).AsUInt16(), AdvSimd.MultiplyWideningUpper(a, b).AsUInt16());
        }
        if (Sse2.IsSupported)
        {
            return Sse2.MultiplyHigh(a, b);
        }
        return Vector128.Narrow(Vector128.WidenLower(a) * Vector128.WidenLower(b) >>> 16, Vector128.WidenUpper(a) * Vector128.WidenUpper(b) >>> 16);
    }

    /// <summary>Multiplies by a number that is not negative, and gives the upper 16 bits of the products.</summary>
    /// <param name="value">The numbers.</param>
    /// <param name="factor">What they are multiplied by. Give a constant.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<short> MultiplyHigh(Vector128<short> value, short factor)
    {
        if (AdvSimd.IsSupported)
        {
            // The instruction doubles the product.
            return AdvSimd.MultiplyDoublingSaturateHigh(value, Vector128.Create(factor)) >> 1;
        }
        if (Sse2.IsSupported)
        {
            return Sse2.MultiplyHigh(value, Vector128.Create(factor));
        }
        return Vector128.Narrow(Vector128.WidenLower(value) * factor >> 16, Vector128.WidenUpper(value) * factor >> 16);
    }

    /// <summary>Computes <c>value * factor / 256</c>, rounded down, for numbers up to 255.</summary>
    /// <param name="value">The numbers.</param>
    /// <param name="factor">What they are multiplied by. Give a constant.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> MultiplyByte(Vector128<ushort> value, ushort factor)
    {
        if (AdvSimd.IsSupported)
        {
            // The instruction doubles the product, and has no unsigned form. So the upper bit of the factor, 128 times the number, is added.
            var shifted = (value << 7).AsInt16();
            var product = AdvSimd.MultiplyDoublingSaturateHigh(shifted, Vector128.Create((short)(factor & 0x7FFF)));
            return (factor > 0x7FFF ? product + shifted : product).AsUInt16();
        }
        return MultiplyHigh(value << 8, Vector128.Create(factor));
    }

    /// <summary>Computes <c>a * factorA + b * factorB</c> of the lower 8 numbers, with 16 bits.</summary>
    /// <param name="a">The first numbers.</param>
    /// <param name="b">The second numbers.</param>
    /// <param name="factorA">What the first numbers are multiplied by. Give a constant.</param>
    /// <param name="factorB">What the second numbers are multiplied by. Give a constant. The sum of both is 128 at most.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> MultiplyAddLower(Vector128<byte> a, Vector128<byte> b, byte factorA, byte factorB)
    {
        if (AdvSimd.IsSupported)
        {
            return AdvSimd.MultiplyWideningLowerAndAdd(AdvSimd.MultiplyWideningLower(a.GetLower(), Vector64.Create(factorA)), b.GetLower(), Vector64.Create(factorB));
        }
        if (Ssse3.IsSupported)
        {
            return Ssse3.MultiplyAddAdjacent(Sse2.UnpackLow(a, b), Vector128.Create((ushort)(factorA | factorB << 8)).AsSByte()).AsUInt16();
        }
        return Vector128.WidenLower(a) * factorA + Vector128.WidenLower(b) * factorB;
    }

    /// <summary>
    /// Puts the numbers of two vectors into one, as <see cref="Vector128.Narrow(Vector128{ushort}, Vector128{ushort})"/> does, if all of them fit.
    /// That method drops the upper bits of larger numbers, which x64 has no single instruction for.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> NarrowFitting(Vector128<ushort> lower, Vector128<ushort> upper)
        => Sse2.IsSupported ? Sse2.PackUnsignedSaturate(lower.AsInt16(), upper.AsInt16()) : Vector128.Narrow(lower, upper);

    /// <inheritdoc cref="NarrowFitting(Vector128{ushort}, Vector128{ushort})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> NarrowFitting(Vector128<uint> lower, Vector128<uint> upper)
        => Sse41.IsSupported ? Sse41.PackUnsignedSaturate(lower.AsInt32(), upper.AsInt32()) : Vector128.Narrow(lower, upper);

    /// <inheritdoc cref="NarrowFitting(Vector128{ushort}, Vector128{ushort})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<short> NarrowFitting(Vector128<int> lower, Vector128<int> upper)
        => Sse2.IsSupported ? Sse2.PackSignedSaturate(lower, upper) : Vector128.Narrow(lower, upper);

    /// <summary>Puts the numbers of two vectors into one. Those below 0 become 0, and those above 255 become 255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> NarrowToBytes(Vector128<short> lower, Vector128<short> upper)
        => AdvSimd.IsSupported ? AdvSimd.ExtractNarrowingSaturateUnsignedUpper(AdvSimd.ExtractNarrowingSaturateUnsignedLower(lower), upper)
            : Sse2.IsSupported ? Sse2.PackUnsignedSaturate(lower, upper)
            : Vector128.NarrowWithSaturation(Vector128.Max(lower, Vector128<short>.Zero).AsUInt16(), Vector128.Max(upper, Vector128<short>.Zero).AsUInt16());

    /// <summary>Divides by a power of 2, and puts the numbers of two vectors into one. Those below 0 become 0, and those above 255 become 255.</summary>
    /// <param name="lower">The first numbers.</param>
    /// <param name="upper">The numbers after them.</param>
    /// <param name="shift">How many bits the numbers are shifted to the right, 1 to 8.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> NarrowToBytes(Vector128<short> lower, Vector128<short> upper, [ConstantExpected(Min = 1, Max = 8)] byte shift)
        => AdvSimd.IsSupported
            ? AdvSimd.ShiftRightArithmeticNarrowingSaturateUnsignedUpper(AdvSimd.ShiftRightArithmeticNarrowingSaturateUnsignedLower(lower, shift), upper, shift)
            : NarrowToBytes(lower >> shift, upper >> shift);

    /// <inheritdoc cref="NarrowToBytes(Vector128{short}, Vector128{short}, byte)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> NarrowToBytes(Vector128<ushort> lower, Vector128<ushort> upper, [ConstantExpected(Min = 1, Max = 8)] byte shift)
        => AdvSimd.IsSupported
            ? AdvSimd.ShiftRightLogicalNarrowingSaturateUpper(AdvSimd.ShiftRightLogicalNarrowingSaturateLower(lower, shift), upper, shift)
            : NarrowToBytes((lower >>> shift).AsInt16(), (upper >>> shift).AsInt16());

    /// <summary>Reads 8 bytes into the lower half of a vector. The upper half can have anything.</summary>
    /// <remarks>
    /// They are read as a number with a floating point, which goes straight into the vector register. ARM64 takes a whole number through another register, and
    /// then puts it into a part of the vector register. This has to wait for what was in it before, so the rounds of a loop cannot overlap.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> Load8Bytes(ref byte source) => Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<double>(ref source)).AsByte();

    /// <summary>Reads 4 bytes into the first quarter of a vector. The rest can have anything.</summary>
    /// <inheritdoc cref="Load8Bytes"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> Load4Bytes(ref byte source) => Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<float>(ref source)).AsByte();

    /// <summary>Writes the lower half of a vector. On x64, <see cref="Vector128.GetLower{T}"/> would go over the stack.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StoreLower(Vector128<byte> value, ref byte destination)
    {
        if (Sse2.IsSupported)
        {
            Unsafe.WriteUnaligned(ref destination, value.AsUInt64().ToScalar());
        }
        else
        {
            value.GetLower().StoreUnsafe(ref destination);
        }
    }

    /// <summary>Writes the upper half of a vector.</summary>
    /// <inheritdoc cref="StoreLower"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StoreUpper(Vector128<byte> value, ref byte destination)
    {
        if (Sse2.IsSupported)
        {
            Unsafe.WriteUnaligned(ref destination, value.AsUInt64().GetElement(1));
        }
        else
        {
            value.GetUpper().StoreUnsafe(ref destination);
        }
    }

    /// <summary>Exchanges the rows and the columns of a block of 4 × 4 numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Transpose(ref Vector128<float> r0, ref Vector128<float> r1, ref Vector128<float> r2, ref Vector128<float> r3)
    {
        // The rows 0 and 2, and 1 and 3 in turn, two times
        var a0 = ZipLower(r0.AsUInt32(), r2.AsUInt32());
        var a1 = ZipUpper(r0.AsUInt32(), r2.AsUInt32());
        var a2 = ZipLower(r1.AsUInt32(), r3.AsUInt32());
        var a3 = ZipUpper(r1.AsUInt32(), r3.AsUInt32());

        r0 = ZipLower(a0, a2).AsSingle();
        r1 = ZipUpper(a0, a2).AsSingle();
        r2 = ZipLower(a1, a3).AsSingle();
        r3 = ZipUpper(a1, a3).AsSingle();
    }

    /// <summary>Exchanges the rows and the columns of a block of 8 × 8 numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Transpose(ref Vector128<short> r0, ref Vector128<short> r1, ref Vector128<short> r2, ref Vector128<short> r3,
        ref Vector128<short> r4, ref Vector128<short> r5, ref Vector128<short> r6, ref Vector128<short> r7)
    {
        // The rows 0 and 4, 1 and 5 and so on in turn, three times.
        var a0 = ZipLower(r0.AsUInt16(), r4.AsUInt16());
        var a1 = ZipUpper(r0.AsUInt16(), r4.AsUInt16());
        var a2 = ZipLower(r1.AsUInt16(), r5.AsUInt16());
        var a3 = ZipUpper(r1.AsUInt16(), r5.AsUInt16());
        var a4 = ZipLower(r2.AsUInt16(), r6.AsUInt16());
        var a5 = ZipUpper(r2.AsUInt16(), r6.AsUInt16());
        var a6 = ZipLower(r3.AsUInt16(), r7.AsUInt16());
        var a7 = ZipUpper(r3.AsUInt16(), r7.AsUInt16());

        var b0 = ZipLower(a0, a4);
        var b1 = ZipUpper(a0, a4);
        var b2 = ZipLower(a1, a5);
        var b3 = ZipUpper(a1, a5);
        var b4 = ZipLower(a2, a6);
        var b5 = ZipUpper(a2, a6);
        var b6 = ZipLower(a3, a7);
        var b7 = ZipUpper(a3, a7);

        r0 = ZipLower(b0, b4).AsInt16();
        r1 = ZipUpper(b0, b4).AsInt16();
        r2 = ZipLower(b1, b5).AsInt16();
        r3 = ZipUpper(b1, b5).AsInt16();
        r4 = ZipLower(b2, b6).AsInt16();
        r5 = ZipUpper(b2, b6).AsInt16();
        r6 = ZipLower(b3, b7).AsInt16();
        r7 = ZipUpper(b3, b7).AsInt16();
    }
}
