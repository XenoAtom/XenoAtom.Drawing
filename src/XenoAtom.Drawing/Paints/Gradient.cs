// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing;

/// <summary>Colors that go over into each other. A <see cref="LinearGradient"/> is one.</summary>
/// <remarks>
/// <para>
/// A gradient has no size: it fills everything, and the shape says what of it can be seen. The colors are multiplied by their alpha before they
/// are mixed. So a color that goes over into a transparent one only fades, whatever the light of the transparent one is.
/// </para>
/// <para>
/// A gradient without a length, which starts where it ends or whose <see cref="Transform"/> has no inverse, is its last color everywhere.
/// </para>
/// </remarks>
public abstract class Gradient : PaintSource
{
    // More light than any target shows. With the largest float, a number becomes infinite on the way from Oklab to linear light.
    private const float MaxLight = 1e30f;

    private protected Gradient(Color startColor, Color endColor)
    {
        (StartColor, EndColor) = (Clamp(startColor), Clamp(endColor));
        AreColorsFinite = startColor.IsFinite && endColor.IsFinite;
        Interpolation = ColorInterpolation.Oklab;

        // An alpha above 1 is as opaque as 1.
        static Color Clamp(Color color)
            => Color.FromLinear(Vector4.Clamp(color.ToLinear(), new(-MaxLight, -MaxLight, -MaxLight, 0), new(MaxLight, MaxLight, MaxLight, 1)));
    }

    /// <summary>
    /// Gets the numbers that are mixed between two colors. By default, it is <see cref="ColorInterpolation.Oklab"/>, whose steps look equal.
    /// </summary>
    /// <remarks>
    /// This has nothing to do with how the finished color is blended. <see cref="ColorInterpolation.Srgb"/> gives what CSS, SVG and most
    /// programs for drawing show. In <see cref="ColorInterpolation.Linear"/> light, a gradient from black to white is bright very early.
    /// </remarks>
    public ColorInterpolation Interpolation
    {
        get;
        init
        {
            field = value;
            SetValues();
        }
    }

    /// <summary>
    /// Gets what is before the first color and after the last one. By default, these two go on, and so they do with a value that does not exist.
    /// </summary>
    public GradientSpread Spread
    {
        get;
        init => field = value is GradientSpread.Repeat or GradientSpread.Reflect ? value : GradientSpread.Pad;
    }

    /// <summary>Gets the matrix from the space of the gradient to the one of the shape. By default, both are the same.</summary>
    public Matrix3x2F64 Transform { get; init; } = Matrix3x2F64.Identity;

    /// <summary>Gets the color at the start, with an alpha from 0 to 1.</summary>
    internal Color StartColor { get; }

    /// <summary>Gets the color at the end, with an alpha from 0 to 1.</summary>
    internal Color EndColor { get; }

    /// <summary>Gets the numbers that are mixed for the start: those of the <see cref="Interpolation"/>, multiplied by the alpha.</summary>
    internal Vector4 StartValues { get; private set; }

    /// <summary>Gets the numbers for the end.</summary>
    internal Vector4 EndValues { get; private set; }

    /// <inheritdoc />
    internal override bool IsVisible => AreColorsFinite && Transform.IsFinite && Math.Max(StartColor.A, EndColor.A) >= Paint.MinAlpha;

    /// <inheritdoc />
    internal override bool IsOpaque => StartColor.A >= 1 && EndColor.A >= 1;

    private bool AreColorsFinite { get; }

    // Each frame needs them.
    private void SetValues()
    {
        (StartValues, EndValues) = (GetValues(StartColor), GetValues(EndColor));

        Vector4 GetValues(Color color)
        {
            var (x, y, z) = Interpolation switch
            {
                ColorInterpolation.Srgb => color.ToSrgbF32(),
                ColorInterpolation.Oklab => color.ToOklab(),
                _ => (color.R, color.G, color.B),
            };
            return new(new Vector3(x, y, z) * color.A, color.A);
        }
    }
}
