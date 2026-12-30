// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>
/// What a glass does with the picture behind it, as <c>backdrop-filter</c> of CSS. <see cref="PictureRecorder.DrawBackdrop(in RoundedRectF64, in Backdrop)"/>
/// draws it.
/// </summary>
/// <remarks>If a number is infinite or <c>NaN</c>, nothing changes. The default value changes nothing either.</remarks>
/// <example>
/// <code>
/// // Frosted glass
/// recorder.DrawBackdrop(card, new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8) });
/// recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6));
/// </code>
/// </example>
public readonly struct Backdrop : IEquatable<Backdrop>
{
    /// <summary>
    /// Gets how soft the picture behind the glass becomes: a sharp edge fades from about this length on one side of it to this length on the other.
    /// This is twice the standard deviation, as in <see cref="Shadow.Blur"/> and <see cref="LayerOptions.Blur"/>, so <c>blur(8px)</c> of CSS is 16.
    /// With 0 or less, it stays sharp.
    /// </summary>
    public double Blur { get; init; }

    /// <summary>
    /// Gets how <see cref="Blur"/> balances speed against exactness, or <c>null</c> to use <see cref="RenderOptions.BlurQuality"/>, which is the default.
    /// A value that does not exist counts as <see cref="Drawing.BlurQuality.Exact"/>.
    /// </summary>
    public BlurQuality? BlurQuality
    {
        get;
        init => field = value?.Normalize();
    }

    /// <summary>Gets how the colors change, after the blur. The default is <c>null</c>, which changes nothing.</summary>
    public ColorMatrix? ColorMatrix { get; init; }

    /// <inheritdoc />
    public bool Equals(Backdrop other)
        => Blur.Equals(other.Blur) && BlurQuality == other.BlurQuality && Nullable.Equals(ColorMatrix, other.ColorMatrix);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Backdrop other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Blur, BlurQuality, ColorMatrix);

    /// <summary>Compares two backdrops.</summary>
    /// <param name="left">The first backdrop.</param>
    /// <param name="right">The second backdrop.</param>
    /// <returns><c>true</c> if all their values are equal.</returns>
    public static bool operator ==(in Backdrop left, in Backdrop right) => left.Equals(right);

    /// <summary>Compares two backdrops.</summary>
    /// <param name="left">The first backdrop.</param>
    /// <param name="right">The second backdrop.</param>
    /// <returns><c>true</c> if a value differs.</returns>
    public static bool operator !=(in Backdrop left, in Backdrop right) => !left.Equals(right);
}
