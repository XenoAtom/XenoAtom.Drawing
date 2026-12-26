// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Adds what is predicted from the pixels before to the differences that a lossless image has.</summary>
internal static class Vp8LPredictor
{
    /// <summary>The number of ways to predict a pixel. The last two do not exist, and count as the first one.</summary>
    public const int ModeCount = 16;

    private const uint OpaqueBlack = 0xFF000000;

    /// <summary>Goes over a part of a row.</summary>
    /// <param name="mode">Which of the pixels before are used.</param>
    /// <param name="row">The first pixel of the part. The one before it has its color.</param>
    /// <param name="above">The pixel above it. There is one before it, and one more after the last pixel.</param>
    /// <param name="count">The number of pixels.</param>
    public static void Add(int mode, ref uint row, ref uint above, int count)
    {
        switch (mode)
        {
            case 1:
                AddLeft(ref row, count);
                break;
            case 2:
                AddAbove(ref row, ref above, count);
                break;
            case 3:
                AddAbove(ref row, ref Unsafe.Add(ref above, 1), count);
                break;
            case 4:
                AddAbove(ref row, ref Unsafe.Subtract(ref above, 1), count);
                break;
            case 5:
                AddAverageWithLeft<Next>(ref row, ref above, count);
                break;
            case 6:
                AddAverageWithLeft<Previous>(ref row, ref above, count);
                break;
            case 7:
                AddAverageWithLeft<Same>(ref row, ref above, count);
                break;
            case 8:
                AddAverageAbove(ref row, ref Unsafe.Subtract(ref above, 1), ref above, count);
                break;
            case 9:
                AddAverageAbove(ref row, ref above, ref Unsafe.Add(ref above, 1), count);
                break;
            case 10:
                AddAverageWithLeft<All>(ref row, ref above, count);
                break;
            case 11:
                AddSelected(ref row, ref above, count);
                break;
            case 12:
                AddGradient(ref row, ref above, count);
                break;
            case 13:
                AddHalfGradient(ref row, ref above, count);
                break;
            default:
                AddConstant(ref row, count);
                break;
        }
    }

    // How a mode uses the pixels above when it averages them with the one to the left
    private interface IAverage
    {
        static abstract uint Get(uint left, ref uint above);
    }

