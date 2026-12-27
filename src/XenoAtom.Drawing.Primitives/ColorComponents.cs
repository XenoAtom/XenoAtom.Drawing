// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// A color as CSS writes it: the three numbers of a <see cref="ColorSpace"/> and an alpha, where each of them can be missing, as <c>none</c> in
/// <c>oklch(0.7 0.2 none)</c>.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="Color"/> has linear light, which is all that drawing needs. This type is for the way between two colors: a gray that was written with a hue
/// keeps it, and a number that is missing is the one of the other color. <see cref="ColorSpace"/> has a table of the numbers, their units and their ranges.
/// </para>
/// <para>The default value is transparent black in <see cref="ColorSpace.Linear"/>. The conversions follow CSS Color 4, the draft of 22 December 2026.</para>
/// </remarks>
/// <example>
/// <code>
/// // color-mix(in oklch, oklch(0.6 0 120) 25%, oklch(0.7 0.2 none))
/// var gray = new ColorComponents(ColorSpace.Oklch, 0.6, 0, 120);
/// var strong = new ColorComponents(ColorSpace.Oklch, 0.7, 0.2, null);
/// Color mix = ColorComponents.Lerp(gray, strong, 0.75, ColorSpace.Oklch, HueDirection.Shorter).ToColor();
/// </code>
/// </example>
public readonly record struct ColorComponents
{
    private readonly double _first;
    private readonly double _second;
    private readonly double _third;
    private readonly double _alpha;

    // A bit for each number that is missing. This one is 0 then.
    private readonly int _missing;

    /// <summary>Creates an opaque color from the numbers of a space.</summary>
    /// <param name="space">What the numbers say.</param>
    /// <param name="first">The first number, or null if it is missing. In <see cref="ColorSpace.Hsl"/> and <see cref="ColorSpace.Hwb"/>, this is the hue in degrees.</param>
    /// <param name="second">The second number, or null if it is missing.</param>
    /// <param name="third">The third number, or null if it is missing. In <see cref="ColorSpace.Lch"/> and <see cref="ColorSpace.Oklch"/>, this is the hue in degrees.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not a value of the enumeration.</exception>
    public ColorComponents(ColorSpace space, double? first, double? second, double? third) : this(space, first, second, third, 1)
    {
    }

    /// <summary>Creates a color from the numbers of a space.</summary>
    /// <param name="space">What the numbers say.</param>
    /// <param name="first">The first number, or null if it is missing. In <see cref="ColorSpace.Hsl"/> and <see cref="ColorSpace.Hwb"/>, this is the hue in degrees.</param>
    /// <param name="second">The second number, or null if it is missing.</param>
    /// <param name="third">The third number, or null if it is missing. In <see cref="ColorSpace.Lch"/> and <see cref="ColorSpace.Oklch"/>, this is the hue in degrees.</param>
    /// <param name="alpha">The alpha, or null if it is missing: 0 is transparent, 1 is opaque.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not a value of the enumeration.</exception>
    public ColorComponents(ColorSpace space, double? first, double? second, double? third, double? alpha)
        : this(space, first ?? 0, second ?? 0, third ?? 0, alpha ?? 0, (first is null ? 1 : 0) | (second is null ? 2 : 0) | (third is null ? 4 : 0) | (alpha is null ? 8 : 0))
    {
        ThrowIfNotDefined(space);
    }

    private ColorComponents(ColorSpace space, double first, double second, double third, double alpha, int missing)
        => (Space, _first, _second, _third, _alpha, _missing) = (space, first, second, third, alpha, missing);

    /// <summary>Gets what the numbers say.</summary>
    public ColorSpace Space { get; }

    /// <summary>Gets the first number, or null if it is missing. In <see cref="ColorSpace.Hsl"/> and <see cref="ColorSpace.Hwb"/>, this is the hue in degrees.</summary>
    public double? First => Get(_first, 0);

    /// <summary>Gets the second number, or null if it is missing.</summary>
    public double? Second => Get(_second, 1);

    /// <summary>Gets the third number, or null if it is missing. In <see cref="ColorSpace.Lch"/> and <see cref="ColorSpace.Oklch"/>, this is the hue in degrees.</summary>
    public double? Third => Get(_third, 2);

    /// <summary>Gets the alpha, or null if it is missing.</summary>
    public double? Alpha => Get(_alpha, 3);

    /// <summary>Gets whether no number is missing.</summary>
    internal bool IsWhole => _missing == 0;

    /// <summary>Gets whether no number is infinite or <c>NaN</c>.</summary>
    internal bool IsFinite => double.IsFinite(_first) && double.IsFinite(_second) && double.IsFinite(_third) && double.IsFinite(_alpha);

    /// <summary>Gets the numbers, where a missing one is 0.</summary>
    internal (double First, double Second, double Third, double Alpha) Values => (_first, _second, _third, _alpha);

    /// <summary>Gets the numbers of a color in a space.</summary>
    /// <param name="color">The color.</param>
    /// <param name="space">The space.</param>
    /// <returns>The numbers. A gray has no hue in a space with one: it is missing, and the chroma or the saturation is 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not a value of the enumeration.</exception>
    public static ColorComponents From(Color color, ColorSpace space)
    {
        ThrowIfNotDefined(space);
        return FromLinear(space, color.R, color.G, color.B, color.A);
    }

    /// <summary>Converts to the numbers of another space.</summary>
    /// <param name="space">The space.</param>
    /// <returns>
    /// The same color. In its own space, nothing changes. Otherwise, a number that is missing is 0, but is also missing in the other space if this one has
    /// the same kind of number: red, green, blue, a lightness, a chroma or saturation, a hue, an a, a b, or the alpha. If all others are missing, all others are
    /// missing there too. A gray has no hue, and neither has a color that only differs from one by an error of rounding.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not a value of the enumeration.</exception>
    public ColorComponents ConvertTo(ColorSpace space)
    {
        ThrowIfNotDefined(space);
        if (space == Space)
        {
            return this;
        }
        var (first, second, third) = ColorSpaces.RemoveRest(Space, _first, _second, _third);
        var (r, g, b) = ColorSpaces.ToLinear(Space, first, second, third);
        var color = FromLinear(space, r, g, b, _alpha);
        return _missing == 0 ? color : color.WithMissing(CarryForward(space));
    }

    /// <summary>Converts to linear light. A number that is missing is 0.</summary>
    public Color ToColor()
    {
        var (r, g, b) = ColorSpaces.ToLinear(Space, _first, _second, _third);
        return Color.FromLinear(r, g, b, _alpha);
    }

    /// <summary>Interpolates between two colors in a space, as <c>color-mix()</c> and the gradients of CSS do.</summary>
    /// <param name="from">The color for the amount 0.</param>
    /// <param name="to">The color for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <param name="space">The space in which the way is a straight line. Both colors are <see cref="ConvertTo">converted</see> to it.</param>
    /// <param name="hueDirection">The way of the hue. In a space without a hue, it changes nothing.</param>
    /// <returns>
    /// The numbers in this space. One that is missing in only one color is the one of the other color, and one that is missing in both stays missing.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> or <paramref name="hueDirection"/> is not a value of its enumeration.</exception>
    /// <remarks>
    /// A color counts as much as its alpha, but its hue does not. An alpha below 0 or above 1 counts as 0 or 1. Without any alpha, the result is transparent
    /// black.
    /// </remarks>
    public static ColorComponents Lerp(in ColorComponents from, in ColorComponents to, double amount, ColorSpace space, HueDirection hueDirection)
    {
        ThrowIfNotDefined(hueDirection);
        var (first, last) = (from.ConvertTo(space).ClampAlpha(), to.ConvertTo(space).ClampAlpha());
        Match(ref first, ref last, hueDirection, isRounded: from.Space != space || to.Space != space);
        var alpha = Mix(first._alpha, last._alpha, amount);

        // How much of the way the premultiplied numbers go, and whether there are any
        var hasAlpha = (first._missing & 8) == 0;
        var share = hasAlpha && first._alpha != last._alpha && alpha != 0 ? last._alpha * amount / alpha : amount;
        var factor = hasAlpha && alpha == 0 ? 0 : 1;
        var hueIndex = ColorSpaces.GetHueIndex(space);
        return new(space, Get(0, first._first, last._first), Get(1, first._second, last._second), Get(2, first._third, last._third), alpha, first._missing);

        double Get(int index, double start, double end) => index == hueIndex ? ColorSpaces.ToHue(Mix(start, end, amount)) : Mix(start, end, share) * factor;

        // Exact at both ends, and for two equal numbers
        static double Mix(double start, double end, double share) => start == end ? start : start * (1 - share) + end * share;
    }

    // Two hues that differ by less degrees are the same one after a conversion, or else an error of rounding decides about a whole turn, as from red to a dark red.
    private const double SameHue = 0.001;

    private ColorComponents ClampAlpha() => new(Space, _first, _second, _third, Math.Clamp(_alpha, 0, 1), _missing);

    /// <summary>
    /// Prepares two colors of the same space for the way between them: what is missing in one of them is the number of the other, and the difference of the
    /// hues is the way to go. A hue can be larger than 360 then. If both have none, nothing turns, in any direction.
    /// </summary>
    /// <param name="from">The first color.</param>
    /// <param name="to">The second color.</param>
    /// <param name="hueDirection">The way of the hue.</param>
    /// <param name="isRounded">Whether one of them was converted to the space, so that two equal hues can differ a little.</param>
    internal static void Match(ref ColorComponents from, ref ColorComponents to, HueDirection hueDirection, bool isRounded)
    {
        if ((from._missing | to._missing) != 0)
        {
            var (first, last) = (from, to);
            from = first.FillFrom(last);
            to = last.FillFrom(first);
        }
        var hueIndex = ColorSpaces.GetHueIndex(from.Space);
        if (hueIndex >= 0 && (from._missing & 1 << hueIndex) != 0)
        {
            return;
        }
        switch (hueIndex)
        {
            case 0:
                var (start, end) = GetWay(from._first, to._first, hueDirection, isRounded);
                from = new(from.Space, start, from._second, from._third, from._alpha, from._missing);
                to = new(to.Space, end, to._second, to._third, to._alpha, to._missing);
                break;
            case 2:
                (start, end) = GetWay(from._third, to._third, hueDirection, isRounded);
                from = new(from.Space, from._first, from._second, start, from._alpha, from._missing);
                to = new(to.Space, to._first, to._second, end, to._alpha, to._missing);
                break;
        }

        static (double From, double To) GetWay(double from, double to, HueDirection direction, bool isRounded)
        {
            (from, to) = (ColorSpaces.ToHue(from), ColorSpaces.ToHue(to));
            var way = to - from;
            var shortest = Math.Abs(way) > 180 ? way - Math.CopySign(360, way) : way;
            if (isRounded && Math.Abs(shortest) < SameHue)
            {
                return (from, from + shortest + (direction == HueDirection.Longer ? 360 : 0));
            }
            var (addsToFrom, addsToTo) = direction switch
            {
                HueDirection.Shorter => (way > 180, way < -180),
                HueDirection.Longer => (way is > 0 and < 180, way is > -180 and <= 0),
                HueDirection.Increasing => (false, way < 0),
                _ => (way > 0, false),
            };
            return (addsToFrom ? from + 360 : from, addsToTo ? to + 360 : to);
        }
    }

    /// <summary>Returns the numbers in the way of CSS, such as <c>Oklch(0.7 0.2 none / 1)</c>. The text is the same in every culture.</summary>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Space}({Text(First)} {Text(Second)} {Text(Third)} / {Text(Alpha)})");

        static string Text(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "none";
    }

    internal static void ThrowIfNotDefined(HueDirection hueDirection, [CallerArgumentExpression(nameof(hueDirection))] string? name = null)
    {
        if ((uint)hueDirection > (uint)HueDirection.Decreasing)
        {
            throw new ArgumentOutOfRangeException(name, hueDirection, "The direction is not a value of the enumeration.");
        }
    }

    private static void ThrowIfNotDefined(ColorSpace space)
    {
        if (!ColorSpaces.IsDefined(space))
        {
            throw new ArgumentOutOfRangeException(nameof(space), space, "The space is not a value of the enumeration.");
        }
    }

    private static ColorComponents FromLinear(ColorSpace space, double r, double g, double b, double alpha)
    {
        var (first, second, third) = ColorSpaces.FromLinear(space, r, g, b);
        var hueIndex = ColorSpaces.GetHueIndex(space);
        var color = new ColorComponents(space, first, second, third, alpha, 0);
        return hueIndex >= 0 && double.IsNaN(hueIndex == 0 ? first : third) ? color.WithMissing(1 << hueIndex) : color;
    }

    private double? Get(double value, int index) => (_missing & 1 << index) != 0 ? null : value;

    private ColorComponents WithMissing(int missing)
    {
        missing |= _missing;
        return new(Space, Keep(_first, 0), Keep(_second, 1), Keep(_third, 2), Keep(_alpha, 3), missing);

        double Keep(double value, int index) => (missing & 1 << index) != 0 ? 0 : value;
    }

    private ColorComponents FillFrom(in ColorComponents other) => new(
        Space,
        (_missing & 1) != 0 ? other._first : _first,
        (_missing & 2) != 0 ? other._second : _second,
        (_missing & 4) != 0 ? other._third : _third,
        (_missing & 8) != 0 ? other._alpha : _alpha,
        _missing & other._missing);

    // What is missing in another space, if it is missing here.
    private int CarryForward(ColorSpace space)
    {
        var from = GetKinds(Space);
        var to = GetKinds(space);
        var (missing, own, others) = (_missing & 8, 7, 7);
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                if (from[i] == to[j] && from[i] != None)
                {
                    missing |= (_missing >> i & 1) << j;
                    (own, others) = (own & ~(1 << i), others & ~(1 << j));
                }
            }
        }

        // The numbers that have no partner count as one: they are only missing together.
        return own != 0 && (_missing & own) == own ? missing | others : missing;
    }

    private const byte None = 0;

    // The kinds of the three numbers. Two spaces have the same kind of number if a missing one stays missing between them.
    private static ReadOnlySpan<byte> GetKinds(ColorSpace space) => space switch
    {
        ColorSpace.Oklab or ColorSpace.Lab => "Lab"u8,
        ColorSpace.Oklch or ColorSpace.Lch => "LCH"u8,
        ColorSpace.Hsl => "HCL"u8,
        ColorSpace.Hwb => "H\0\0"u8,
        _ => "RGB"u8,
    };
}
