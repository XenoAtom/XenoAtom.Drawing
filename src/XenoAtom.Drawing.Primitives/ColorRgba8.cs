// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A color of sRGB with 8 bits for red, green, blue and alpha: the numbers of <c>#rrggbbaa</c>, and a pixel of most images.</summary>
/// <remarks>
/// <para>
/// This type stores colors. <see cref="Color"/> computes with them, and every method that takes a <see cref="Color"/> takes this one too.
/// </para>
/// <para>
/// In memory, it is four bytes in the order red, green, blue, alpha. The colors are not multiplied by the alpha. The default value is transparent.
/// </para>
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct ColorRgba8 : IEquatable<ColorRgba8>, ISpanFormattable, ISpanParsable<ColorRgba8>
{
    // Red is the lowest byte. .NET only runs where that one is the first in memory.
    internal readonly uint Value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ColorRgba8(uint value) => Value = value;

    /// <summary>Creates an opaque color.</summary>
    /// <param name="r">Red, from 0 to 255.</param>
    /// <param name="g">Green, from 0 to 255.</param>
    /// <param name="b">Blue, from 0 to 255.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColorRgba8(byte r, byte g, byte b)
        : this(r, g, b, 255)
    {
    }

    /// <summary>Creates a color.</summary>
    /// <param name="r">Red, from 0 to 255, not multiplied by the alpha.</param>
    /// <param name="g">Green, from 0 to 255, not multiplied by the alpha.</param>
    /// <param name="b">Blue, from 0 to 255, not multiplied by the alpha.</param>
    /// <param name="alpha">The alpha: 0 is transparent, 255 is opaque.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColorRgba8(byte r, byte g, byte b, byte alpha)
    {
        Value = r | (uint)g << 8 | (uint)b << 16 | (uint)alpha << 24;
    }

    /// <summary>Gets red, from 0 to 255.</summary>
    public byte R
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (byte)Value;
    }

    /// <summary>Gets green, from 0 to 255.</summary>
    public byte G
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (byte)(Value >> 8);
    }

    /// <summary>Gets blue, from 0 to 255.</summary>
    public byte B
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (byte)(Value >> 16);
    }

    /// <summary>Gets the alpha: 0 is transparent, 255 is opaque.</summary>
    public byte A
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (byte)(Value >> 24);
    }

    /// <summary>Returns this color with another alpha.</summary>
    /// <param name="alpha">The alpha: 0 is transparent, 255 is opaque.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColorRgba8 WithAlpha(byte alpha) => new(Value & 0xFFFFFF | (uint)alpha << 24);

    /// <summary>Splits the color into its numbers.</summary>
    /// <param name="r">Red, from 0 to 255.</param>
    /// <param name="g">Green, from 0 to 255.</param>
    /// <param name="b">Blue, from 0 to 255.</param>
    /// <param name="alpha">The alpha, from 0 to 255.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out byte r, out byte g, out byte b, out byte alpha)
    {
        r = R;
        g = G;
        b = B;
        alpha = A;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(ColorRgba8 other) => Value == other.Value;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is ColorRgba8 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => Value.GetHashCode();

    /// <summary>Returns the text of this color: <c>#rrggbb</c>, or <c>#rrggbbaa</c> if it is not opaque. <see cref="Parse(string)"/> reads it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString() => ToString(this, null);

    /// <summary>Returns the text of this color: <c>#rrggbb</c>, or <c>#rrggbbaa</c> if it is not opaque.</summary>
    /// <param name="format"><c>x</c> for small letters, as without a format, or <c>X</c> for capital ones.</param>
    /// <param name="formatProvider">Ignored: the text is the same in every culture.</param>
    /// <exception cref="FormatException">The format is another one.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString(this, format);

    /// <summary>Writes the text of this color into a span: <c>#rrggbb</c>, or <c>#rrggbbaa</c> if it is not opaque.</summary>
    /// <param name="destination">Where to write the text.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format"><c>x</c> for small letters, as without a format, or <c>X</c> for capital ones.</param>
    /// <param name="provider">Ignored: the text is the same in every culture.</param>
    /// <returns><c>false</c> if the span is too short.</returns>
    /// <exception cref="FormatException">The format is another one.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => TryFormat(this, destination, out charsWritten, format);

    /// <summary>Reads a color from a text such as <c>#336699</c>.</summary>
    /// <param name="s"><c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, or a name of CSS such as <c>CornflowerBlue</c> in small or capital letters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static ColorRgba8 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a color from a text such as <c>#336699</c>.</summary>
    /// <param name="s">The text, in one of the forms that <see cref="Parse(string)"/> reads.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static ColorRgba8 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(ColorRgba8), "#rrggbb, #rrggbbaa, or a name of CSS");
        }
        return result;
    }

    /// <summary>Reads a color from a text such as <c>#336699</c>.</summary>
    /// <param name="s">The text, in one of the forms that <see cref="Parse(string)"/> reads.</param>
    /// <param name="result">The color, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out ColorRgba8 result) => ColorText.TryParse(s, out result);

    static ColorRgba8 IParsable<ColorRgba8>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<ColorRgba8>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out ColorRgba8 result) => TryParse(s, out result);

    static ColorRgba8 ISpanParsable<ColorRgba8>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<ColorRgba8>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out ColorRgba8 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(ColorRgba8 value, string? format)
    {
        Span<char> buffer = stackalloc char[9];
        TryFormat(value, buffer, out var charsWritten, format);
        return new string(buffer[..charsWritten]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(ColorRgba8 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format)
    {
        if (format is not ("" or "x" or "X"))
        {
            throw new FormatException($"`{format}` is not a format for a {nameof(ColorRgba8)}. Expected: x or X.");
        }
        return ColorText.TryFormatHex(value, destination, out charsWritten, isUpper: format is "X");
    }

    /// <summary>Compares two colors.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(ColorRgba8 left, ColorRgba8 right) => left.Value == right.Value;

    /// <summary>Compares two colors.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(ColorRgba8 left, ColorRgba8 right) => left.Value != right.Value;
}