    private readonly struct Next : IAverage
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Get(uint left, ref uint above) => Average(Average(left, Unsafe.Add(ref above, 1)), above);
    }

    private readonly struct Previous : IAverage
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Get(uint left, ref uint above) => Average(left, Unsafe.Subtract(ref above, 1));
    }

    private readonly struct Same : IAverage
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Get(uint left, ref uint above) => Average(left, above);
    }

    private readonly struct All : IAverage
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Get(uint left, ref uint above) => Average(Average(left, Unsafe.Subtract(ref above, 1)), Average(above, Unsafe.Add(ref above, 1)));
    }

    // The average of each component, rounded down
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Average(uint a, uint b) => (a & b) + (((a ^ b) & 0xFEFEFEFE) >> 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Average(Vector128<byte> a, Vector128<byte> b) => (a & b) + (((a ^ b) & Vector128.Create((byte)0xFE)).AsUInt16() >>> 1).AsByte();

    // The sum of each component, without the bits that do not fit
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Add(uint a, uint b) => ((a & 0x00FF00FF) + (b & 0x00FF00FF) & 0x00FF00FF) | ((a & 0xFF00FF00) + (b & 0xFF00FF00) & 0xFF00FF00);

    private static void AddConstant(ref uint row, int count)
    {
        var i = 0;
        for (; i <= count - 4; i += 4)
        {
            ref var pixels = ref Unsafe.Add(ref row, i);
            (Vector128.LoadUnsafe(ref pixels).AsByte() + Vector128.Create(OpaqueBlack).AsByte()).AsUInt32().StoreUnsafe(ref pixels);
        }
        for (; i < count; i++)
        {
            ref var pixel = ref Unsafe.Add(ref row, i);
            pixel = Add(pixel, OpaqueBlack);
        }
    }

    // Each pixel is the sum of all before it.
    private static void AddLeft(ref uint row, int count)
    {
        var left = Unsafe.Subtract(ref row, 1);
        var i = 0;
        if (count >= 4)
        {
            var sum = Vector128.Create(left).AsByte();
            for (; i <= count - 4; i += 4)
            {
                ref var pixels = ref Unsafe.Add(ref row, i);
                var values = Vector128.LoadUnsafe(ref pixels);
                values = (values.AsByte() + Vector128.Shuffle(values, Vector128.Create(4u, 0, 1, 2)).AsByte()).AsUInt32();
                values = (values.AsByte() + Vector128.Shuffle(values, Vector128.Create(4u, 4, 0, 1)).AsByte()).AsUInt32();
                var result = (values.AsByte() + sum).AsUInt32();
                result.StoreUnsafe(ref pixels);
                sum = Vector128.Shuffle(result, Vector128.Create(3u, 3, 3, 3)).AsByte();
            }
            left = sum.AsUInt32().ToScalar();
        }
        for (; i < count; i++)
        {
            left = Unsafe.Add(ref row, i) = Add(Unsafe.Add(ref row, i), left);
        }
    }

    private static void AddAbove(ref uint row, ref uint above, int count)
    {
        var i = 0;
        for (; i <= count - 4; i += 4)
        {
            ref var pixels = ref Unsafe.Add(ref row, i);
            (Vector128.LoadUnsafe(ref pixels).AsByte() + Vector128.LoadUnsafe(ref Unsafe.Add(ref above, i)).AsByte()).AsUInt32().StoreUnsafe(ref pixels);
        }
        for (; i < count; i++)
        {
            Unsafe.Add(ref row, i) = Add(Unsafe.Add(ref row, i), Unsafe.Add(ref above, i));
        }
    }

    private static void AddAverageAbove(ref uint row, ref uint first, ref uint second, int count)
    {
        var i = 0;
        for (; i <= count - 4; i += 4)
        {
            ref var pixels = ref Unsafe.Add(ref row, i);
            var average = Average(Vector128.LoadUnsafe(ref Unsafe.Add(ref first, i)).AsByte(), Vector128.LoadUnsafe(ref Unsafe.Add(ref second, i)).AsByte());
            (Vector128.LoadUnsafe(ref pixels).AsByte() + average).AsUInt32().StoreUnsafe(ref pixels);
        }
        for (; i < count; i++)
        {
            Unsafe.Add(ref row, i) = Add(Unsafe.Add(ref row, i), Average(Unsafe.Add(ref first, i), Unsafe.Add(ref second, i)));
        }
    }

    private static void AddAverageWithLeft<TAverage>(ref uint row, ref uint above, int count) where TAverage : IAverage
    {
        var left = Unsafe.Subtract(ref row, 1);
        for (var i = 0; i < count; i++)
        {
            left = Unsafe.Add(ref row, i) = Add(Unsafe.Add(ref row, i), TAverage.Get(left, ref Unsafe.Add(ref above, i)));
        }
    }

    // The pixel to the left or the one above: the one that is farther from the pixel between them.
    private static void AddSelected(ref uint row, ref uint above, int count)
    {
        var left = Unsafe.Subtract(ref row, 1);
        var corner = Unsafe.Subtract(ref above, 1);
        for (var i = 0; i < count; i++)
        {
            var top = Unsafe.Add(ref above, i);
            var both = Vector128.CreateScalarUnsafe((ulong)left << 32 | top).AsByte();
            var corners = Vector128.CreateScalarUnsafe((ulong)corner << 32 | corner).AsByte();
            var distances = (Vector128.Max(both, corners) - Vector128.Min(both, corners)).AsUInt64().ToScalar();
            distances = (distances & 0x00FF00FF_00FF00FF) + (distances >> 8 & 0x00FF00FF_00FF00FF);
            distances = (distances & 0x0000FFFF_0000FFFF) + (distances >> 16 & 0x0000FFFF_0000FFFF);
            var prediction = (uint)distances < (uint)(distances >> 32) ? left : top;
            left = Unsafe.Add(ref row, i) = Add(Unsafe.Add(ref row, i), prediction);
            corner = top;
        }
    }

    // Left + above - corner
    private static void AddGradient(ref uint row, ref uint above, int count)
    {
        var left = Widen(ref Unsafe.Subtract(ref row, 1));
        var corner = Widen(ref Unsafe.Subtract(ref above, 1));
        for (var i = 0; i < count; i++)
        {
            var top = Widen(ref Unsafe.Add(ref above, i));
            left = Finish(ref Unsafe.Add(ref row, i), left + top - corner);
            corner = top;
        }
    }

    // The average of left and above, and half of how much it differs from the corner
    private static void AddHalfGradient(ref uint row, ref uint above, int count)
    {
        var left = Widen(ref Unsafe.Subtract(ref row, 1));
        var corner = Widen(ref Unsafe.Subtract(ref above, 1));
        for (var i = 0; i < count; i++)
        {
            var top = Widen(ref Unsafe.Add(ref above, i));
            var average = (left + top) >>> 1;
            var difference = average - corner;

            // Half, rounded towards 0
            left = Finish(ref Unsafe.Add(ref row, i), average + ((difference - (difference >> 15)) >> 1));
            corner = top;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Widen(ref uint pixel) => Vector128.WidenLower(Load(ref pixel)).AsInt16();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Load(ref uint pixel) => Vector128Helper.Load4Bytes(ref Unsafe.As<uint, byte>(ref pixel));

    // Limits a prediction, adds it to a pixel, and gives the result with 16 bits for each component.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Finish(ref uint pixel, Vector128<short> prediction)
    {
        var limited = Vector128Helper.NarrowToBytes(prediction, prediction);
        var result = limited + Load(ref pixel);
        pixel = result.AsUInt32().ToScalar();
        return Vector128.WidenLower(result).AsInt16();
    }
}
