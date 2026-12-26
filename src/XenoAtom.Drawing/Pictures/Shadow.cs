// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>
/// The shadow of a rectangle with round corners, as <c>box-shadow</c> of CSS. <see cref="PictureRecorder.DrawShadow(in RoundedRectF64, in Shadow)"/>
/// draws it.
/// </summary>
/// <remarks>
/// All lengths are in the space of the shape. If one of them is infinite or <c>NaN</c>, nothing is drawn. The default value has a transparent color,
/// and draws nothing.
/// </remarks>
/// <example>
/// <code>
/// // A card that floats
/// recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25), Offset = new SizeF64(0, 4), Blur = 16 });
/// recorder.FillRoundedRect(card, Colors.White);
///
/// // A field that is pressed in
/// recorder.FillRoundedRect(field, Colors.White);
/// recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3), Offset = new SizeF64(0, 1), Blur = 4, IsInner = true });
/// </code>
/// </example>
public readonly struct Shadow : IEquatable<Shadow>
{
    /// <summary>Gets the color. Its alpha is the one in the middle of a large shadow.</summary>
    public Color Color { get; init; }

    /// <summary>Gets by how much the shadow is moved.</summary>
    public SizeF64 Offset { get; init; }

    /// <summary>
    /// Gets how soft the edge is: the color fades from about this length inside of the edge to this length outside. As in CSS, this is twice the
    /// standard deviation of the blur. With 0 or less, the edge is sharp.
    /// </summary>
    public double Blur { get; init; }

    /// <summary>
    /// Gets by how much the shadow is larger than the shape on each side, before it is blurred. A negative number makes it smaller. If
    /// <see cref="IsInner"/> is set, a positive number makes the shadow wider too.
    /// </summary>
    /// <remarks>
    /// The radii of round corners change with it, and sharp corners stay sharp. A radius that is smaller than a positive spread grows by less than the
    /// spread, so that a corner that is almost sharp has a shadow that is almost sharp. This is the rule of <c>box-shadow</c> in CSS.
    /// </remarks>
    public double Spread { get; init; }

    /// <summary>Gets whether the shadow falls into the shape, as if it was a hole. It is then only drawn in the shape, and not around it.</summary>
    public bool IsInner { get; init; }

    /// <inheritdoc />
    public bool Equals(Shadow other)
        => Color.Equals(other.Color) && Offset.Equals(other.Offset) && Blur.Equals(other.Blur) && Spread.Equals(other.Spread) && IsInner == other.IsInner;

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Shadow other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Color, Offset, Blur, Spread, IsInner);

    /// <summary>Compares two shadows.</summary>
    /// <param name="left">The first shadow.</param>
    /// <param name="right">The second shadow.</param>
    /// <returns><c>true</c> if all their values are equal.</returns>
    public static bool operator ==(in Shadow left, in Shadow right) => left.Equals(right);

    /// <summary>Compares two shadows.</summary>
    /// <param name="left">The first shadow.</param>
    /// <param name="right">The second shadow.</param>
    /// <returns><c>true</c> if a value differs.</returns>
    public static bool operator !=(in Shadow left, in Shadow right) => !left.Equals(right);
}
