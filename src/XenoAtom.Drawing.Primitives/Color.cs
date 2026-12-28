// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A color: the light of red, green and blue, and an alpha. Each one is a <see cref="float"/>.</summary>
/// <remarks>
/// <para>
/// The numbers are linear light, where 0.5 is half of the light. They are not the numbers of <c>#rrggbb</c>, which are encoded with the curve
/// of sRGB: <see cref="FromSrgb(byte, byte, byte)"/> and <see cref="Parse(string)"/> take those. Blending and gradients are right in linear light.
/// </para>
/// <para>
/// Red, green and blue are the primaries of sRGB. Colors of a wider gamut, as from <see cref="FromDisplayP3(double, double, double)"/>, have
/// numbers below 0 or above 1. Nothing clips them before they are converted to <see cref="ColorRgba8"/>.
/// </para>
/// <para>
/// The light is not multiplied by the alpha: see <see cref="ToPremultiplied"/>. In memory, a color is four <see cref="float"/> in the order
/// red, green, blue, alpha, without a gap. The default value is transparent.
/// </para>
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct Color : IEquatable<Color>, ISpanFormattable, ISpanParsable<Color>
{
    // One vector: red, green, blue, alpha. See the study of the layouts in XenoAtom.Drawing.Benchmarks.
    private readonly Vector128<float> _values;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Color(Vector128<float> values) => _values = values;

    /// <summary>Gets the linear light of red.</summary>
    public float R
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _values.ToScalar();
    }

    /// <summary>Gets the linear light of green.</summary>
    public float G
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _values.GetElement(1);
    }

    /// <summary>Gets the linear light of blue.</summary>
    public float B
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _values.GetElement(2);
    }

    /// <summary>Gets the alpha: 0 is transparent, 1 is opaque.</summary>
    public float A
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _values.GetElement(3);
    }

    /// <summary>Gets a value indicating whether no number is infinite or <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => VectorHelper.IsAllTrue(Vector128.IsFinite(_values));
    }

    /// <summary>Creates an opaque color from linear light. The numbers of <c>#rrggbb</c> belong into <see cref="FromSrgb(byte, byte, byte)"/>.</summary>
    /// <param name="r">The linear light of red.</param>
    /// <param name="g">The linear light of green.</param>
    /// <param name="b">The linear light of blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromLinear(double r, double g, double b) => new(Vector128.Create((float)r, (float)g, (float)b, 1));

    /// <summary>Creates a color from linear light. The numbers of <c>#rrggbbaa</c> belong into <see cref="FromSrgb(byte, byte, byte, byte)"/>.</summary>
    /// <param name="r">The linear light of red, not multiplied by the alpha.</param>
    /// <param name="g">The linear light of green, not multiplied by the alpha.</param>
    /// <param name="b">The linear light of blue, not multiplied by the alpha.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromLinear(double r, double g, double b, double alpha) => new(Vector128.Create((float)r, (float)g, (float)b, (float)alpha));

    // The named colors use this one. With numbers of double, the JIT without tiers finds their properties too large to inline them.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Color FromLinearF32(float r, float g, float b) => new(Vector128.Create(r, g, b, 1));

    /// <summary>Creates a color from linear light in a vector.</summary>
    /// <param name="value">Red, green, blue and alpha. The light is not multiplied by the alpha: <see cref="FromPremultiplied"/> takes such a vector.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromLinear(Vector4 value) => new(value.AsVector128());

    /// <summary>Creates a color from linear light that is multiplied by the alpha, as blending gives it.</summary>
    /// <param name="value">Red, green, blue and alpha.</param>
    /// <returns>The color. If its alpha is 0, it is <see cref="Colors.Transparent"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromPremultiplied(Vector4 value)
        => value.W == 0 ? default : new((value.AsVector128() / value.W).WithElement(3, value.W));

    /// <summary>Creates an opaque color from the numbers of sRGB with 8 bits, as <c>#rrggbb</c> has them.</summary>
    /// <param name="r">Red, from 0 to 255.</param>
    /// <param name="g">Green, from 0 to 255.</param>
    /// <param name="b">Blue, from 0 to 255.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromSrgb(byte r, byte g, byte b) => new ColorRgba8(r, g, b);

    /// <summary>Creates a color from the numbers of sRGB with 8 bits, as <c>#rrggbbaa</c> has them.</summary>
    /// <param name="r">Red, from 0 to 255, not multiplied by the alpha.</param>
    /// <param name="g">Green, from 0 to 255, not multiplied by the alpha.</param>
    /// <param name="b">Blue, from 0 to 255, not multiplied by the alpha.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 255 is opaque.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromSrgb(byte r, byte g, byte b, byte alpha) => new ColorRgba8(r, g, b, alpha);

    /// <summary>Converts many colors of sRGB with 8 bits to linear light, faster than one by one.</summary>
    /// <param name="colors">The colors. Bytes in the order red, green, blue, alpha become such a span with <c>MemoryMarshal.Cast</c>.</param>
    /// <param name="result">Where to write the colors. It may be longer than <paramref name="colors"/>: the rest stays as it is.</param>
    /// <exception cref="ArgumentException"><paramref name="result"/> is too short, or overlaps with <paramref name="colors"/>.</exception>
    /// <remarks>The colors are the same as from the conversion of one color.</remarks>
    public static void FromSrgb(ReadOnlySpan<ColorRgba8> colors, Span<Color> result)
    {
        SpanHelper.CheckResult(colors, result);
        SrgbKernels.Decode(colors, result);
    }

    /// <summary>Converts many colors to sRGB with 8 bits, faster than one by one.</summary>
    /// <param name="colors">The colors.</param>
    /// <param name="result">Where to write the colors. It may be longer than <paramref name="colors"/>: the rest stays as it is.</param>
    /// <exception cref="ArgumentException"><paramref name="result"/> is too short, or overlaps with <paramref name="colors"/>.</exception>
    /// <remarks>The colors are the same as from the conversion of one color: numbers outside of 0 to 1 are clipped, and <c>NaN</c> becomes 0.</remarks>
    public static void ToSrgb(ReadOnlySpan<Color> colors, Span<ColorRgba8> result)
    {
        SpanHelper.CheckResult(colors, result);
        SrgbKernels.Encode(colors, result);
    }

    /// <summary>Creates an opaque color from the encoded numbers of sRGB.</summary>
    /// <param name="r">Red, from 0 to 1. Numbers outside of it are colors of a wider gamut.</param>
    /// <param name="g">Green, from 0 to 1.</param>
    /// <param name="b">Blue, from 0 to 1.</param>
    public static Color FromEncodedSrgb(double r, double g, double b) => FromEncodedSrgb(r, g, b, 1);

    /// <summary>Creates a color from the encoded numbers of sRGB.</summary>
    /// <param name="r">Red, from 0 to 1. Numbers outside of it are colors of a wider gamut.</param>
    /// <param name="g">Green, from 0 to 1.</param>
    /// <param name="b">Blue, from 0 to 1.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    public static Color FromEncodedSrgb(double r, double g, double b, double alpha) => FromValues(ColorSpaces.FromSrgb(r, g, b), alpha);

    /// <summary>Creates an opaque color from the encoded numbers of Display P3, the gamut of many screens.</summary>
    /// <param name="r">Red, from 0 to 1.</param>
    /// <param name="g">Green, from 0 to 1.</param>
    /// <param name="b">Blue, from 0 to 1.</param>
    public static Color FromDisplayP3(double r, double g, double b) => FromDisplayP3(r, g, b, 1);

    /// <summary>Creates a color from the encoded numbers of Display P3, the gamut of many screens.</summary>
    /// <param name="r">Red, from 0 to 1.</param>
    /// <param name="g">Green, from 0 to 1.</param>
    /// <param name="b">Blue, from 0 to 1.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    public static Color FromDisplayP3(double r, double g, double b, double alpha) => FromValues(ColorSpaces.FromDisplayP3(r, g, b), alpha);

    /// <summary>Creates an opaque color from the encoded numbers of Rec. 2020, the gamut of television with a high dynamic range.</summary>
    /// <param name="r">Red, from 0 to 1.</param>
    /// <param name="g">Green, from 0 to 1.</param>
    /// <param name="b">Blue, from 0 to 1.</param>
    public static Color FromRec2020(double r, double g, double b) => FromRec2020(r, g, b, 1);

    /// <summary>Creates a color from the encoded numbers of Rec. 2020, the gamut of television with a high dynamic range.</summary>
    /// <param name="r">Red, from 0 to 1.</param>
    /// <param name="g">Green, from 0 to 1.</param>
    /// <param name="b">Blue, from 0 to 1.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    /// <remarks>The curve is the power 2.4 of a reference display, as in CSS, and not the one of a camera.</remarks>
    public static Color FromRec2020(double r, double g, double b, double alpha) => FromValues(ColorSpaces.FromRec2020(r, g, b), alpha);

    /// <summary>Creates an opaque color of sRGB from a hue, a saturation and a lightness.</summary>
    /// <param name="hueDegrees">The hue in degrees: 0 is red, 120 is green, 240 is blue. Every angle is valid.</param>
    /// <param name="saturation">The saturation: 0 is gray, 1 is the strongest color.</param>
    /// <param name="lightness">The lightness: 0 is black, 0.5 has the strongest colors, 1 is white.</param>
    public static Color FromHsl(double hueDegrees, double saturation, double lightness) => FromHsl(hueDegrees, saturation, lightness, 1);

    /// <summary>Creates a color of sRGB from a hue, a saturation and a lightness.</summary>
    /// <param name="hueDegrees">The hue in degrees: 0 is red, 120 is green, 240 is blue. Every angle is valid.</param>
    /// <param name="saturation">The saturation: 0 is gray, 1 is the strongest color.</param>
    /// <param name="lightness">The lightness: 0 is black, 0.5 has the strongest colors, 1 is white.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    public static Color FromHsl(double hueDegrees, double saturation, double lightness, double alpha) => FromValues(ColorSpaces.FromHsl(hueDegrees, saturation, lightness), alpha);

    /// <summary>Creates an opaque color from Oklab, a space where equal steps look equal.</summary>
    /// <param name="lightness">The lightness: 0 is black, 1 is white.</param>
    /// <param name="a">From green, about -0.4, to red, about 0.4.</param>
    /// <param name="b">From blue, about -0.4, to yellow, about 0.4.</param>
    public static Color FromOklab(double lightness, double a, double b) => FromOklab(lightness, a, b, 1);

    /// <summary>Creates a color from Oklab, a space where equal steps look equal.</summary>
    /// <param name="lightness">The lightness: 0 is black, 1 is white.</param>
    /// <param name="a">From green, about -0.4, to red, about 0.4.</param>
    /// <param name="b">From blue, about -0.4, to yellow, about 0.4.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    public static Color FromOklab(double lightness, double a, double b, double alpha) => FromValues(ColorSpaces.FromOklab(lightness, a, b), alpha);

    /// <summary>Creates an opaque color from Oklch, which is Oklab with a hue: the way to choose colors that belong together.</summary>
    /// <param name="lightness">The lightness: 0 is black, 1 is white.</param>
    /// <param name="chroma">The strength of the color: 0 is gray, and sRGB ends at about 0.3.</param>
    /// <param name="hueDegrees">The hue in degrees: about 30 is red, 140 green, 265 blue. Every angle is valid.</param>
    public static Color FromOklch(double lightness, double chroma, double hueDegrees) => FromOklch(lightness, chroma, hueDegrees, 1);

    /// <summary>Creates a color from Oklch, which is Oklab with a hue: the way to choose colors that belong together.</summary>
    /// <param name="lightness">The lightness: 0 is black, 1 is white.</param>
    /// <param name="chroma">The strength of the color: 0 is gray, and sRGB ends at about 0.3.</param>
    /// <param name="hueDegrees">The hue in degrees: about 30 is red, 140 green, 265 blue. Every angle is valid.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    public static Color FromOklch(double lightness, double chroma, double hueDegrees, double alpha) => FromValues(ColorSpaces.FromOklch(lightness, chroma, hueDegrees), alpha);

    /// <summary>Returns this color with another alpha. Its light stays the same.</summary>
    /// <param name="alpha">The alpha: 0 is transparent, 1 is opaque.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Color WithAlpha(double alpha) => new(_values.WithElement(3, (float)alpha));

    /// <summary>Returns the linear light and the alpha as a vector, in the order red, green, blue, alpha.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector4 ToLinear() => _values.AsVector4();

    /// <summary>Returns the linear light multiplied by the alpha, and the alpha, in the order red, green, blue, alpha. Blending needs it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector4 ToPremultiplied() => (_values * A).WithElement(3, A).AsVector4();

    /// <summary>Returns the encoded numbers of sRGB. They are between 0 and 1, except for a color of a wider gamut.</summary>
    public (float Red, float Green, float Blue) ToEncodedSrgb()
    {
        var (r, g, b) = ColorSpaces.ToSrgb(R, G, B);
        return ((float)r, (float)g, (float)b);
    }

    /// <summary>Returns the numbers of Oklab, as <see cref="FromOklab(double, double, double)"/> takes them.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (float Lightness, float A, float B) ToOklab()
    {
        var (lightness, a, b) = ColorSpaces.ToOklab(R, G, B);
        return ((float)lightness, (float)a, (float)b);
    }

    /// <summary>Returns the numbers of Oklch, as <see cref="FromOklch(double, double, double)"/> takes them.</summary>
    /// <returns>The numbers, with a hue from 0 up to, but not including 360. A gray has no hue: its chroma and its hue are 0.</returns>
    public (float Lightness, float Chroma, float HueDegrees) ToOklch()
    {
        var (lightness, a, b) = ColorSpaces.ToOklab(R, G, B);
        var chroma = Math.Sqrt(a * a + b * b);

        // CSS sets this limit. The hue of a smaller chroma is only made of rounding errors.
        if (chroma <= 0.000004)
        {
            return ((float)lightness, 0, 0);
        }
        var hue = (float)double.RadiansToDegrees(Math.Atan2(b, a));
        if (hue < 0)
        {
            hue += 360;
        }

        // An angle just below 0 is rounded to 360.
        return ((float)lightness, (float)chroma, hue == 360 ? 0 : hue);
    }

    /// <summary>Returns the strongest color with the same lightness and hue that fits into a space, for a color that a target cannot show.</summary>
    /// <param name="space">
    /// The space. <see cref="ColorSpace.Linear"/>, <see cref="ColorSpace.Hsl"/> and <see cref="ColorSpace.Hwb"/> give the same as
    /// <see cref="ColorSpace.EncodedSrgb"/>. Those of Lab and Oklab have no limits: any color fits.
    /// </param>
    /// <returns>A color with the same alpha, whose red, green and blue in this space are from 0 to 1. One that fits stays as it is, and so does one that is not finite.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not a value of the enumeration.</exception>
    /// <remarks>
    /// This is what CSS does with a color that is stronger than the display. A renderer cuts off each of the three numbers instead, which is faster, but
    /// also changes the hue. The chroma of <see cref="ColorSpace.Oklch"/> gets smaller until the color is so close to one that fits that nobody sees a
    /// difference. This one is the result. So the hue and the lightness can still change a little.
    /// </remarks>
    public Color FitTo(ColorSpace space)
    {
        ThrowIfNotDefined(space);
        return IsFinite ? ColorFitter.Fit(this, space) : this;
    }

    /// <summary>Splits the color into its linear light and its alpha.</summary>
    /// <param name="r">The linear light of red.</param>
    /// <param name="g">The linear light of green.</param>
    /// <param name="b">The linear light of blue.</param>
    /// <param name="alpha">The alpha.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out float r, out float g, out float b, out float alpha)
    {
        r = R;
        g = G;
        b = B;
        alpha = A;
    }

    /// <summary>Interpolates between two colors in linear light.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line, as far as <c>float</c> goes.</param>
    /// <returns>The color. If the numbers and their difference are finite, it is exact at both ends, and when both colors are equal.</returns>
    /// <remarks>
    /// A color counts as much as its alpha, as if the premultiplied colors were interpolated. So the way from a color to
    /// <see cref="Colors.Transparent"/> only changes the alpha, and does not become darker.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color Lerp(Color from, Color to, double amount)
    {
        // The same formula as in LerpAlpha gives the alpha. If both are equal, as for two opaque colors, the light goes as far as the alpha.
        var color = VectorHelper.Lerp(from._values, to._values, (float)amount);
        float toAlpha = to.A, alpha = color.GetElement(3);
        return from.A == toAlpha || alpha == 0
            ? new(color)
            : new(VectorHelper.Lerp(from._values, to._values, toAlpha * (float)amount / alpha).WithElement(3, alpha));
    }

    /// <summary>Interpolates between two colors in a space of your choice.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line, as far as <c>float</c> goes.</param>
    /// <param name="space">The space in which the way is a straight line.</param>
    /// <returns>The color. If the numbers and their difference are finite, it is exact at both ends, and when both colors are equal.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not a value of the enumeration.</exception>
    /// <remarks>A color counts as much as its alpha, as in <see cref="Lerp(Color, Color, double)"/>, which is much faster than the other spaces.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color Lerp(Color from, Color to, double amount, ColorSpace space)
        => space == ColorSpace.Linear ? Lerp(from, to, amount) : LerpInOtherSpace(from, to, (float)amount, space, HueDirection.Shorter);

    /// <summary>Interpolates between two colors in a space of your choice, with a way around the circle of hues.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line, as far as <c>float</c> goes.</param>
    /// <param name="space">The space in which the way is a straight line.</param>
    /// <param name="hueDirection">The way of the hue. In a space without a hue, it changes nothing.</param>
    /// <returns>The color. If the numbers and their difference are finite, it is exact at both ends.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> or <paramref name="hueDirection"/> is not a value of its enumeration.</exception>
    /// <remarks>
    /// A gray has no hue and takes the one of the other color, as in CSS. <see cref="ColorComponents.Lerp"/> does the same for colors whose numbers are
    /// those of another space.
    /// </remarks>
    public static Color Lerp(Color from, Color to, double amount, ColorSpace space, HueDirection hueDirection)
        => LerpInOtherSpace(from, to, (float)amount, space, hueDirection);

    /// <inheritdoc cref="IEquatable{T}.Equals(T)"/>
    /// <remarks>As for every number in .NET, <c>NaN</c> equals <c>NaN</c> here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Color other) => VectorHelper.EqualsAllOrNaN(_values, other._values);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Color other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(R, G, B, A);

    /// <summary>
    /// Returns the text of this color as CSS writes it: <c>#336699</c> or <c>#33669980</c> if it is exactly a color with 8 bits, otherwise
    /// its linear light, such as <c>color(srgb-linear 0.5 0.25 1.5 / 0.75)</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString() => ToString(this, null);

    /// <summary>Returns the text of this color, with a format for its numbers.</summary>
    /// <param name="format">A format for <see cref="float"/>, such as <c>F2</c>. With a format, the text is always the linear light. Without one, it is as from <see cref="ToString()"/>.</param>
    /// <param name="formatProvider">Ignored: the text is the same in every culture.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString(this, format);

    /// <summary>Writes the text of this color into a span.</summary>
    /// <param name="destination">Where to write the text.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">A format for <see cref="float"/>, such as <c>F2</c>. With a format, the text is always the linear light. Without one, it is as from <see cref="ToString()"/>.</param>
    /// <param name="provider">Ignored: the text is the same in every culture.</param>
    /// <returns><c>false</c> if the span is too short.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => TryFormat(this, destination, out charsWritten, format);

    /// <summary>Reads a color from a text such as <c>#336699</c>.</summary>
    /// <param name="s">
    /// <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, a name of CSS such as <c>CornflowerBlue</c> in small or capital letters, or linear
    /// light such as <c>color(srgb-linear 0.5 0.25 1.5 / 0.75)</c>. Other functions of CSS are not supported.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Color Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a color from a text such as <c>#336699</c>.</summary>
    /// <param name="s">The text, in one of the forms that <see cref="Parse(string)"/> reads.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Color Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Color), "#rrggbb, #rrggbbaa, a name of CSS, or color(srgb-linear r g b / alpha)");
        }
        return result;
    }

    /// <summary>Reads a color from a text such as <c>#336699</c>.</summary>
    /// <param name="s">The text, in one of the forms that <see cref="Parse(string)"/> reads.</param>
    /// <param name="result">The color, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Color result)
    {
        if (ColorText.TryParse(s, out var color))
        {
            result = color;
            return true;
        }
        return ColorText.TryParseLinear(s, out result);
    }

    static Color IParsable<Color>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Color>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Color result) => TryParse(s, out result);

    static Color ISpanParsable<Color>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Color>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Color result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Color value, string? format)
    {
        // Long enough for four numbers without a format. A format such as F2 can write numbers of 40 digits, and more on request.
        Span<char> buffer = stackalloc char[256];
        if (TryFormat(value, buffer, out var charsWritten, format))
        {
            return new string(buffer[..charsWritten]);
        }

        var length = 512;
        while (true)
        {
            var array = new char[length];
            if (TryFormat(value, array, out charsWritten, format))
            {
                return new string(array, 0, charsWritten);
            }
            length *= 2;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Color value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format)
    {
        var color = (ColorRgba8)value;
        return format.IsEmpty && color == value
            ? ColorText.TryFormatHex(color, destination, out charsWritten, isUpper: false)
            : ColorText.TryFormatLinear(value, destination, out charsWritten, format);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Color LerpInOtherSpace(Color from, Color to, float amount, ColorSpace space, HueDirection hueDirection)
    {
        ThrowIfNotDefined(space);
        ColorComponents.ThrowIfNotDefined(hueDirection);

        // The way to the other space and back is not exact.
        var hasHue = ColorSpaces.GetHueIndex(space) >= 0;
        if (amount == 0 || (from == to && !(hasHue && hueDirection == HueDirection.Longer)))
        {
            return from;
        }
        if (amount == 1)
        {
            return to;
        }
        if (space == ColorSpace.Linear)
        {
            return Lerp(from, to, amount);
        }
        if (hasHue)
        {
            // Without any alpha, both colors count the same.
            var hasAlpha = from.A != 0 || to.A != 0;
            var first = ColorComponents.From(hasAlpha ? from : from.WithAlpha(1), space);
            var last = ColorComponents.From(hasAlpha ? to : to.WithAlpha(1), space);
            var color = ColorComponents.Lerp(first, last, amount, space, hueDirection).ToColor();
            return hasAlpha ? color : color.WithAlpha(0);
        }

        var (alpha, weight) = LerpAlpha(from.A, to.A, amount);
        var (x0, y0, z0) = ColorSpaces.FromLinear(space, from.R, from.G, from.B);
        var (x1, y1, z1) = ColorSpaces.FromLinear(space, to.R, to.G, to.B);
        return FromValues(ColorSpaces.ToLinear(space, x0 + (x1 - x0) * weight, y0 + (y1 - y0) * weight, z0 + (z1 - z0) * weight), alpha);
    }

    private static void ThrowIfNotDefined(ColorSpace space)
    {
        if (!ColorSpaces.IsDefined(space))
        {
            throw new ArgumentOutOfRangeException(nameof(space), space, "The space is not a value of the enumeration.");
        }
    }

    private static Color FromValues((double R, double G, double B) values, double alpha) => FromLinear(values.R, values.G, values.B, alpha);

    // The alpha, and how much of the way the light goes: its share in the premultiplied color. Without any alpha, both colors count the same.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (float Alpha, float Weight) LerpAlpha(float from, float to, float amount)
    {
        var alpha = amount < 0.5f ? from + (to - from) * amount : to + (to - from) * (amount - 1);
        return (alpha, alpha == 0 || from == to ? amount : to * amount / alpha);
    }

    /// <summary>Compares the numbers of two colors. <c>NaN</c> is never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Color left, Color right) => Vector128.EqualsAll(left._values, right._values);

    /// <summary>Compares the numbers of two colors.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Color left, Color right) => !(left == right);

    /// <summary>Converts a color of sRGB with 8 bits to linear light. Nothing is lost: the way back gives the same color.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Color(ColorRgba8 value) => new(SrgbKernels.Decode(value.Value));

    /// <summary>Converts to the nearest color of sRGB with 8 bits. Numbers outside of 0 to 1 are clipped, and <c>NaN</c> becomes 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator ColorRgba8(Color value) => new(SrgbKernels.Encode(value._values));
}
