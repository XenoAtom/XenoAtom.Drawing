// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The exact colors between two stops of a gradient, in every space and with everything that a gradient can have.</summary>
/// <remarks>It uses the functions of <see cref="Color"/>, so it is slow. <see cref="GradientPieces"/> has faster ones for the common spaces.</remarks>
internal readonly struct GradientWay
{
    /// <summary>The most places that <see cref="GetBends"/> finds: six hues on a circle, and one other.</summary>
    public const int MaxBends = 8;

    private readonly ColorSpace _space;
    private readonly ColorSpace? _gamut;
    private readonly BlendSpace _blendSpace;
    private readonly bool _isMultiplied;
    private readonly double _exponent;

    // The part of the way that the places of a gradient have
    private readonly double _firstShare;
    private readonly double _shareLength;

    // The numbers that are mixed, and the alpha. A hue is never multiplied by it.
    private readonly Vector256<double> _from;
    private readonly Vector256<double> _to;

    /// <summary>Creates the way from one stop to the next one.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="blendSpace">What the target mixes.</param>
    /// <param name="from">The first color. <see cref="ColorComponents.Match"/> has prepared both.</param>
    /// <param name="to">The second one.</param>
    /// <param name="start">The place of the first color.</param>
    /// <param name="end">The place of the second one.</param>
    /// <param name="middle">Where the way is half done, or null.</param>
    /// <param name="maxPlace">The largest place. What is beyond it, and before the negative one, is cut off.</param>
    public GradientWay(Gradient gradient, BlendSpace blendSpace, in ColorComponents from, in ColorComponents to, double start, double end, double? middle, double maxPlace)
    {
        (_space, _blendSpace) = (gradient.Interpolation, blendSpace);
        var (first, last) = (from.Values, to.Values);
        if (gradient.BoundedGamut is { } gamut && !FitsGamut(gamut, _space, first, last))
        {
            _gamut = gamut;
        }
        (first.Alpha, last.Alpha) = (Math.Clamp(first.Alpha, 0, 1), Math.Clamp(last.Alpha, 0, 1));
        var isAlphaSeparate = gradient.IsAlphaSeparate && first.Alpha != last.Alpha;
        _isMultiplied = !isAlphaSeparate && first.Alpha != last.Alpha;
        (_from, _to) = (Multiply(first, _space, _isMultiplied), Multiply(last, _space, _isMultiplied));

        (_exponent, _firstShare, _shareLength) = (1, 0, 1);
        if (start < end)
        {
            if (start < -maxPlace || end > maxPlace)
            {
                _firstShare = GetShare(Math.Clamp(start, -maxPlace, maxPlace));
                _shareLength = GetShare(Math.Clamp(end, -maxPlace, maxPlace)) - _firstShare;
            }
            if (middle is { } offset)
            {
                var half = GetShare(offset);
                _exponent = half <= 0 ? 0 : half >= 1 ? double.PositiveInfinity : Math.Log(0.5) / Math.Log(half);
            }
        }
        IsLine = !NeedsFitting && !isAlphaSeparate && _exponent == 1 && _shareLength == 1;

        // Their distance can be infinite, so all numbers are halves.
        double GetShare(double offset) => (offset * 0.5 - start * 0.5) / (end * 0.5 - start * 0.5);

        static Vector256<double> Multiply((double First, double Second, double Third, double Alpha) values, ColorSpace space, bool isMultiplied)
        {
            var (factor, hueIndex) = (isMultiplied ? values.Alpha : 1, ColorSpaces.GetHueIndex(space));
            return Vector256.Create(values.First * (hueIndex == 0 ? 1 : factor), values.Second * factor, values.Third * (hueIndex == 2 ? 1 : factor), values.Alpha);
        }
    }

    // Every supported RGB gamut contains sRGB, and Display P3 contains itself (Rec. 2020's blue is slightly negative for pure P3 red). Alpha and hints never take a segment beyond its ends.
    private static bool FitsGamut(ColorSpace gamut, ColorSpace space, (double First, double Second, double Third, double Alpha) from,
        (double First, double Second, double Third, double Alpha) to)
    {
        if (space is ColorSpace.Linear or ColorSpace.EncodedSrgb
            || (space == ColorSpace.DisplayP3 && gamut == ColorSpace.DisplayP3))
        {
            return Inside(from.First, from.Second, from.Third) && Inside(to.First, to.Second, to.Third);
        }
        if (space != ColorSpace.Oklab)
        {
            return false;
        }

        // Linear light along an Oklab segment is a cubic. Its four Bézier controls bound the whole curve, unlike samples alone.
        // Solve for the two inner controls from the colors at one and two thirds.
        var a = Light(0);
        var b = Light(1.0 / 3);
        var c = Light(2.0 / 3);
        var d = Light(1);
        return Fits(a.R, b.R, c.R, d.R) && Fits(a.G, b.G, c.G, d.G) && Fits(a.B, b.B, c.B, d.B);

        (double R, double G, double B) Light(double t) => ColorSpaces.FromOklab(
            from.First * (1 - t) + to.First * t, from.Second * (1 - t) + to.Second * t, from.Third * (1 - t) + to.Third * t);

        static bool Inside(double r, double g, double b) => r is >= 0 and <= 1 && g is >= 0 and <= 1 && b is >= 0 and <= 1;

        // A primary on the boundary can be just outside it after the round trip through Oklab.
        static bool Fits(double a, double b, double c, double d)
            => FitsChannel(a) && FitsChannel(d) && FitsChannel(InnerControl(a, b, c, d)) && FitsChannel(InnerControl(d, c, b, a));

        static bool FitsChannel(double value) => value is >= -1e-12 and <= 1.000000000001;
    }

    // The first inner Bézier control of the cubic through a, b, c and d at 0, 1/3, 2/3 and 1.
    private static double InnerControl(double a, double b, double c, double d) => (18 * b - 9 * c - 5 * a + 2 * d) / 6;

    /// <summary>Whether colors along this way can need gamut mapping.</summary>
    public bool NeedsFitting => _gamut.HasValue;

    /// <summary>Gets whether the numbers multiplied by their alpha grow evenly from the first place to the last one, if none of them is a hue.</summary>
    public bool IsLine { get; }

    /// <summary>Gets whether both colors are the same, also in all numbers that are mixed.</summary>
    public bool IsOneColor => _from == _to;

    /// <summary>Gets whether the second color begins at once.</summary>
    public bool IsChangedAtStart => _exponent == 0;

    /// <summary>Gets whether the second color only begins at its place.</summary>
    public bool IsChangedAtEnd => double.IsPositiveInfinity(_exponent);

    /// <summary>Gets whether the alpha changes, and not evenly.</summary>
    public bool HasCurvedAlpha => _exponent != 1 && _from[3] != _to[3];

    /// <summary>Gets the color of a stop, for the target, and multiplied by its alpha.</summary>
    /// <param name="share">0 for the first stop, or 1 for the second one.</param>
    public Vector4 GetColorOfStop(int share) => GetColor((double)share, out _);

    /// <summary>A color already evaluated on this way, including its alpha.</summary>
    internal readonly record struct Sample(float Share, Vector4 Color)
    {
        public bool Matches(float share) => BitConverter.SingleToInt32Bits(Share) == BitConverter.SingleToInt32Bits(share);
    }

    /// <summary>Gets the colors at shares of the way, reusing the two ends of a subdivision if their shares match.</summary>
    /// <returns>Whether fitting changed any of the newly evaluated colors.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GetColors(Vector128<float> shares, out Vector128<float> red, out Vector128<float> green, out Vector128<float> blue, out Vector128<float> alpha,
        ReadOnlySpan<Sample> ends = default)
    {
        var fit0 = false;
        var fit3 = false;
        var first = !ends.IsEmpty && ends[0].Matches(shares[0]) ? ends[0].Color : GetColor(shares[0], out fit0);
        var second = GetColor(shares[1], out var fit1);
        var third = GetColor(shares[2], out var fit2);
        var fourth = !ends.IsEmpty && ends[1].Matches(shares[3]) ? ends[1].Color : GetColor(shares[3], out fit3);
        red = Vector128.Create(first.X, second.X, third.X, fourth.X);
        green = Vector128.Create(first.Y, second.Y, third.Y, fourth.Y);
        blue = Vector128.Create(first.Z, second.Z, third.Z, fourth.Z);
        alpha = Vector128.Create(first.W, second.W, third.W, fourth.W);
        return fit0 | fit1 | fit2 | fit3;
    }

    /// <summary>
    /// Gets the shares of the way between the places at which a color of <see cref="ColorSpace.Hsl"/> or <see cref="ColorSpace.Hwb"/> bends at once, in their
    /// order: where red, green or blue starts or ends to change, which is at each sixth of the circle, and at the lightness 0.5, or where white and black are
    /// together 1. In Oklab, include the extrema where a channel can leave the gamut between samples.
    /// </summary>
    /// <param name="bends">Gets them, with <see cref="MaxBends"/> elements.</param>
    /// <returns>Their number.</returns>
    public int GetBends(Span<float> bends)
    {
        if (_space == ColorSpace.Oklab && _gamut is { } gamut)
        {
            return GetOklabExtrema(gamut, bends);
        }
        if (_space is not (ColorSpace.Hsl or ColorSpace.Hwb))
        {
            return 0;
        }
        var count = 0;
        var (from, to) = (_from[0], _to[0]);
        for (var hue = (Math.Floor(Math.Min(from, to) / 60) + 1) * 60; hue < Math.Max(from, to) && count < MaxBends - 1; hue += 60)
        {
            count += TryGetPlace((hue - from) / (to - from), out bends[count]) ? 1 : 0;
        }
        var (first, last) = (GetDistance(_from), GetDistance(_to));
        if (first * last < 0)
        {
            count += TryGetPlace(first / (first - last), out bends[count]) ? 1 : 0;
        }
        bends[..count].SortNumbers();
        return count;
    }

    // Sample the cubic in the destination primaries. A small excursion can lie entirely between the usual samples of GradientPieces.
    private int GetOklabExtrema(ColorSpace gamut, Span<float> bends)
    {
        if (_isMultiplied && (_from[3] == 0 || _to[3] == 0))
        {
            return 0; // A single color fading out.
        }
        var from = _isMultiplied ? _from / _from[3] : _from;
        var to = _isMultiplied ? _to / _to[3] : _to;
        var a = Light(0);
        var b = Light(1.0 / 3);
        var c = Light(2.0 / 3);
        var d = Light(1);
        var count = 0;
        for (var channel = 0; channel < 3; channel++)
        {
            // The first differences of the four Bézier controls give the quadratic derivative.
            var p = InnerControl(a[channel], b[channel], c[channel], d[channel]);
            var q = InnerControl(d[channel], c[channel], b[channel], a[channel]);
            var (x, y, z) = (p - a[channel], q - p, d[channel] - q);
            var discriminant = y * y - x * z;
            if (discriminant > 0)
            {
                var root = x - y + Math.CopySign(Math.Sqrt(discriminant), x - y);
                count += AddExtremum(root / (x - 2 * y + z), bends[count..]);
                count += AddExtremum(x / root, bends[count..]);
            }
        }
        bends[..count].SortNumbers();
        return count;

        Vector256<double> Light(double t)
        {
            var v = from * (1 - t) + to * t;
            var rgb = ColorSpaces.FromOklab(v[0], v[1], v[2]);
            var light = ColorSpaces.ToLightOf(gamut, rgb.R, rgb.G, rgb.B);
            return Vector256.Create(light.R, light.G, light.B, 0);
        }
    }

    private int AddExtremum(double t, Span<float> bends)
    {
        if (!(t > 0 && t < 1))
        {
            return 0;
        }
        var share = _isMultiplied ? t * _from[3] / ((1 - t) * _to[3] + t * _from[3]) : t;
        return TryGetPlace(share, out bends[0]) ? 1 : 0;
    }

    // How far a color is from the one at which it bends. It grows evenly on the way.
    private double GetDistance(Vector256<double> value)
        => (_space == ColorSpace.Hsl ? value[2] : (value[1] + value[2]) * 0.5) - 0.5 * (_isMultiplied ? value[3] : 1);

    // The way back from a share of the colors to the one of the places
    private bool TryGetPlace(double share, out float place)
    {
        place = (float)(((_exponent == 1 ? share : Math.Pow(share, 1 / _exponent)) - _firstShare) / _shareLength);
        return place is > 0 and < 1;
    }

    private Vector4 GetColor(float place, out bool wasFitted)
    {
        var share = _firstShare + _shareLength * place;
        return GetColor(_exponent == 1 || share <= 0 ? share : Math.Pow(share, _exponent), out wasFitted);
    }

    private Vector4 GetColor(double share, out bool wasFitted)
    {
        wasFitted = false;
        var value = _from * (1 - share) + _to * share;
        var alpha = value[3];
        if (!(alpha >= Paint.MinAlpha))
        {
            return new(0, 0, 0, (float)alpha);
        }
        var (divisor, hueIndex) = (_isMultiplied ? alpha : 1, ColorSpaces.GetHueIndex(_space));
        var (first, second, third) = (value[0] / (hueIndex == 0 ? 1 : divisor), value[1] / divisor, value[2] / (hueIndex == 2 ? 1 : divisor));
        var targetSpace = _blendSpace.ToColorSpace();
        if (_space != targetSpace || _gamut.HasValue)
        {
            (first, second, third) = ColorSpaces.ToLinear(_space, first, second, third);
            if (_gamut is { } gamut)
            {
                var color = Color.FromLinear(Limit(first), Limit(second), Limit(third));
                var fitted = color.FitTo(gamut);
                if (fitted != color)
                {
                    wasFitted = true;
                    (first, second, third) = (fitted.R, fitted.G, fitted.B);
                }
            }
            if (_blendSpace.IsEncoded())
            {
                (first, second, third) = ColorSpaces.FromLinear(targetSpace, first, second, third);
            }
        }
        return new(Limit(first * alpha), Limit(second * alpha), Limit(third * alpha), (float)alpha);

        // Between two colors that a float can have, huge numbers can give more light, or no number.
        static float Limit(double light) => double.IsNaN(light) ? 0 : (float)Math.Clamp(light, -Gradient.MaxLight, Gradient.MaxLight);
    }
}
