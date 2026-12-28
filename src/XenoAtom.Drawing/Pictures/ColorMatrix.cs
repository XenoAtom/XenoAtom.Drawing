// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing;

/// <summary>
/// Changes the colors of a layer: each new number is a sum of the old red, green, blue and alpha, with a factor for each, and a constant. It is the
/// matrix of <c>feColorMatrix</c> in SVG and of the color filters of Skia.
/// </summary>
/// <remarks>
/// <para>
/// The numbers of a color go from 0 to 1. They are the ones that the frame mixes, and are not multiplied by their alpha: linear light, or the numbers of
/// sRGB if the renderer is told to mix these. The new alpha is limited to 0 to 1, and the new colors only if the target has no numbers outside of them.
/// The factors and the constants can be negative or larger than 1.
/// </para>
/// <para>
/// A pixel without a color has four zeros, so it gets the constants. If the one of the alpha is above 0, the matrix fills what is empty: such a layer
/// goes to the end of the clip around it, and without a clip, it covers everything. So put a clip around it.
/// </para>
/// <para>
/// The color of a pixel with an alpha below 1/255 counts only in proportion to it, where the new alpha comes from the color, and also for the new colors if
/// the matrix fills what is empty. So what nobody could see before, such as the end of a blur, does not become opaque or get an edge.
/// </para>
/// <para>The default value has only zeros, and makes everything transparent.</para>
/// </remarks>
/// <param name="red">The factors of red, green, blue and alpha that give the new red.</param>
/// <param name="green">The same for green.</param>
/// <param name="blue">The same for blue.</param>
/// <param name="alpha">The same for the alpha.</param>
/// <param name="constants">What is added to the new red, green, blue and alpha.</param>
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
public readonly struct ColorMatrix(Vector4 red, Vector4 green, Vector4 blue, Vector4 alpha, Vector4 constants) : IEquatable<ColorMatrix>
{
    /// <summary>How many numbers it has.</summary>
    internal const int Length = 20;

    // The light that the eye sees of red, green and blue.
    private static readonly Vector4 s_luminance = new(0.2126f, 0.7152f, 0.0722f, 0);

    // The same, as the formulas of SVG and CSS round it for the saturation and the hue.
    private static readonly Vector4 s_grayOfSaturation = new(0.213f, 0.715f, 0.072f, 0);

    /// <summary>Creates a matrix from 20 numbers in the order that SVG, CSS and Skia have.</summary>
    /// <param name="values">
    /// Four rows, for the new red, green, blue and alpha. Each one has the factors of red, green, blue and alpha, and then its constant.
    /// </param>
    /// <exception cref="ArgumentException">There are not 20 numbers.</exception>
    public ColorMatrix(ReadOnlySpan<double> values)
        : this(GetRow(values, 0), GetRow(values, 5), GetRow(values, 10), GetRow(values, 15), new((float)values[4], (float)values[9], (float)values[14], (float)values[19]))
    {
    }

    /// <summary>Gets the matrix that changes nothing.</summary>
    public static ColorMatrix Identity => new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, Vector4.Zero);

    /// <summary>
    /// Gets the matrix that replaces the alpha of each pixel by the brightness of its color, and makes it black, as <c>luminanceToAlpha</c> of SVG.
    /// </summary>
    /// <remarks>
    /// The old alpha is lost: the edge of a white shape is as opaque as its inside. For a mask, which multiplies the alpha by the brightness, use
    /// <see cref="LayerOptions.IsLuminanceMask"/>.
    /// </remarks>
    public static ColorMatrix LuminanceToAlpha => new(Vector4.Zero, Vector4.Zero, Vector4.Zero, s_luminance, Vector4.Zero);

    /// <summary>Gets the matrix that makes all colors black and keeps their alpha, as <c>SourceAlpha</c> of SVG.</summary>
    public static ColorMatrix AlphaOnly => new(Vector4.Zero, Vector4.Zero, Vector4.Zero, Vector4.UnitW, Vector4.Zero);

    /// <summary>Gets the factors of red, green, blue and alpha that give the new red.</summary>
    public Vector4 Red { get; } = red;

    /// <summary>Gets the factors of red, green, blue and alpha that give the new green.</summary>
    public Vector4 Green { get; } = green;

    /// <summary>Gets the factors of red, green, blue and alpha that give the new blue.</summary>
    public Vector4 Blue { get; } = blue;

    /// <summary>Gets the factors of red, green, blue and alpha that give the new alpha.</summary>
    public Vector4 Alpha { get; } = alpha;

    /// <summary>Gets what is added to the new red, green, blue and alpha.</summary>
    public Vector4 Constants { get; } = constants;

    /// <summary>Gets whether no number is infinite or <c>NaN</c>.</summary>
    internal bool IsFinite => Vector4.AllWhereAllBitsSet(
        Vector4.IsFinite(Red) & Vector4.IsFinite(Green) & Vector4.IsFinite(Blue) & Vector4.IsFinite(Alpha) & Vector4.IsFinite(Constants));

    /// <summary>Gets whether a pixel without a color gets one.</summary>
    internal bool FillsEmpty => Constants.W >= Paint.MinAlpha;

    /// <summary>Creates a matrix that makes colors stronger or weaker, as <c>saturate()</c> of CSS.</summary>
    /// <param name="amount">0 leaves only grays, 1 changes nothing, and more than 1 makes the colors stronger.</param>
    public static ColorMatrix CreateSaturation(double amount) => CreateMix(s_grayOfSaturation, s_grayOfSaturation, s_grayOfSaturation, (float)amount);

    /// <summary>Creates a matrix that takes the colors away, as <c>grayscale()</c> of CSS.</summary>
    /// <param name="amount">0 changes nothing, and 1 leaves only grays. Less counts as 0, and more as 1.</param>
    /// <remarks>
    /// The grays are the light that the eye sees. The ones of <see cref="CreateSaturation"/> have rounded factors: CSS has both, and they differ by less than one
    /// step of 8 bits.
    /// </remarks>
    public static ColorMatrix CreateGrayscale(double amount) => CreateMix(s_luminance, s_luminance, s_luminance, 1 - GetShare(amount));

    /// <summary>Creates a matrix that gives colors the brown of an old photo, as <c>sepia()</c> of CSS.</summary>
    /// <param name="amount">0 changes nothing, and 1 leaves only browns. Less counts as 0, and more as 1.</param>
    public static ColorMatrix CreateSepia(double amount)
        => CreateMix(new(0.393f, 0.769f, 0.189f, 0), new(0.349f, 0.686f, 0.168f, 0), new(0.272f, 0.534f, 0.131f, 0), 1 - GetShare(amount));

    /// <summary>Creates a matrix that turns the hue of colors, as <c>hue-rotate()</c> of CSS.</summary>
    /// <param name="degrees">The angle in degrees. With 0, 360 and so on, nothing changes. Red becomes a green with 120, and a blue with 240.</param>
    /// <remarks>The new colors are as bright as the old ones, by the factors of <see cref="CreateSaturation"/>, but a strong color can leave the range from 0 to 1.</remarks>
    public static ColorMatrix CreateHueRotationDegrees(double degrees)
    {
        var (sin, cos) = ((float, float))Math.SinCos(double.DegreesToRadians(Math.IEEERemainder(degrees, 360)));
        var matrix = CreateMix(s_grayOfSaturation, s_grayOfSaturation, s_grayOfSaturation, cos);
        return new(matrix.Red + new Vector4(-0.213f, -0.715f, 0.928f, 0) * sin, matrix.Green + new Vector4(0.143f, 0.140f, -0.283f, 0) * sin,
            matrix.Blue + new Vector4(-0.787f, 0.715f, 0.072f, 0) * sin, Vector4.UnitW, Vector4.Zero);
    }

    /// <summary>Creates a matrix that replaces colors by the opposite ones, as <c>invert()</c> of CSS.</summary>
    /// <param name="amount">0 changes nothing, 0.5 makes everything gray, and 1 gives a negative. Less counts as 0, and more as 1.</param>
    public static ColorMatrix CreateInversion(double amount)
    {
        var share = GetShare(amount);
        return CreateLine(1 - 2 * share, share);
    }

    /// <summary>Creates a matrix that moves colors away from the middle gray or closer to it, as <c>contrast()</c> of CSS.</summary>
    /// <param name="factor">0 gives the middle gray, 1 changes nothing, and more than 1 makes light colors lighter and dark ones darker.</param>
    /// <remarks>The middle is 0.5 in the numbers that the frame mixes. In linear light, this is a light gray.</remarks>
    public static ColorMatrix CreateContrast(double factor) => CreateLine((float)factor, 0.5f - 0.5f * (float)factor);

    /// <summary>Creates a matrix that multiplies red, green and blue by a number, as <c>brightness()</c> of CSS.</summary>
    /// <param name="factor">0 gives black, 1 changes nothing, and more than 1 makes the colors brighter.</param>
    public static ColorMatrix CreateBrightness(double factor) => CreateLine((float)factor, 0);

    /// <summary>Creates a matrix that multiplies the alpha by a number, and keeps the colors, as <c>opacity()</c> of CSS.</summary>
    /// <param name="factor">0 gives nothing, and 1 changes nothing. With more than 1, soft edges get harder.</param>
    /// <remarks>For a layer that only fades, <see cref="LayerOptions.Opacity"/> is faster.</remarks>
    public static ColorMatrix CreateOpacity(double factor) => new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, (float)factor * Vector4.UnitW, Vector4.Zero);

    /// <inheritdoc />
    public bool Equals(ColorMatrix other)
        => Red.Equals(other.Red) && Green.Equals(other.Green) && Blue.Equals(other.Blue) && Alpha.Equals(other.Alpha) && Constants.Equals(other.Constants);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ColorMatrix other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Red, Green, Blue, Alpha, Constants);

    /// <summary>Compares two matrices.</summary>
    public static bool operator ==(in ColorMatrix left, in ColorMatrix right) => left.Equals(right);

    /// <summary>Compares two matrices.</summary>
    public static bool operator !=(in ColorMatrix left, in ColorMatrix right) => !left.Equals(right);

    /// <summary>Writes the numbers in the order of the constructor that takes 20 of them.</summary>
    internal void CopyTo(Span<double> values)
    {
        ReadOnlySpan<Vector4> rows = [Red, Green, Blue, Alpha];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = values.Slice(5 * i, 5);
            (row[0], row[1], row[2], row[3], row[4]) = (rows[i].X, rows[i].Y, rows[i].Z, rows[i].W, Constants[i]);
        }
    }

    private static float GetShare(double amount) => (float)Math.Clamp(amount, 0, 1);

    // The colors that three rows give, mixed with the old ones. With a share of 1, only the old ones are left, and this is exactly the identity.
    private static ColorMatrix CreateMix(Vector4 red, Vector4 green, Vector4 blue, float share)
        => new(red * (1 - share) + share * Vector4.UnitX, green * (1 - share) + share * Vector4.UnitY, blue * (1 - share) + share * Vector4.UnitZ, Vector4.UnitW, Vector4.Zero);

    private static ColorMatrix CreateLine(float slope, float start)
        => new(slope * Vector4.UnitX, slope * Vector4.UnitY, slope * Vector4.UnitZ, Vector4.UnitW, new(start, start, start, 0));

    private static Vector4 GetRow(ReadOnlySpan<double> values, int start) => values.Length == Length
        ? new((float)values[start], (float)values[start + 1], (float)values[start + 2], (float)values[start + 3])
        : throw new ArgumentException($"A color matrix has {Length} numbers, but there are {values.Length}.", nameof(values));
}
