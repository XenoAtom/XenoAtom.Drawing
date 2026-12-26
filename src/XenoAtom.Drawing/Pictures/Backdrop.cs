// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// What a glass does with the picture behind it, as <c>backdrop-filter</c> of CSS. <see cref="PictureRecorder.DrawBackdrop(in RoundedRectF64, in Backdrop)"/>
/// draws it.
/// </summary>
/// <remarks>If a number is infinite or <c>NaN</c>, nothing changes. The default value changes nothing either.</remarks>
/// <example>
/// <code>
/// // Frosted glass
/// recorder.DrawBackdrop(card, new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8f) });
/// recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6f));
/// </code>
/// </example>
public readonly struct Backdrop
{
    /// <summary>
    /// Gets how soft the picture behind the glass becomes: a sharp edge fades from about this length on one side of it to this length on the other.
    /// This is twice the standard deviation, as in <see cref="Shadow.Blur"/> and <see cref="LayerOptions.Blur"/>, so <c>blur(8px)</c> of CSS is 16.
    /// With 0 or less, it stays sharp.
    /// </summary>
    public double Blur { get; init; }

    /// <summary>Gets how the colors change, after the blur. The default is <c>null</c>, which changes nothing.</summary>
    public ColorMatrix? ColorMatrix { get; init; }
}
