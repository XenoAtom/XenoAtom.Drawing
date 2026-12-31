// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>
/// The five filters of PNG. A filter replaces each byte by its difference to what its neighbors suggest: the same byte of the pixel at the
/// left, above, or both. Reading adds it again.
/// </summary>
internal static class PngFilters
{
    public const int None = 0;
    public const int Sub = 1;
    public const int Up = 2;
    public const int Average = 3;
    public const int Paeth = 4;
    public const int Count = 5;

    /// <summary>Gets the bytes of a row back.</summary>
    /// <param name="filter">The number of the filter.</param>
    /// <param name="row">The filtered bytes, which are replaced.</param>
    /// <param name="above">The row above, already without its filter. All 0 for the first one.</param>
    /// <param name="bytesPerPixel">The distance to the byte at the left: 1, 2, 3, 4, 6 or 8.</param>
    /// <returns><c>false</c> if there is no such filter.</returns>
    public static bool TryRemove(int filter, Span<byte> row, ReadOnlySpan<byte> above, int bytesPerPixel)
    {
        // The methods below do not check it again.
        above = above[..row.Length];
        Debug.Assert(row.Length % bytesPerPixel == 0 && row.Length > 0);
        switch (filter)
        {
            case None:
                return true;
            case Sub:
                RemoveSub(row, bytesPerPixel);
                return true;
            case Up:
                RemoveUp(row, above);
                return true;
            case Average:
                RemoveAverage(row, above, bytesPerPixel);
                return true;
            case Paeth:
                RemovePaeth(row, above, bytesPerPixel);
                return true;
            default:
                return false;
        }
    }

