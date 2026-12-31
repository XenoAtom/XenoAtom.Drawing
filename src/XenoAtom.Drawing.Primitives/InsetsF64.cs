// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Four distances from the edges of a rectangle, such as a margin, a padding or the width of a border.</summary>
/// <remarks>
/// <see cref="RectF64.Deflate(InsetsF64)"/> takes them away from a rectangle, <see cref="RectF64.Inflate(InsetsF64)"/> adds them. In memory, they are
/// in the order left, top, right, bottom, without a gap.
/// </remarks>
[DebuggerDisplay("Left = {Left}, Top = {Top}, Right = {Right}, Bottom = {Bottom}")]
public readonly struct InsetsF64 : IEquatable<InsetsF64>, ISpanFormattable, ISpanParsable<InsetsF64>
{
    // As the edges of RectF64, to which they are added.
    internal readonly Vector128<double> TopLeftVector;
    internal readonly Vector128<double> BottomRightVector;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private InsetsF64(Vector128<double> topLeft, Vector128<double> bottomRight)
    {
        TopLeftVector = topLeft;
        BottomRightVector = bottomRight;
    }

    /// <summary>Creates the same distance for all edges.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public InsetsF64(double all)
    {
        TopLeftVector = Vector128.Create(all);
        BottomRightVector = Vector128.Create(all);
    }

    /// <summary>Creates one distance for the left and the right edge, and one for the top and the bottom edge.</summary>
    /// <param name="horizontal">The distance from the left edge, and also from the right one.</param>
    /// <param name="vertical">The distance from the top edge, and also from the bottom one.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public InsetsF64(double horizontal, double vertical)
    {
        TopLeftVector = Vector128.Create(horizontal, vertical);
        BottomRightVector = TopLeftVector;
    }

    /// <summary>Creates a distance for each edge.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public InsetsF64(double left, double top, double right, double bottom)
    {
        TopLeftVector = Vector128.Create(left, top);
        BottomRightVector = Vector128.Create(right, bottom);
    }

    /// <summary>Gets the value without any distance.</summary>
    public static InsetsF64 Zero => default;

    /// <summary>Gets the distance from the left edge.</summary>
    public double Left
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TopLeftVector.ToScalar();
    }

    /// <summary>Gets the distance from the top edge.</summary>
    public double Top
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TopLeftVector.GetElement(1);
    }

    /// <summary>Gets the distance from the right edge.</summary>
    public double Right
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => BottomRightVector.ToScalar();
    }

    /// <summary>Gets the distance from the bottom edge.</summary>
    public double Bottom
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => BottomRightVector.GetElement(1);
    }

    /// <summary>Gets what the insets take from a size: left and right together, top and bottom together.</summary>
    public SizeF64 Size
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(TopLeftVector + BottomRightVector);
    }

    /// <summary>Gets whether all four distances are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector128.EqualsAll((TopLeftVector - TopLeftVector) + (BottomRightVector - BottomRightVector), Vector128<double>.Zero);
    }

    /// <summary>Gets all four distances at once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out double left, out double top, out double right, out double bottom) => (left, top, right, bottom) = (Left, Top, Right, Bottom);

    /// <summary>Interpolates between two values, each distance in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The value. If the numbers and their difference are finite, it is exact at both ends, and when both values are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static InsetsF64 Lerp(InsetsF64 from, InsetsF64 to, double amount)
        => new(VectorHelper.Lerp(from.TopLeftVector, to.TopLeftVector, amount), VectorHelper.Lerp(from.BottomRightVector, to.BottomRightVector, amount));

    /// <summary>Compares the four distances with those of another value.</summary>
    /// <remarks>As for every number in .NET, a distance of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(InsetsF64 other) => VectorHelper.EqualsAllOrNaN(TopLeftVector, other.TopLeftVector) && VectorHelper.EqualsAllOrNaN(BottomRightVector, other.BottomRightVector);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is InsetsF64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);

    /// <summary>
    /// Returns the text of this value, such as <c>8, 4, 8, 4.5</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString() => ToString(this, null);

    /// <summary>Returns the text of this value, with a format for its numbers.</summary>
    /// <param name="format">A format for <see cref="double"/>, such as <c>F2</c>.</param>
    /// <param name="formatProvider">Ignored: the text is the same in every culture.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString(this, format);

    /// <summary>Writes the text of this value into a span.</summary>
    /// <param name="destination">Where to write the text.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">A format for <see cref="double"/>, such as <c>F2</c>.</param>
    /// <param name="provider">Ignored: the text is the same in every culture.</param>
    /// <returns><c>false</c> if the span is too short.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => TryFormat(this, destination, out charsWritten, format);

    /// <summary>Reads a value from a text such as <c>8, 4, 8, 4.5</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static InsetsF64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>8, 4, 8, 4.5</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static InsetsF64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(InsetsF64), "left, top, right, bottom");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>8, 4, 8, 4.5</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out InsetsF64 result)
    {
        Span<double> values = stackalloc double[4];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1], values[2], values[3]) : default;
        return success;
    }

    static InsetsF64 IParsable<InsetsF64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<InsetsF64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out InsetsF64 result) => TryParse(s, out result);

    static InsetsF64 ISpanParsable<InsetsF64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<InsetsF64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out InsetsF64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(InsetsF64 value, string? format) => ValueText.Format([value.Left, value.Top, value.Right, value.Bottom], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(InsetsF64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Left, value.Top, value.Right, value.Bottom], destination, out charsWritten, format);

    /// <summary>Compares two values. Distances of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(InsetsF64 left, InsetsF64 right) => VectorHelper.IsAllTrue(Vector128.Equals(left.TopLeftVector, right.TopLeftVector) & Vector128.Equals(left.BottomRightVector, right.BottomRightVector));

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(InsetsF64 left, InsetsF64 right) => !(left == right);

    /// <summary>Adds two values, such as a border and a padding.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static InsetsF64 operator +(InsetsF64 left, InsetsF64 right) => new(left.TopLeftVector + right.TopLeftVector, left.BottomRightVector + right.BottomRightVector);

    /// <summary>Subtracts a value from another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static InsetsF64 operator -(InsetsF64 left, InsetsF64 right) => new(left.TopLeftVector - right.TopLeftVector, left.BottomRightVector - right.BottomRightVector);

    /// <summary>Scales all distances.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static InsetsF64 operator *(InsetsF64 left, double right) => new(left.TopLeftVector * right, left.BottomRightVector * right);
}
