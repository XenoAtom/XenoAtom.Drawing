// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Makes the edges between the blocks of VP8 smooth, where the difference is so small that it comes from the compression.</summary>
/// <remarks>
/// The results are those of RFC 6386, bit by bit. An edge is between the pixels p3, p2, p1, p0 and q0, q1, q2, q3, and 16 of these rows are done at
/// once. References point to q0 of the first row.
/// </remarks>
internal static class Vp8LoopFilter
{
    /// <summary>How strong an edge is filtered.</summary>
    /// <param name="Limit">The largest difference over the edges inside of a macroblock.</param>
    /// <param name="InnerLimit">The largest difference between two pixels beside the edge.</param>
    /// <param name="Threshold">The difference beside the edge from which only the two pixels at the edge change.</param>
    public readonly record struct Strength(byte Limit, byte InnerLimit, byte Threshold)
    {
        /// <summary>Gets the strength for the edges between macroblocks.</summary>
        public Strength ForOuterEdge => this with { Limit = (byte)(Limit + 4) };

        /// <summary>Gets the strength of a level.</summary>
        /// <param name="level">The level, from 1 to 63.</param>
        /// <param name="sharpness">How much the filter keeps of small details, from 0 to 7.</param>
        public static Strength Create(int level, int sharpness)
        {
            var inner = level;
            if (sharpness > 0)
            {
                inner = Math.Min(level >> (sharpness > 4 ? 2 : 1), 9 - sharpness);
            }
            inner = Math.Max(inner, 1);
            return new((byte)(level * 2 + inner), (byte)inner, (byte)(level >= 40 ? 2 : level >= 15 ? 1 : 0));
        }
    }

    /// <summary>Filters an edge between two rows with the simple filter, 16 pixels long.</summary>
    public static void FilterRowsSimple(ref byte pixels, int stride, int limit)
    {
        ref var above = ref Unsafe.Subtract(ref pixels, 2 * stride);
        var p1 = Vector128.LoadUnsafe(ref above);
        var p0 = Vector128.LoadUnsafe(ref above, (nuint)stride);
        var q0 = Vector128.LoadUnsafe(ref pixels);
        var q1 = Vector128.LoadUnsafe(ref pixels, (nuint)stride);
        FilterSimple(p1, ref p0, ref q0, q1, limit);
        p0.StoreUnsafe(ref above, (nuint)stride);
        q0.StoreUnsafe(ref pixels);
    }

    /// <summary>Filters an edge between two columns with the simple filter, 16 pixels long.</summary>
    public static void FilterColumnsSimple(ref byte pixels, int stride, int limit)
    {
        var block = new Columns(ref pixels, ref Unsafe.Add(ref pixels, 8 * stride), stride);
        FilterSimple(block.P1, ref block.P0, ref block.Q0, block.Q1, limit);
        block.StoreInner(ref pixels, ref Unsafe.Add(ref pixels, 8 * stride), stride);
    }

