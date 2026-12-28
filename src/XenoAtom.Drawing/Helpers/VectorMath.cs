// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Functions for four numbers at once that give the same bits on every CPU.</summary>
/// <remarks>
/// The ones of .NET multiply and add in one step where a CPU can, which rounds once and not twice. So their last bit depends on the CPU. The
/// results here are wrong by some millionths at most, which no pixel shows.
/// </remarks>
internal static class VectorMath
{
    /// <summary>Raises numbers to a power.</summary>
    /// <param name="value">The numbers, larger than 0 and not denormal.</param>
    /// <param name="power">The power. A result is never larger than 2^127 or smaller than 2^-126.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Pow(Vector128<float> value, float power) => Pow(value, Vector128.Create(power));

    /// <summary>Raises numbers to per-lane powers.</summary>
    /// <param name="value">The numbers, larger than 0 and not denormal.</param>
    /// <param name="power">The powers. A result is never larger than 2^127 or smaller than 2^-126.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Pow(Vector128<float> value, Vector128<float> power)
    {
        // value = 2^exponent * mantissa, with a mantissa from sqrt(1/2) to sqrt(2). Its logarithm is a series of (mantissa - 1) / (mantissa + 1).
        var first = Vector128.Create(0x3F3504F3);
        var bits = value.AsInt32() - first;
        var exponent = Vector128.ConvertToSingle(bits >> 23);
        var mantissa = ((bits & Vector128.Create(0x007FFFFF)) + first).AsSingle();
        var part = (mantissa - Vector128<float>.One) / (mantissa + Vector128<float>.One);
        var square = part * part;
        var series = square * 0.41219858f + Vector128.Create(0.57707802f);
        series = series * square + Vector128.Create(0.96179669f);
        series = series * square + Vector128.Create(2.8853901f);
        return Exp2((exponent + series * part) * power);
    }

    /// <summary>Raises e to a power.</summary>
    /// <param name="power">The powers. A result is never larger than 2^127 or smaller than 2^-126.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Exp(Vector128<float> power) => Exp2(power * 1.44269504f);

    /// <summary>Raises 2 to a power.</summary>
    /// <param name="power">The powers. A result is never larger than 2^127 or smaller than 2^-126.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Exp2(Vector128<float> power)
    {
        // 2^whole goes into the exponent, and 2^rest is a series, with a rest from -1/2 to 1/2.
        power = Vector128.MinNative(Vector128.MaxNative(power, Vector128.Create(-126f)), Vector128.Create(127f));
        var whole = Vector128.Round(power);
        var rest = power - whole;
        var series = rest * 0.00015403530f + Vector128.Create(0.0013333558f);
        series = series * rest + Vector128.Create(0.0096181291f);
        series = series * rest + Vector128.Create(0.055504109f);
        series = series * rest + Vector128.Create(0.24022651f);
        series = series * rest + Vector128.Create(0.69314718f);
        series = series * rest + Vector128<float>.One;
        return (series.AsInt32() + (Vector128.ConvertToInt32Native(whole) << 23)).AsSingle();
    }

    /// <summary>Gets the sine of angles.</summary>
    /// <param name="angle">The angles, from -pi/2 to pi/2.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Sin(Vector128<float> angle)
    {
        var square = angle * angle;
        var series = square * -2.3889859e-8f + Vector128.Create(2.7525562e-6f);
        series = series * square - Vector128.Create(0.00019840874f);
        series = series * square + Vector128.Create(0.0083333310f);
        series = series * square - Vector128.Create(0.16666667f);
        return series * square * angle + angle;
    }

    /// <summary>Gets the angles that have a sine.</summary>
    /// <param name="sine">The sines, from 0 to 1.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Asin(Vector128<float> sine)
    {
        // Abramowitz and Stegun, 4.4.46
        var series = sine * -0.0012624911f + Vector128.Create(0.0066700901f);
        series = series * sine - Vector128.Create(0.0170881256f);
        series = series * sine + Vector128.Create(0.0308918810f);
        series = series * sine - Vector128.Create(0.0501743046f);
        series = series * sine + Vector128.Create(0.0889789874f);
        series = series * sine - Vector128.Create(0.2145988016f);
        series = series * sine + Vector128.Create(1.5707963050f);
        return Vector128.Create(MathF.PI / 2) - Vector128.Sqrt(Vector128<float>.One - sine) * series;
    }

    /// <summary>Gets the numbers of sRGB for linear light, as <c>Encode</c> in <c>Srgb.glsl</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> EncodeSrgb(Vector128<float> light)
    {
        var sign = light & Vector128.Create(-0f);
        var value = light ^ sign;
        var isLine = Vector128.LessThanOrEqual(value, Vector128.Create(0.0031308f));
        var curve = Pow(Vector128.ConditionalSelect(isLine, Vector128<float>.One, value), 1 / 2.4f) * 1.055f - Vector128.Create(0.055f);
        return Vector128.ConditionalSelect(isLine, value * 12.92f, curve) | sign;
    }

    /// <summary>Gets linear light for the numbers of sRGB, as <c>Decode</c> in <c>Srgb.glsl</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> DecodeSrgb(Vector128<float> number)
    {
        var sign = number & Vector128.Create(-0f);
        var value = number ^ sign;
        var isLine = Vector128.LessThanOrEqual(value, Vector128.Create(0.04045f));
        var curve = Pow((value + Vector128.Create(0.055f)) * (1 / 1.055f), 2.4f);
        return Vector128.ConditionalSelect(isLine, value * (1 / 12.92f), curve) | sign;
    }

    /// <summary>Gets the angles of points around (0, 0), clockwise from the axis of x if y goes down.</summary>
    /// <returns>The angles in turns, from 0 to 1. For (0, 0) it is 0.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> GetTurns(Vector128<float> x, Vector128<float> y)
    {
        // First the angle to the nearest axis, up to 45 degrees, where one above 22.5 degrees is counted from the 45.
        Vector128<float> sizeX = Vector128.Abs(x), sizeY = Vector128.Abs(y);
        Vector128<float> large = VectorHelper.Max(sizeX, sizeY), ratio = VectorHelper.Min(sizeX, sizeY) / large;
        var isFar = Vector128.GreaterThan(ratio, Vector128.Create(0.41421356f));
        var part = Vector128.ConditionalSelect(isFar, (ratio - Vector128<float>.One) / (ratio + Vector128<float>.One), ratio);
        var square = part * part;
        var series = square * 0.0805374449538f - Vector128.Create(0.138776856032f);
        series = series * square + Vector128.Create(0.199777106478f);
        series = series * square - Vector128.Create(0.333329491539f);
        var turns = (series * square * part + part) * 0.15915494f + (Vector128.Create(0.125f) & isFar);

        turns = Vector128.ConditionalSelect(Vector128.GreaterThan(sizeY, sizeX), Vector128.Create(0.25f) - turns, turns);
        turns = Vector128.ConditionalSelect(Vector128.LessThan(x, Vector128<float>.Zero), Vector128.Create(0.5f) - turns, turns);
        turns = Vector128.ConditionalSelect(Vector128.LessThan(y, Vector128<float>.Zero), Vector128<float>.One - turns, turns);
        return Vector128.AndNot(turns, Vector128.Equals(large, Vector128<float>.Zero));
    }
}
