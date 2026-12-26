// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>
/// What fills a shape or a stroke: a color, or a <see cref="PaintSource"/> such as a gradient. A <see cref="Drawing.Color"/>, a
/// <see cref="ColorRgba8"/> and a source convert to it.
/// </summary>
/// <remarks>
/// A paint is a small value: pass it as it is. It only refers to its source, which never changes, so keep a gradient that is used again.
/// <c>default</c> is transparent, and draws nothing.
/// </remarks>
/// <example>
/// <code>
/// recorder.FillRect(card, Colors.SteelBlue);
/// recorder.FillRect(card, Colors.Black.WithAlpha(0.2));
/// recorder.FillRect(card, new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));
/// </code>
/// </example>
[DebuggerDisplay("{Source ?? (object)Color}")]
public readonly struct Paint : IEquatable<Paint>
{
    /// <summary>The smallest alpha that counts, 2^-126. A GPU can take a smaller number as 0, or get infinity when it divides by it.</summary>
    internal const float MinAlpha = 1.17549435e-38f;

    // Not a Color: it is aligned like a vector, and the paint would have 32 bytes instead of 24.
    private readonly Vector4 _color;

    /// <summary>Creates a paint with one color.</summary>
    /// <param name="color">
    /// The color. Its alpha counts from 0 to 1. If one of its numbers is infinite or <c>NaN</c>, nothing is drawn.
    /// </param>
    public Paint(Color color) => _color = color.ToLinear();

    /// <summary>Creates a paint with the colors of a source.</summary>
    /// <param name="source">The source, such as a gradient.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    public Paint(PaintSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Source = source;
        _color = Vector4.One;
    }

    private Paint(Vector4 color, PaintSource? source)
    {
        _color = color;
        Source = source;
    }

    /// <summary>Gets the color. With a <see cref="Source"/>, it is white, and its alpha is the opacity.</summary>
    public Color Color => Color.FromLinear(_color);

    /// <summary>Gets what has the colors, or <c>null</c> if the paint is one color.</summary>
    public PaintSource? Source { get; }

    /// <summary>Gets whether the paint leaves a mark. A transparent color, or one that is not finite, does not.</summary>
    internal bool IsVisible
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _color.W >= MinAlpha && Color.IsFinite && (Source is null || Source.IsVisible);
    }

    /// <summary>Returns the same paint, with its alpha multiplied. Two calls with 0.5 give 0.25.</summary>
    /// <param name="opacity">What to multiply the alpha with, from 0 to 1. With <c>NaN</c>, nothing is drawn.</param>
    /// <returns>The paint.</returns>
    public Paint MultiplyOpacity(double opacity) => new(_color with { W = _color.W * (float)opacity }, Source);

    /// <summary>Returns whether another paint has the same color and refers to the same source.</summary>
    /// <param name="other">The other paint.</param>
    /// <returns><c>true</c> if they are equal.</returns>
    public bool Equals(Paint other) => Color.Equals(other.Color) && ReferenceEquals(Source, other.Source);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Paint other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Color, Source);

    /// <summary>Returns whether two paints have the same color and refer to the same source.</summary>
    /// <param name="left">The first paint.</param>
    /// <param name="right">The second paint.</param>
    /// <returns><c>true</c> if they are equal.</returns>
    public static bool operator ==(Paint left, Paint right) => left.Equals(right);

    /// <summary>Returns whether two paints differ in their color or refer to different sources.</summary>
    /// <param name="left">The first paint.</param>
    /// <param name="right">The second paint.</param>
    /// <returns><c>true</c> if they are not equal.</returns>
    public static bool operator !=(Paint left, Paint right) => !left.Equals(right);

    /// <summary>Makes a paint with one color.</summary>
    /// <param name="color">The color.</param>
    public static implicit operator Paint(Color color) => new(color);

    /// <summary>Makes a paint with one color.</summary>
    /// <param name="color">The color.</param>
    public static implicit operator Paint(ColorRgba8 color) => new(color);

    /// <summary>Makes a paint with the colors of a source.</summary>
    /// <param name="source">The source, such as a gradient.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    public static implicit operator Paint(PaintSource source) => new(source);
}