    /// <summary>Filters an edge between two rows.</summary>
    /// <param name="first">The first 8 pixels below the edge.</param>
    /// <param name="second">The other 8, which can be somewhere else.</param>
    /// <param name="stride">The number of bytes from one row to the next.</param>
    /// <param name="strength">How strong the filter is.</param>
    /// <param name="isOuter">Whether the edge is between macroblocks.</param>
    public static void FilterRows(ref byte first, ref byte second, int stride, Strength strength, bool isOuter)
    {
        var p3 = Load(ref first, ref second, -4 * stride);
        var p2 = Load(ref first, ref second, -3 * stride);
        var p1 = Load(ref first, ref second, -2 * stride);
        var p0 = Load(ref first, ref second, -stride);
        var q0 = Load(ref first, ref second, 0);
        var q1 = Load(ref first, ref second, stride);
        var q2 = Load(ref first, ref second, 2 * stride);
        var q3 = Load(ref first, ref second, 3 * stride);
        if (isOuter)
        {
            FilterOuter(p3, ref p2, ref p1, ref p0, ref q0, ref q1, ref q2, q3, strength);
            Store(p2, ref first, ref second, -3 * stride);
            Store(q2, ref first, ref second, 2 * stride);
        }
        else
        {
            FilterInner(p3, p2, ref p1, ref p0, ref q0, ref q1, q2, q3, strength);
        }
        Store(p1, ref first, ref second, -2 * stride);
        Store(p0, ref first, ref second, -stride);
        Store(q0, ref first, ref second, 0);
        Store(q1, ref first, ref second, stride);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> Load(ref byte first, ref byte second, int offset)
            => Vector128.Create(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref first, offset)), Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref second, offset))).AsByte();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Store(Vector128<byte> value, ref byte first, ref byte second, int offset)
        {
            Vector128Helper.StoreLower(value, ref Unsafe.Add(ref first, offset));
            Vector128Helper.StoreUpper(value, ref Unsafe.Add(ref second, offset));
        }
    }

    /// <summary>Filters an edge between two columns.</summary>
    /// <param name="first">The first of 8 rows, to the right of the edge.</param>
    /// <param name="second">The first of 8 other rows.</param>
    /// <inheritdoc cref="FilterRows"/>
    /// <param name="stride"/>
    /// <param name="strength"/>
    /// <param name="isOuter"/>
    public static void FilterColumns(ref byte first, ref byte second, int stride, Strength strength, bool isOuter)
    {
        var block = new Columns(ref first, ref second, stride);
        if (isOuter)
        {
            FilterOuter(block.P3, ref block.P2, ref block.P1, ref block.P0, ref block.Q0, ref block.Q1, ref block.Q2, block.Q3, strength);
            block.Store(ref first, ref second, stride);
        }
        else
        {
            FilterInner(block.P3, block.P2, ref block.P1, ref block.P0, ref block.Q0, ref block.Q1, block.Q2, block.Q3, strength);
            block.StoreInner(ref first, ref second, stride);
        }
    }

    // The 8 columns around an edge, each as a vector
    private ref struct Columns
    {
        public Vector128<byte> P3, P2, P1, P0, Q0, Q1, Q2, Q3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Columns(ref byte first, ref byte second, int stride)
        {
            var (a0, a1, a2, a3) = Load(ref Unsafe.Subtract(ref first, 4), stride);
            var (b0, b1, b2, b3) = Load(ref Unsafe.Subtract(ref second, 4), stride);
            P3 = Vector128Helper.ZipLower(a0, b0).AsByte();
            P2 = Vector128Helper.ZipUpper(a0, b0).AsByte();
            P1 = Vector128Helper.ZipLower(a1, b1).AsByte();
            P0 = Vector128Helper.ZipUpper(a1, b1).AsByte();
            Q0 = Vector128Helper.ZipLower(a2, b2).AsByte();
            Q1 = Vector128Helper.ZipUpper(a2, b2).AsByte();
            Q2 = Vector128Helper.ZipLower(a3, b3).AsByte();
            Q3 = Vector128Helper.ZipUpper(a3, b3).AsByte();
        }

        // Reads 8 rows of 8 pixels, and gives two columns in each vector.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static (Vector128<ulong>, Vector128<ulong>, Vector128<ulong>, Vector128<ulong>) Load(ref byte pixels, int stride)
        {
            var a0 = Vector128Helper.ZipLower(LoadRow(ref pixels, 0), LoadRow(ref pixels, 4 * stride));
            var a1 = Vector128Helper.ZipLower(LoadRow(ref pixels, stride), LoadRow(ref pixels, 5 * stride));
            var a2 = Vector128Helper.ZipLower(LoadRow(ref pixels, 2 * stride), LoadRow(ref pixels, 6 * stride));
            var a3 = Vector128Helper.ZipLower(LoadRow(ref pixels, 3 * stride), LoadRow(ref pixels, 7 * stride));
            var (b0, b1) = (Vector128Helper.ZipLower(a0, a2), Vector128Helper.ZipUpper(a0, a2));
            var (b2, b3) = (Vector128Helper.ZipLower(a1, a3), Vector128Helper.ZipUpper(a1, a3));
            return (Vector128Helper.ZipLower(b0, b2).AsUInt64(), Vector128Helper.ZipUpper(b0, b2).AsUInt64(), Vector128Helper.ZipLower(b1, b3).AsUInt64(), Vector128Helper.ZipUpper(b1, b3).AsUInt64());

            static Vector128<byte> LoadRow(ref byte pixels, int offset) => Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref pixels, offset))).AsByte();
        }

        /// <summary>Writes all columns.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void Store(ref byte first, ref byte second, int stride)
        {
            var (a0, a1) = (Vector128Helper.ZipLower(P3, P2).AsUInt16(), Vector128Helper.ZipUpper(P3, P2).AsUInt16());
            var (b0, b1) = (Vector128Helper.ZipLower(P1, P0).AsUInt16(), Vector128Helper.ZipUpper(P1, P0).AsUInt16());
            var (c0, c1) = (Vector128Helper.ZipLower(Q0, Q1).AsUInt16(), Vector128Helper.ZipUpper(Q0, Q1).AsUInt16());
            var (d0, d1) = (Vector128Helper.ZipLower(Q2, Q3).AsUInt16(), Vector128Helper.ZipUpper(Q2, Q3).AsUInt16());
            Store8(a0, b0, c0, d0, ref Unsafe.Subtract(ref first, 4), stride);
            Store8(a1, b1, c1, d1, ref Unsafe.Subtract(ref second, 4), stride);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static void Store8(Vector128<ushort> a, Vector128<ushort> b, Vector128<ushort> c, Vector128<ushort> d, ref byte pixels, int stride)
            {
                var (left0, left1) = (Vector128Helper.ZipLower(a, b).AsUInt32(), Vector128Helper.ZipUpper(a, b).AsUInt32());
                var (right0, right1) = (Vector128Helper.ZipLower(c, d).AsUInt32(), Vector128Helper.ZipUpper(c, d).AsUInt32());
                Store2(Vector128Helper.ZipLower(left0, right0).AsByte(), ref pixels, stride);
                Store2(Vector128Helper.ZipUpper(left0, right0).AsByte(), ref Unsafe.Add(ref pixels, 2 * stride), stride);
                Store2(Vector128Helper.ZipLower(left1, right1).AsByte(), ref Unsafe.Add(ref pixels, 4 * stride), stride);
                Store2(Vector128Helper.ZipUpper(left1, right1).AsByte(), ref Unsafe.Add(ref pixels, 6 * stride), stride);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static void Store2(Vector128<byte> rows, ref byte pixels, int stride)
            {
                Vector128Helper.StoreLower(rows, ref pixels);
                Vector128Helper.StoreUpper(rows, ref Unsafe.Add(ref pixels, stride));
            }
        }

        /// <summary>Writes the four columns next to the edge.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void StoreInner(ref byte first, ref byte second, int stride)
        {
            var (a0, a1) = (Vector128Helper.ZipLower(P1, P0).AsUInt16(), Vector128Helper.ZipUpper(P1, P0).AsUInt16());
            var (b0, b1) = (Vector128Helper.ZipLower(Q0, Q1).AsUInt16(), Vector128Helper.ZipUpper(Q0, Q1).AsUInt16());
            Store4(Vector128Helper.ZipLower(a0, b0).AsUInt32(), ref Unsafe.Subtract(ref first, 2), stride);
            Store4(Vector128Helper.ZipUpper(a0, b0).AsUInt32(), ref Unsafe.Add(ref first, 4 * stride - 2), stride);
            Store4(Vector128Helper.ZipLower(a1, b1).AsUInt32(), ref Unsafe.Subtract(ref second, 2), stride);
            Store4(Vector128Helper.ZipUpper(a1, b1).AsUInt32(), ref Unsafe.Add(ref second, 4 * stride - 2), stride);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static void Store4(Vector128<uint> rows, ref byte pixels, int stride)
            {
                Unsafe.WriteUnaligned(ref pixels, rows.ToScalar());
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref pixels, stride), rows.GetElement(1));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref pixels, 2 * stride), rows.GetElement(2));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref pixels, 3 * stride), rows.GetElement(3));
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FilterSimple(Vector128<byte> p1, ref Vector128<byte> p0, ref Vector128<byte> q0, Vector128<byte> q1, int limit)
    {
        var mask = IsWithin(p1, p0, q0, q1, limit);
        var (sp0, sq0) = (ToSigned(p0), ToSigned(q0));
        var difference = GetDifference(Vector128.SubtractSaturate(ToSigned(p1), ToSigned(q1)), sp0, sq0) & mask.AsSByte();
        MoveEdge(difference, ref sp0, ref sq0);
        (p0, q0) = (ToUnsigned(sp0), ToUnsigned(sq0));
    }

    // An edge between macroblocks changes three pixels on both sides.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FilterOuter(Vector128<byte> p3, ref Vector128<byte> p2, ref Vector128<byte> p1, ref Vector128<byte> p0,
        ref Vector128<byte> q0, ref Vector128<byte> q1, ref Vector128<byte> q2, Vector128<byte> q3, Strength strength)
    {
        var (mask, isSteep) = GetMasks(p3, p2, p1, p0, q0, q1, q2, q3, strength);
        if (mask == Vector128<sbyte>.Zero)
        {
            return;
        }
        var (sp2, sp1, sp0) = (ToSigned(p2), ToSigned(p1), ToSigned(p0));
        var (sq0, sq1, sq2) = (ToSigned(q0), ToSigned(q1), ToSigned(q2));
        var difference = GetDifference(Vector128.SubtractSaturate(sp1, sq1), sp0, sq0) & mask;
        MoveEdge(difference & isSteep, ref sp0, ref sq0);

        // 27, 18 and 9 of 128 parts of the difference
        difference = Vector128.AndNot(difference, isSteep);
        var (lower, upper) = (Vector128.WidenLower(difference), Vector128.WidenUpper(difference));
        (lower, upper) = (lower * 9, upper * 9);
        var (lowerSum, upperSum) = (lower + Vector128.Create((short)63), upper + Vector128.Create((short)63));
        Move(lowerSum, upperSum, ref sp2, ref sq2);
        (lowerSum, upperSum) = (lowerSum + lower, upperSum + upper);
        Move(lowerSum, upperSum, ref sp1, ref sq1);
        (lowerSum, upperSum) = (lowerSum + lower, upperSum + upper);
        Move(lowerSum, upperSum, ref sp0, ref sq0);

        (p2, p1, p0) = (ToUnsigned(sp2), ToUnsigned(sp1), ToUnsigned(sp0));
        (q0, q1, q2) = (ToUnsigned(sq0), ToUnsigned(sq1), ToUnsigned(sq2));

        static void Move(Vector128<short> lower, Vector128<short> upper, ref Vector128<sbyte> p, ref Vector128<sbyte> q)
        {
            var change = Vector128.Narrow(lower >> 7, upper >> 7);
            p = Vector128.AddSaturate(p, change);
            q = Vector128.SubtractSaturate(q, change);
        }
    }

    // An edge inside of a macroblock changes two pixels on both sides.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FilterInner(Vector128<byte> p3, Vector128<byte> p2, ref Vector128<byte> p1, ref Vector128<byte> p0,
        ref Vector128<byte> q0, ref Vector128<byte> q1, Vector128<byte> q2, Vector128<byte> q3, Strength strength)
    {
        var (mask, isSteep) = GetMasks(p3, p2, p1, p0, q0, q1, q2, q3, strength);
        if (mask == Vector128<sbyte>.Zero)
        {
            return;
        }
        var (sp1, sp0, sq0, sq1) = (ToSigned(p1), ToSigned(p0), ToSigned(q0), ToSigned(q1));
        var difference = GetDifference(Vector128.SubtractSaturate(sp1, sq1) & isSteep, sp0, sq0) & mask;
        var change = MoveEdge(difference, ref sp0, ref sq0);

        // Half of it, rounded
        change = Vector128.AndNot(ShiftRight(change + Vector128<sbyte>.One, 1), isSteep);
        sp1 = Vector128.AddSaturate(sp1, change);
        sq1 = Vector128.SubtractSaturate(sq1, change);
        (p1, p0, q0, q1) = (ToUnsigned(sp1), ToUnsigned(sp0), ToUnsigned(sq0), ToUnsigned(sq1));
    }

    // Which rows are filtered, and in which of them the pixels beside the edge differ much.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<sbyte> Mask, Vector128<sbyte> IsSteep) GetMasks(Vector128<byte> p3, Vector128<byte> p2, Vector128<byte> p1, Vector128<byte> p0,
        Vector128<byte> q0, Vector128<byte> q1, Vector128<byte> q2, Vector128<byte> q3, Strength strength)
    {
        var beside = Vector128.Max(GetDistance(p1, p0), GetDistance(q1, q0));
        var isSteep = Vector128.GreaterThan(beside, Vector128.Create(strength.Threshold));
        var largest = Vector128.Max(beside, Vector128.Max(Vector128.Max(GetDistance(p3, p2), GetDistance(p2, p1)), Vector128.Max(GetDistance(q3, q2), GetDistance(q2, q1))));
        var mask = Vector128.LessThanOrEqual(largest, Vector128.Create(strength.InnerLimit)) & IsWithin(p1, p0, q0, q1, strength.Limit);
        return (mask.AsSByte(), isSteep.AsSByte());
    }

    // 2 · |p0 − q0| + |p1 − q1| / 2 is not larger than the limit, which is below 255.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> IsWithin(Vector128<byte> p1, Vector128<byte> p0, Vector128<byte> q0, Vector128<byte> q1, int limit)
    {
        var edge = GetDistance(p0, q0);
        var sum = Vector128.AddSaturate(Vector128.AddSaturate(edge, edge), GetDistance(p1, q1) >>> 1);
        return Vector128.LessThanOrEqual(sum, Vector128.Create((byte)limit));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> GetDistance(Vector128<byte> a, Vector128<byte> b) => Vector128.Max(a, b) - Vector128.Min(a, b);

    // outer + 3 · (q0 − p0). Each step stays from −128 to 127, which gives the same as only the last one doing so.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<sbyte> GetDifference(Vector128<sbyte> outer, Vector128<sbyte> p0, Vector128<sbyte> q0)
    {
        var step = Vector128.SubtractSaturate(q0, p0);
        return Vector128.AddSaturate(Vector128.AddSaturate(Vector128.AddSaturate(outer, step), step), step);
    }

    // Moves the two pixels at the edge by an eighth of the difference, and gives what was subtracted from the right one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<sbyte> MoveEdge(Vector128<sbyte> difference, ref Vector128<sbyte> p0, ref Vector128<sbyte> q0)
    {
        var change = ShiftRight(Vector128.AddSaturate(difference, Vector128.Create((sbyte)4)), 3);
        p0 = Vector128.AddSaturate(p0, ShiftRight(Vector128.AddSaturate(difference, Vector128.Create((sbyte)3)), 3));
        q0 = Vector128.SubtractSaturate(q0, change);
        return change;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<sbyte> ShiftRight(Vector128<sbyte> value, int count) => Vector128.ShiftRightArithmetic(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<sbyte> ToSigned(Vector128<byte> value) => (value ^ Vector128.Create((byte)128)).AsSByte();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ToUnsigned(Vector128<sbyte> value) => value.AsByte() ^ Vector128.Create((byte)128);
}
