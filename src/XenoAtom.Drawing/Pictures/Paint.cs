// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>What fills a shape or a stroke. A <see cref="Color"/> or a <see cref="ColorRgba8"/> converts to it.</summary>
/// <remarks>A paint is a small value: pass it as it is. <c>default</c> is transparent, and draws nothing.</remarks>
/// <example>
/// <code>
/// recorder.FillRect(card, Colors.SteelBlue);
/// recorder.FillRect(card, Colors.Black.WithAlpha(0.2f));
/// </code>
/// </example>
[DebuggerDisplay("{Color}")]
public readonly struct Paint : IEquatable<Paint>
{
    /// <summary>Creates a paint with one color.</summary>
    /// <param name="color">
    /// The color. Its alpha counts from 0 to 1. If one of its numbers is infinite or <c>NaN</c>, nothing is drawn.
    /// </param>
    public Paint(Color color) => Color = color;

    /// <summary>Gets the color.</summary>
    public Color Color { get; }

    /// <summary>Gets whether the paint leaves a mark. A transparent color, or one that is not finite, does not.</summary>
    internal bool IsVisible => Color.A > 0 && Color.IsFinite;

    /// <inheritdoc />
    public bool Equals(Paint other) => Color.Equals(other.Color);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Paint other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Color.GetHashCode();

    /// <summary>Returns whether two paints have the same color.</summary>
    /// <param name="left">The first paint.</param>
    /// <param name="right">The second paint.</param>
    /// <returns><c>true</c> if they are equal.</returns>
    public static bool operator ==(Paint left, Paint right) => left.Equals(right);

    /// <summary>Returns whether two paints have different colors.</summary>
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
}
