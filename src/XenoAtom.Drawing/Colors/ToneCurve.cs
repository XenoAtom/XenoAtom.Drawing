// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>What the numbers of a channel mean: the way from a stored value, from 0 to 1, to linear light.</summary>
internal sealed class ToneCurve : IEquatable<ToneCurve>
{
    // The values with 8 and with 10 bits, and between which linear light each one stays the same. Only files with a profile need them.
    private static (double Value, double Low, double High)[]? s_srgbLimits;

    private readonly Func<double, double> _function;
    private readonly double _gamma;
    private float[]? _table8;
    private float[]? _table16;

    private ToneCurve(Func<double, double> function, double gamma = double.NaN)
    {
        _function = function;
        _gamma = gamma;
    }

    public static ToneCurve Srgb { get; } = new(DecodeSrgb);

    public static ToneCurve Linear { get; } = new(static value => value);

    /// <summary>The white level of ITU-R BT.2408 and CSS Color HDR, in candelas per square meter.</summary>
    internal const double DefaultWhiteLevel = 203.0;

    /// <summary>The peak luminance of SMPTE ST 2084 (PQ), in candelas per square meter.</summary>
    internal const double PqPeakNits = 10000.0;

    internal const double PqM1 = 2610 / 16384.0;
    internal const double PqM2 = 2523 / 4096.0 * 128;
    internal const double PqC1 = 3424 / 4096.0;
    internal const double PqC2 = 2413 / 4096.0 * 32;
    internal const double PqC3 = 2392 / 4096.0 * 32;

    internal const double HlgA = 0.17883277;
    internal const double HlgB = 0.28466892;
    internal const double HlgC = 0.55991073;

    /// <summary>The brightest light of HLG relative to SDR white at 0.75, as CSS Color HDR defines it.</summary>
    internal const double HlgPeak = 3.7743;

    /// <summary>
    /// Gets the curve of SMPTE ST 2084 for displays with a high range. It means a number of candelas per square meter. White is at 203 of
    /// them, as ITU-R BT.2408 recommends.
    /// </summary>
    public static ToneCurve PerceptualQuantizer { get; } = new(static value =>
    {
        var power = Math.Pow(value, 1 / PqM2);
        return Math.Pow(Math.Max(power - PqC1, 0) / (PqC2 - PqC3 * power), 1 / PqM1) * PqPeakNits / DefaultWhiteLevel;
    });

    /// <summary>
    /// Gets the curve of hybrid log-gamma, as CSS Color HDR has it. White is at 0.75. The brightest light is 3.77 times as strong, and nothing is
    /// changed for the brightness of a display.
    /// </summary>
    public static ToneCurve HybridLogGamma { get; } = new(static value =>
        (value <= 0.5 ? value * value / 3 : (Math.Exp((value - HlgC) / HlgA) + HlgB) / 12) * HlgPeak);

    /// <summary>Encodes normalized luminance from 0 to 1 (where 1 is 10,000 cd/m²) with SMPTE ST 2084 (PQ).</summary>
    public static double EncodePq(double value)
    {
        value = Math.Clamp(value, 0, 1);
        if (value == 0)
        {
            return 0;
        }
        var power = Math.Pow(value, PqM1);
        return Math.Pow((PqC1 + PqC2 * power) / (1 + PqC3 * power), PqM2);
    }

    /// <summary>Encodes normalized HLG scene light from 0 to 1 (where 1 is <see cref="HlgPeak"/> times SDR white).</summary>
    public static double EncodeHlg(double value)
    {
        value = Math.Clamp(value, 0, 1);
        return value <= 1 / 12.0 ? Math.Sqrt(3 * value) : HlgA * Math.Log(12 * value - HlgB) + HlgC;
    }

    /// <summary>Gets the curve of a reference display for video, which ITU-R BT.1886 describes.</summary>
    public static ToneCurve Bt1886 { get; } = CreateGamma(2.4);

    /// <summary>Gets the curve of old displays for NTSC.</summary>
    public static ToneCurve Gamma22 { get; } = CreateGamma(2.2);

    /// <summary>Gets the curve of old displays for PAL.</summary>
    public static ToneCurve Gamma28 { get; } = CreateGamma(2.8);

    /// <summary>Gets the linear light of all values with 8 bits.</summary>
    public ReadOnlySpan<float> Table8 => _table8 ??= CreateTable(256);

    /// <summary>Gets the linear light of all values with 16 bits.</summary>
    public ReadOnlySpan<float> Table16 => _table16 ??= CreateTable(65536);

    public static ToneCurve CreateGamma(double gamma) => new(value => Math.Pow(value, gamma), gamma);

    /// <inheritdoc />
    public bool Equals(ToneCurve? other) => ReferenceEquals(this, other) || other is not null && _gamma == other._gamma;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ToneCurve other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => double.IsNaN(_gamma) ? RuntimeHelpers.GetHashCode(this) : _gamma.GetHashCode();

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

    /// <summary>Gets whether values with 8 and with 10 bits stay the same when they are taken for sRGB.</summary>
    public bool IsCloseToSrgb()
    {
        foreach (var (value, low, high) in s_srgbLimits ??= CreateSrgbLimits())
        {
            var light = Evaluate(value);
            if (light < low || light > high)
            {
                return false;
            }
        }
        return true;
    }

    private static (double Value, double Low, double High)[] CreateSrgbLimits()
    {
        var limits = new (double, double, double)[256 + 1024];
        var index = 0;
        foreach (var max in (ReadOnlySpan<int>)[255, 1023])
        {
            for (var i = 0; i <= max; i++)
            {
                // Between the middles to both neighbors, with some distance.
                limits[index++] = (i / (double)max, i == 0 ? double.NegativeInfinity : DecodeSrgb((i - 0.45) / max), i == max ? double.PositiveInfinity : DecodeSrgb((i + 0.45) / max));
            }
        }
        return limits;
    }

    private float[] CreateTable(int count)
    {
        var table = new float[count];
        for (var i = 0; i < count; i++)
        {
            var light = Evaluate(i / (count - 1.0));
            var nearest = (float)light;

            // The nearest float can be the middle between two halves when the light is only close to it. Its neighbor rounds to the right half.
            if ((Half)nearest != (Half)light)
            {
                nearest = nearest < light ? float.BitIncrement(nearest) : float.BitDecrement(nearest);
            }
            table[i] = nearest;
        }
        return table;
    }
}
