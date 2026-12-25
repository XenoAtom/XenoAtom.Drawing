// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the numbers of a channel mean: the way from a stored value, from 0 to 1, to linear light.</summary>
internal sealed class ToneCurve
{
    private readonly Func<double, double> _function;
    private float[]? _table8;
    private float[]? _table16;

    private ToneCurve(Func<double, double> function) => _function = function;

    public static ToneCurve Srgb { get; } = new(DecodeSrgb);

    public static ToneCurve Linear { get; } = new(static value => value);

    /// <summary>
    /// Gets the curve of SMPTE ST 2084 for displays with a high range. It means a number of candelas per square meter. White is at 203 of
    /// them, as ITU-R BT.2408 recommends.
    /// </summary>
    public static ToneCurve PerceptualQuantizer { get; } = new(static value =>
    {
        const double m1 = 2610 / 16384.0;
        const double m2 = 2523 / 4096.0 * 128;
        const double c1 = 3424 / 4096.0;
        const double c2 = 2413 / 4096.0 * 32;
        const double c3 = 2392 / 4096.0 * 32;
        var power = Math.Pow(value, 1 / m2);
        return Math.Pow(Math.Max(power - c1, 0) / (c2 - c3 * power), 1 / m1) * 10000 / 203;
    });

    /// <summary>Gets the linear light of all values with 8 bits.</summary>
    public ReadOnlySpan<float> Table8 => _table8 ??= CreateTable(256);

    /// <summary>Gets the linear light of all values with 16 bits.</summary>
    public ReadOnlySpan<float> Table16 => _table16 ??= CreateTable(65536);

    public static ToneCurve CreateGamma(double gamma) => new(value => Math.Pow(value, gamma));

    /// <summary>Creates a curve of an ICC profile: a power above a point, and a line below it.</summary>
    public static ToneCurve CreateParametric(double gamma, double a, double b, double c, double d, double e, double f)
        => new(value => value >= d ? Math.Pow(Math.Max(a * value + b, 0), gamma) + e : c * value + f);

    /// <summary>Creates a curve that goes through points at the same distance, with straight lines between them.</summary>
    /// <param name="points">At least two values from 0 to 65535.</param>
    public static ToneCurve CreateTable(ushort[] points) => new(value =>
    {
        var position = value * (points.Length - 1);
        var index = Math.Min((int)position, points.Length - 2);
        return double.Lerp(points[index], points[index + 1], position - index) / 65535;
    });

    public static double DecodeSrgb(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    /// <summary>Gets the linear light of a value from 0 to 1. A curve from a file can give anything, but never NaN.</summary>
    public double Evaluate(double value)
    {
        var result = _function(value);
        return double.IsNaN(result) ? 0 : Math.Clamp(result, -1000, 1000);
    }

    /// <summary>Gets whether a value with 8 bits stays the same when it is taken for sRGB.</summary>
    public bool IsCloseToSrgb()
    {
        for (var i = 0; i < 256; i++)
        {
            // Between the middles to both neighbors, with some distance.
            var value = Evaluate(i / 255.0);
            if ((i > 0 && value < DecodeSrgb((i - 0.45) / 255)) || (i < 255 && value > DecodeSrgb((i + 0.45) / 255)))
            {
                return false;
            }
        }
        return true;
    }

    private float[] CreateTable(int count)
    {
        var table = new float[count];
        for (var i = 0; i < count; i++)
        {
            table[i] = (float)Evaluate(i / (count - 1.0));
        }
        return table;
    }
}