    internal static void RemoveUp(Span<byte> row, ReadOnlySpan<byte> above)
    {
        ref var x = ref MemoryMarshal.GetReference(row);
        ref var b = ref MemoryMarshal.GetReference(above);
        nuint i = 0, length = (nuint)row.Length;
        if (Vector512.IsHardwareAccelerated)
        {
            for (; i + 64 <= length; i += 64)
            {
                (Vector512.LoadUnsafe(ref x, i) + Vector512.LoadUnsafe(ref b, i)).StoreUnsafe(ref x, i);
            }
        }
        if (Vector256.IsHardwareAccelerated)
        {
            for (; i + 32 <= length; i += 32)
            {
                (Vector256.LoadUnsafe(ref x, i) + Vector256.LoadUnsafe(ref b, i)).StoreUnsafe(ref x, i);
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i + 16 <= length; i += 16)
            {
                (Vector128.LoadUnsafe(ref x, i) + Vector128.LoadUnsafe(ref b, i)).StoreUnsafe(ref x, i);
            }
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref x, i) += Unsafe.Add(ref b, i);
        }
    }

    internal static void RemoveSub(Span<byte> row, int bytesPerPixel)
    {
        ref var x = ref MemoryMarshal.GetReference(row);
        nuint i = 0, length = (nuint)row.Length;
        if ((Sse2.IsSupported || AdvSimd.IsSupported) && bytesPerPixel is 1 or 2 or 4 or 8)
        {
            // Each byte is the sum of all before it. Within a vector, it takes one step for each doubling of the distance.
            var last = Vector128<byte>.Zero;
            var repeatLast = bytesPerPixel switch
            {
                1 => Vector128.Create((byte)15),
                2 => Vector128.Create((ushort)(BitConverter.IsLittleEndian ? 0x0F0E : 0x0E0F)).AsByte(),
                4 => Vector128.Create((byte)12, 13, 14, 15, 12, 13, 14, 15, 12, 13, 14, 15, 12, 13, 14, 15),
                _ => Vector128.Create((byte)8, 9, 10, 11, 12, 13, 14, 15, 8, 9, 10, 11, 12, 13, 14, 15),
            };
            if (Avx2.IsSupported)
            {
                for (; i + 32 <= length; i += 32)
                {
                    var value = Vector256.LoadUnsafe(ref x, i);
                    if (bytesPerPixel == 1)
                    {
                        value = Avx2.Add(value, Avx2.ShiftLeftLogical128BitLane(value, 1));
                    }
                    if (bytesPerPixel <= 2)
                    {
                        value = Avx2.Add(value, Avx2.ShiftLeftLogical128BitLane(value, 2));
                    }
                    if (bytesPerPixel <= 4)
                    {
                        value = Avx2.Add(value, Avx2.ShiftLeftLogical128BitLane(value, 4));
                    }
                    value = Avx2.Add(value, Avx2.ShiftLeftLogical128BitLane(value, 8));
                    var lower = value.GetLower() + last;
                    var carry = Vector128.Shuffle(lower, repeatLast);
                    var upper = value.GetUpper() + carry;
                    Vector256.Create(lower, upper).StoreUnsafe(ref x, i);
                    last = Vector128.Shuffle(upper, repeatLast);
                }
            }
            for (; i + 16 <= length; i += 16)
            {
                var value = Vector128.LoadUnsafe(ref x, i);
                if (bytesPerPixel == 1)
                {
                    value += ShiftLeftBytes(value, 1);
                }
                if (bytesPerPixel <= 2)
                {
                    value += ShiftLeftBytes(value, 2);
                }
                if (bytesPerPixel <= 4)
                {
                    value += ShiftLeftBytes(value, 4);
                }
                value += ShiftLeftBytes(value, 8);
                value += last;
                value.StoreUnsafe(ref x, i);
                last = Vector128.Shuffle(value, repeatLast);
            }
        }
        else if (bytesPerPixel == 3 && (Sse2.IsSupported || AdvSimd.IsSupported))
        {
            // 4 pixels (12 bytes) per step using two prefix-sum shifts of 3 and 6 bytes.
            var last = Vector128<byte>.Zero;
            var repeatLast = Vector128.Create((byte)9, 10, 11, 9, 10, 11, 9, 10, 11, 9, 10, 11, 9, 10, 11, 9);
            for (; i + 16 <= length; i += 12)
            {
                var value = Vector128.LoadUnsafe(ref x, i);
                value += ShiftLeftBytes(value, 3);
                value += ShiftLeftBytes(value, 6);
                value += last;
                Store12Bytes(value, ref Unsafe.Add(ref x, i));
                last = Vector128.Shuffle(value, repeatLast);
            }
        }
        else if (bytesPerPixel == 6 && (Sse2.IsSupported || AdvSimd.IsSupported))
        {
            // 2 pixels (12 bytes) per step using a single 6-byte shift.
            var last = Vector128<byte>.Zero;
            var repeatLast = Vector128.Create((byte)6, 7, 8, 9, 10, 11, 6, 7, 8, 9, 10, 11, 6, 7, 8, 9);
            for (; i + 16 <= length; i += 12)
            {
                var value = Vector128.LoadUnsafe(ref x, i);
                value += ShiftLeftBytes(value, 6);
                value += last;
                Store12Bytes(value, ref Unsafe.Add(ref x, i));
                last = Vector128.Shuffle(value, repeatLast);
            }
        }

        var distance = (nuint)bytesPerPixel;
        for (i = Math.Max(i, distance); i < length; i++)
        {
            Unsafe.Add(ref x, i) += Unsafe.Add(ref x, i - distance);
        }
    }

    internal static void RemoveAverage(Span<byte> row, ReadOnlySpan<byte> above, int bytesPerPixel)
    {
        switch (bytesPerPixel)
        {
            case 1:
                RemoveAverage<Bytes1>(row, above);
                break;
            case 2:
                RemoveAverage<Bytes2>(row, above);
                break;
            case 3:
                RemoveAverage3(row, above);
                break;
            case 4:
                RemoveAverage<Bytes4>(row, above);
                break;
            case 6:
                RemoveAverage<Bytes6>(row, above);
                break;
            default:
                RemoveAverage<Bytes8>(row, above);
                break;
        }
    }

    internal static void RemovePaeth(Span<byte> row, ReadOnlySpan<byte> above, int bytesPerPixel)
    {
        switch (bytesPerPixel)
        {
            case 1:
                RemovePaeth<Bytes1>(row, above);
                break;
            case 2:
                RemovePaeth<Bytes2>(row, above);
                break;
            case 3:
                RemovePaeth3(row, above);
                break;
            case 4:
                RemovePaeth<Bytes4>(row, above);
                break;
            case 6:
                RemovePaeth<Bytes6>(row, above);
                break;
            default:
                RemovePaeth<Bytes8>(row, above);
                break;
        }
    }

    // Software-pipelined 3-byte Average: preload the next pixel before overwriting byte i+3 with a single 4-byte vector store.
    private static void RemoveAverage3(Span<byte> row, ReadOnlySpan<byte> above)
    {
        ref var x = ref MemoryMarshal.GetReference(row);
        ref var b = ref MemoryMarshal.GetReference(above);
        nuint i = 0, length = (nuint)row.Length;
        if (Sse2.IsSupported && length >= 7)
        {
            var left = Vector128<byte>.AllBitsSet;
            var r = Vector128Helper.Load4Bytes(ref x);
            var end = length - 7;
            for (; i <= end; i += 3)
            {
                var nextR = Vector128Helper.Load4Bytes(ref Unsafe.Add(ref x, i + 3));
                left = Sse2.Average(left, ~Vector128Helper.Load4Bytes(ref Unsafe.Add(ref b, i))) - r;
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref x, i), (~left).AsSingle().ToScalar());
                r = nextR;
            }
            // Final pipelined pixel already loaded in r (i + 4 <= length since end = length - 7 and i stepped by 3).
            left = Sse2.Average(left, ~Vector128Helper.Load4Bytes(ref Unsafe.Add(ref b, i))) - r;
            Bytes3.Store(~left, ref Unsafe.Add(ref x, i));
            i += 3;
        }
        else if (AdvSimd.IsSupported && length >= 7)
        {
            var left = Vector128<byte>.Zero;
            var r = Vector128Helper.Load4Bytes(ref x);
            var end = length - 7;
            for (; i <= end; i += 3)
            {
                var nextR = Vector128Helper.Load4Bytes(ref Unsafe.Add(ref x, i + 3));
                left = r + AdvSimd.FusedAddHalving(left, Vector128Helper.Load4Bytes(ref Unsafe.Add(ref b, i)));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref x, i), left.AsSingle().ToScalar());
                r = nextR;
            }
            left = r + AdvSimd.FusedAddHalving(left, Vector128Helper.Load4Bytes(ref Unsafe.Add(ref b, i)));
            Bytes3.Store(left, ref Unsafe.Add(ref x, i));
            i += 3;
        }

        for (; i < 3 && i < length; i++)
        {
            Unsafe.Add(ref x, i) += (byte)(Unsafe.Add(ref b, i) >> 1);
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref x, i) += (byte)((Unsafe.Add(ref x, i - 3) + Unsafe.Add(ref b, i)) >> 1);
        }
    }

    // Software-pipelined 3-byte Paeth: preload the next pixel before overwriting byte i+3 with a single 4-byte vector store.
    private static void RemovePaeth3(Span<byte> row, ReadOnlySpan<byte> above)
    {
        ref var x = ref MemoryMarshal.GetReference(row);
        ref var b = ref MemoryMarshal.GetReference(above);
        nuint i = 0, length = (nuint)row.Length;
        if (Vector128.IsHardwareAccelerated && length >= 7)
        {
            Vector128<short> left = default, upLeft = default;
            var r = Vector128Helper.Load4Bytes(ref x);
            var end = length - 7;
            for (; i <= end; i += 3)
            {
                var nextR = Vector128Helper.Load4Bytes(ref Unsafe.Add(ref x, i + 3));
                var up = Vector128.WidenLower(Vector128Helper.Load4Bytes(ref Unsafe.Add(ref b, i))).AsInt16();
                left = (Vector128.WidenLower(r).AsByte() + GetPaeth(left, up, upLeft).AsByte()).AsInt16();
                upLeft = up;
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref x, i), Vector128Helper.NarrowFitting(left.AsUInt16(), left.AsUInt16()).AsSingle().ToScalar());
                r = nextR;
            }
            var lastUp = Vector128.WidenLower(Vector128Helper.Load4Bytes(ref Unsafe.Add(ref b, i))).AsInt16();
            left = (Vector128.WidenLower(r).AsByte() + GetPaeth(left, lastUp, upLeft).AsByte()).AsInt16();
            Bytes3.Store(Vector128Helper.NarrowFitting(left.AsUInt16(), left.AsUInt16()), ref Unsafe.Add(ref x, i));
            i += 3;
        }

        for (; i < 3 && i < length; i++)
        {
            Unsafe.Add(ref x, i) += Unsafe.Add(ref b, i);
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref x, i) += GetPaeth(Unsafe.Add(ref x, i - 3), Unsafe.Add(ref b, i), Unsafe.Add(ref b, i - 3));
        }
    }

    // Each pixel needs the one at its left, so a vector holds one pixel. The time is that of the steps from one pixel to the next.
    private static void RemoveAverage<TPixel>(Span<byte> row, ReadOnlySpan<byte> above) where TPixel : struct, IPixelBytes
    {
        ref var x = ref MemoryMarshal.GetReference(row);
        ref var b = ref MemoryMarshal.GetReference(above);
        nuint i = 0, length = (nuint)row.Length;
        var distance = (nuint)TPixel.Count;
        if (Sse2.IsSupported && TPixel.Count > 2)
        {
            // x64 only has an average that is rounded up. That of the complements is the complement of the one that is rounded down. So with
            // the complement of the left pixel, there are only two steps to the next one.
            var left = Vector128<byte>.AllBitsSet;
            for (; i + (nuint)TPixel.LoadCount <= length; i += distance)
            {
                left = Sse2.Average(left, ~TPixel.Load(ref Unsafe.Add(ref b, i))) - TPixel.Load(ref Unsafe.Add(ref x, i));
                TPixel.Store(~left, ref Unsafe.Add(ref x, i));
            }
        }
        else if (Vector128.IsHardwareAccelerated && TPixel.Count > 2)
        {
            var left = Vector128<byte>.Zero;
            for (; i + (nuint)TPixel.LoadCount <= length; i += distance)
            {
                left = TPixel.Load(ref Unsafe.Add(ref x, i)) + GetAverage(left, TPixel.Load(ref Unsafe.Add(ref b, i)));
                TPixel.Store(left, ref Unsafe.Add(ref x, i));
            }
        }

        for (; i < distance && i < length; i++)
        {
            Unsafe.Add(ref x, i) += (byte)(Unsafe.Add(ref b, i) >> 1);
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref x, i) += (byte)((Unsafe.Add(ref x, i - distance) + Unsafe.Add(ref b, i)) >> 1);
        }
    }

    private static void RemovePaeth<TPixel>(Span<byte> row, ReadOnlySpan<byte> above) where TPixel : struct, IPixelBytes
    {
        ref var x = ref MemoryMarshal.GetReference(row);
        ref var b = ref MemoryMarshal.GetReference(above);
        nuint i = 0, length = (nuint)row.Length;
        var distance = (nuint)TPixel.Count;
        if (Vector128.IsHardwareAccelerated && TPixel.Count > 2)
        {
            Vector128<short> left = default, upLeft = default;
            for (; i + (nuint)TPixel.LoadCount <= length; i += distance)
            {
                // All numbers stay wide, so that the next pixel does not wait for a change of their size. The sum is one of bytes: their upper
                // halves are 0, and stay so.
                var up = Vector128.WidenLower(TPixel.Load(ref Unsafe.Add(ref b, i))).AsInt16();
                left = (Vector128.WidenLower(TPixel.Load(ref Unsafe.Add(ref x, i))).AsByte() + GetPaeth(left, up, upLeft).AsByte()).AsInt16();
                upLeft = up;
                TPixel.Store(Vector128Helper.NarrowFitting(left.AsUInt16(), left.AsUInt16()), ref Unsafe.Add(ref x, i));
            }
        }

        for (; i < distance && i < length; i++)
        {
            Unsafe.Add(ref x, i) += Unsafe.Add(ref b, i);
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref x, i) += GetPaeth(Unsafe.Add(ref x, i - distance), Unsafe.Add(ref b, i), Unsafe.Add(ref b, i - distance));
        }
    }

    /// <summary>Gets the one of three neighbors that is the nearest to left + up - upLeft.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte GetPaeth(int left, int up, int upLeft)
    {
        var distanceLeft = Math.Abs(up - upLeft);
        var distanceUp = Math.Abs(left - upLeft);
        var distanceUpLeft = Math.Abs(left + up - 2 * upLeft);
        return (byte)(distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft ? left : distanceUp <= distanceUpLeft ? up : upLeft);
    }

    /// <summary>Filters a row, and tells how well it will compress.</summary>
    /// <param name="filter">The number of the filter.</param>
    /// <param name="row">The bytes of the row.</param>
    /// <param name="above">The bytes of the row above. All 0 for the first one.</param>
    /// <param name="bytesPerPixel">The distance to the byte at the left.</param>
    /// <param name="result">The filtered bytes, as many as the row has.</param>
    /// <returns>The sum of the distances of all results from 0. The row with the smallest one usually compresses the best.</returns>
    public static long Apply(int filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, int bytesPerPixel, Span<byte> result)
    {
        above = above[..row.Length];
        result = result[..row.Length];
        return filter switch
        {
            None => Apply<NoGuess>(row, above, bytesPerPixel, result),
            Sub => Apply<GuessLeft>(row, above, bytesPerPixel, result),
            Up => Apply<GuessUp>(row, above, bytesPerPixel, result),
            Average => Apply<GuessAverage>(row, above, bytesPerPixel, result),
            _ => Apply<GuessPaeth>(row, above, bytesPerPixel, result),
        };
    }

    private static long Apply<TGuess>(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, int bytesPerPixel, Span<byte> result) where TGuess : struct, IGuess
    {
        var sum = 0L;
        var i = 0;

        // The first pixel has only 0 at its left.
        for (; i < bytesPerPixel && i < row.Length; i++)
        {
            var value = (byte)(row[i] - TGuess.Get(0, above[i], 0));
            result[i] = value;
            sum += Math.Abs((int)(sbyte)value);
        }

        if (Vector128.IsHardwareAccelerated)
        {
            ref var x = ref MemoryMarshal.GetReference(row);
            ref var b = ref MemoryMarshal.GetReference(above);
            ref var to = ref MemoryMarshal.GetReference(result);
            var lastVectorStart = row.Length - 16;
            while (i <= lastVectorStart)
            {
                // Two bytes of up to 128 are added each time, so 16 bits are enough for 255 times.
                var sums = Vector128<ushort>.Zero;
                for (var count = 0; count < 255 && i <= lastVectorStart; count++, i += 16)
                {
                    var left = Vector128.LoadUnsafe(ref x, (nuint)(i - bytesPerPixel));
                    var up = Vector128.LoadUnsafe(ref b, (nuint)i);
                    var upLeft = Vector128.LoadUnsafe(ref b, (nuint)(i - bytesPerPixel));
                    var value = Vector128.LoadUnsafe(ref x, (nuint)i) - TGuess.Get(left, up, upLeft);
                    value.StoreUnsafe(ref to, (nuint)i);
                    var distance = Vector128.Abs(value.AsSByte()).AsByte();
                    sums += Vector128.WidenLower(distance) + Vector128.WidenUpper(distance);
                }
                sum += Vector128.Sum(Vector128.WidenLower(sums) + Vector128.WidenUpper(sums));
            }
        }

        for (; i < row.Length; i++)
        {
            var value = (byte)(row[i] - TGuess.Get(row[i - bytesPerPixel], above[i], above[i - bytesPerPixel]));
            result[i] = value;
            sum += Math.Abs((int)(sbyte)value);
        }
        return sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ShiftLeftBytes(Vector128<byte> value, [ConstantExpected(Min = 1, Max = 15)] byte count)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.ShiftLeftLogical128BitLane(value, count);
        }
        return count switch
        {
            1 => AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, 15),
            2 => AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, 14),
            3 => AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, 13),
            4 => AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, 12),
            6 => AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, 10),
            _ => AdvSimd.ExtractVector128(Vector128<byte>.Zero, value, 8),
        };
    }

    // Bytes 12 to 15 still hold filtered data for the next step.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store12Bytes(Vector128<byte> value, ref byte destination)
    {
        Vector128Helper.StoreLower(value, ref destination);
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, 8), value.AsSingle().GetElement(2));
    }

    /// <summary>What a filter subtracts.</summary>
    private interface IGuess
    {
        static abstract byte Get(int left, int up, int upLeft);

        static abstract Vector128<byte> Get(Vector128<byte> left, Vector128<byte> up, Vector128<byte> upLeft);
    }

    private readonly struct NoGuess : IGuess
    {
        public static byte Get(int left, int up, int upLeft) => 0;
        public static Vector128<byte> Get(Vector128<byte> left, Vector128<byte> up, Vector128<byte> upLeft) => Vector128<byte>.Zero;
    }

    private readonly struct GuessLeft : IGuess
    {
        public static byte Get(int left, int up, int upLeft) => (byte)left;
        public static Vector128<byte> Get(Vector128<byte> left, Vector128<byte> up, Vector128<byte> upLeft) => left;
    }

    private readonly struct GuessUp : IGuess
    {
        public static byte Get(int left, int up, int upLeft) => (byte)up;
        public static Vector128<byte> Get(Vector128<byte> left, Vector128<byte> up, Vector128<byte> upLeft) => up;
    }

    private readonly struct GuessAverage : IGuess
    {
        public static byte Get(int left, int up, int upLeft) => (byte)((left + up) >> 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Get(Vector128<byte> left, Vector128<byte> up, Vector128<byte> upLeft) => GetAverage(left, up);
    }

    private readonly struct GuessPaeth : IGuess
    {
        public static byte Get(int left, int up, int upLeft) => GetPaeth(left, up, upLeft);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Get(Vector128<byte> left, Vector128<byte> up, Vector128<byte> upLeft)
            => Vector128Helper.NarrowFitting(
                GetPaeth(Vector128.WidenLower(left).AsInt16(), Vector128.WidenLower(up).AsInt16(), Vector128.WidenLower(upLeft).AsInt16()).AsUInt16(),
                GetPaeth(Vector128.WidenUpper(left).AsInt16(), Vector128.WidenUpper(up).AsInt16(), Vector128.WidenUpper(upLeft).AsInt16()).AsUInt16());
    }

    // The half of the sum, rounded down, without a ninth bit.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> GetAverage(Vector128<byte> left, Vector128<byte> up)
        => AdvSimd.IsSupported ? AdvSimd.FusedAddHalving(left, up) : (left & up) + ((left ^ up) >>> 1);

    // The same as for single numbers, in the form of Fabian Giesen, which is in stb_image: it has the fewest steps after the left number is known.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> GetPaeth(Vector128<short> left, Vector128<short> up, Vector128<short> upLeft)
    {
        var threshold = upLeft + upLeft + upLeft - up - left;
        var smaller = Vector128.Min(left, up);
        var larger = Vector128.Max(left, up);
        var nearest = Vector128.ConditionalSelect(Vector128.GreaterThan(larger, threshold), upLeft, smaller);
        return Vector128.ConditionalSelect(Vector128.GreaterThan(threshold, smaller), nearest, larger);
    }

    /// <summary>The number of bytes of a pixel, as a constant for the JIT.</summary>
    private interface IPixelBytes
    {
        static abstract int Count { get; }

        /// <summary>Gets how many bytes <see cref="Load"/> reads. It can be more than the pixel has.</summary>
        static abstract int LoadCount { get; }

        static abstract Vector128<byte> Load(ref byte source);

        /// <summary>Writes the bytes of the pixel, and no other ones: the next pixel is already there.</summary>
        static abstract void Store(Vector128<byte> pixel, ref byte destination);
    }

    private readonly struct Bytes1 : IPixelBytes
    {
        public static int Count => 1;
        public static int LoadCount => 1;
        public static Vector128<byte> Load(ref byte source) => Vector128.CreateScalar(source);
        public static void Store(Vector128<byte> pixel, ref byte destination) => destination = pixel.ToScalar();
    }

    private readonly struct Bytes2 : IPixelBytes
    {
        public static int Count => 2;
        public static int LoadCount => 2;
        public static Vector128<byte> Load(ref byte source) => Vector128.CreateScalar(Unsafe.ReadUnaligned<ushort>(ref source)).AsByte();
        public static void Store(Vector128<byte> pixel, ref byte destination) => Unsafe.WriteUnaligned(ref destination, pixel.AsUInt16().ToScalar());
    }

    private readonly struct Bytes3 : IPixelBytes
    {
        public static int Count => 3;
        public static int LoadCount => 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Load(ref byte source) => Vector128Helper.Load4Bytes(ref source);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Store(Vector128<byte> pixel, ref byte destination)
        {
            Unsafe.WriteUnaligned(ref destination, pixel.AsUInt16().ToScalar());
            Unsafe.Add(ref destination, 2) = pixel.GetElement(2);
        }
    }

    private readonly struct Bytes4 : IPixelBytes
    {
        public static int Count => 4;
        public static int LoadCount => 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Load(ref byte source) => Vector128Helper.Load4Bytes(ref source);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Store(Vector128<byte> pixel, ref byte destination) => Unsafe.WriteUnaligned(ref destination, pixel.AsSingle().ToScalar());
    }

    private readonly struct Bytes6 : IPixelBytes
    {
        public static int Count => 6;
        public static int LoadCount => 8;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Load(ref byte source) => Vector128Helper.Load8Bytes(ref source);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Store(Vector128<byte> pixel, ref byte destination)
        {
            Unsafe.WriteUnaligned(ref destination, pixel.AsSingle().ToScalar());
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, 4), pixel.AsUInt16().GetElement(2));
        }
    }

    private readonly struct Bytes8 : IPixelBytes
    {
        public static int Count => 8;
        public static int LoadCount => 8;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<byte> Load(ref byte source) => Vector128Helper.Load8Bytes(ref source);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Store(Vector128<byte> pixel, ref byte destination) => Vector128Helper.StoreLower(pixel, ref destination);
    }
}
