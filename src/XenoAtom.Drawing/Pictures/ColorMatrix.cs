// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing;

/// <summary>Changes the colors of a layer: each new number is a sum of the old red, green and blue, with a factor for each, and a constant.</summary>
/// <remarks>
/// <para>
/// The numbers are the ones that the frame mixes, and are not multiplied by their alpha: linear light, or the numbers of sRGB if the renderer is told
/// to mix these. If the target has no numbers outside of 0 to 1, the result is limited to them.
/// </para>
/// <para>
/// The sum of <see cref="AlphaFactor"/> does not replace the alpha of a pixel, but multiplies it. So a pixel without a color stays empty, whatever the
/// matrix does. The default value has only zeros, and makes everything transparent.
/// </para>
/// </remarks>
/// <param name="red">The factors of red, green and blue and the constant that give the new red.</param>
/// <param name="green">The same for green.</param>
/// <param name="blue">The same for blue.</param>
/// <param name="alphaFactor">The same for what the alpha is multiplied by.</param>
/// <example>
/// A picture without its colors, and a list that is half as bright:
/// <code>
/// using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0) }))
/// {
///     recorder.Draw(picture);
/// }
/// using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateBrightness(0.5) }))
/// {
///     recorder.Draw(list);
/// }
/// </code>
/// </example>
public readonly struct ColorMatrix(Vector4 red, Vector4 green, Vector4 blue, Vector4 alphaFactor) : IEquatable<ColorMatrix>
{
    // The light that the eye sees of red, green and blue.
    private static readonly Vector3 s_luminance = new(0.2126f, 0.7152f, 0.0722f);

    /// <summary>Gets the matrix that changes nothing.</summary>
    public static ColorMatrix Identity => new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW);

    /// <summary>
    /// Gets the matrix that multiplies the alpha of each pixel by its brightness, and makes it black. With it, a layer with
    /// <see cref="BlendMode.DestinationIn"/> is a mask that shows what is below its bright parts.
    /// </summary>
    public static ColorMatrix LuminanceToAlpha => new(Vector4.Zero, Vector4.Zero, Vector4.Zero, new(s_luminance, 0));

    /// <summary>Gets the factors of red, green and blue and the constant that give the new red.</summary>
    public Vector4 Red { get; } = red;

    /// <summary>Gets the factors of red, green and blue and the constant that give the new green.</summary>
    public Vector4 Green { get; } = green;

    /// <summary>Gets the factors of red, green and blue and the constant that give the new blue.</summary>
    public Vector4 Blue { get; } = blue;

    /// <summary>Gets the factors of red, green and blue and the constant that give what the alpha is multiplied by. Less than 0 counts as 0.</summary>
    public Vector4 AlphaFactor { get; } = alphaFactor;

    /// <summary>Gets whether no number is infinite or <c>NaN</c>.</summary>
    internal bool IsFinite => Vector4.AllWhereAllBitsSet(Vector4.IsFinite(Red) & Vector4.IsFinite(Green) & Vector4.IsFinite(Blue) & Vector4.IsFinite(AlphaFactor));

    /// <summary>Creates a matrix that makes colors stronger or weaker.</summary>
    /// <param name="amount">0 leaves only grays, 1 changes nothing, and more than 1 makes the colors stronger.</param>
    public static ColorMatrix CreateSaturation(double amount)
    {
        var share = (float)amount;
        var gray = s_luminance * (1 - share);
        return new(new(gray + share * Vector3.UnitX, 0), new(gray + share * Vector3.UnitY, 0), new(gray + share * Vector3.UnitZ, 0), Vector4.UnitW);
    }

    /// <summary>Creates a matrix that multiplies red, green and blue by a number.</summary>
    /// <param name="factor">0 gives black, 1 changes nothing, and more than 1 makes the colors brighter.</param>
    public static ColorMatrix CreateBrightness(double factor)
    {
        var scale = (float)factor;
        return new(scale * Vector4.UnitX, scale * Vector4.UnitY, scale * Vector4.UnitZ, Vector4.UnitW);
    }

    /// <inheritdoc />
    public bool Equals(ColorMatrix other) => Red.Equals(other.Red) && Green.Equals(other.Green) && Blue.Equals(other.Blue) && AlphaFactor.Equals(other.AlphaFactor);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ColorMatrix other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Red, Green, Blue, AlphaFactor);

    /// <summary>Compares two matrices.</summary>
    public static bool operator ==(ColorMatrix left, ColorMatrix right) => left.Equals(right);

    /// <summary>Compares two matrices.</summary>
    public static bool operator !=(ColorMatrix left, ColorMatrix right) => !left.Equals(right);
}
