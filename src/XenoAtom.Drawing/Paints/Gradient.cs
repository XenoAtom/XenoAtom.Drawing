// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing;

/// <summary>
/// Colors that go over into each other: a <see cref="LinearGradient"/>, a <see cref="RadialGradient"/> or a <see cref="SweepGradient"/>.
/// </summary>
/// <remarks>
/// <para>
/// A gradient has no size: it fills everything, and the shape says what of it can be seen. The colors are multiplied by their alpha before they
/// are mixed. So a color that goes over into a transparent one only fades, whatever the light of the transparent one is.
/// </para>
/// <para>
/// The offsets 0 and 1 are the start and the end. Stops can also be before and after them, and <see cref="Spread"/> says what they do there.
/// </para>
/// <para>
/// A gradient without a length, which starts where it ends or whose <see cref="Transform"/> has no inverse, is its last color everywhere.
/// </para>
/// </remarks>
public abstract class Gradient : PaintSource
{
    // More light than any target shows. With the largest float, a number becomes infinite on the way from Oklab to linear light.
    private const float MaxLight = 1e30f;

    private readonly GradientStop[] _stops;
    private readonly Vector4[] _values;
    private readonly bool _isVisible;
    private readonly bool _isOpaque;
    private GradientPieces? _lightPieces;
    private GradientPieces? _encodedPieces;

    private protected Gradient(ReadOnlySpan<GradientStop> stops)
    {
        _stops = new GradientStop[stops.Length];
        _values = new Vector4[stops.Length];
        var (offset, isFinite, maxAlpha, minAlpha) = (double.NegativeInfinity, true, 0f, 1f);
        for (var i = 0; i < stops.Length; i++)
        {
            var stop = stops[i];
            isFinite &= double.IsFinite(stop.Offset) && stop.Color.IsFinite;
            offset = Math.Max(offset, stop.Offset);
            var color = Clamp(stop.Color);
            (maxAlpha, minAlpha) = (Math.Max(maxAlpha, color.A), Math.Min(minAlpha, color.A));
            _stops[i] = new(offset, color);
        }
        _isVisible = isFinite && maxAlpha >= Paint.MinAlpha;
        _isOpaque = stops.Length > 0 && minAlpha >= 1;
        Interpolation = ColorInterpolation.Oklab;

        // An alpha above 1 is as opaque as 1.
        static Color Clamp(Color color)
            => Color.FromLinear(Vector4.Clamp(color.ToLinear(), new(-MaxLight, -MaxLight, -MaxLight, 0), new(MaxLight, MaxLight, MaxLight, 1)));
    }

    /// <summary>
    /// Gets the colors in their order. An offset is at least the one before it. Two colors at the same place are a hard change from the first one to
    /// the second.
    /// </summary>
    public ReadOnlySpan<GradientStop> Stops => _stops;

    /// <summary>
    /// Gets the numbers that are mixed between two colors. By default, it is <see cref="ColorInterpolation.Oklab"/>, whose steps look equal.
    /// </summary>
    /// <remarks>
    /// This has nothing to do with how the finished color is blended. <see cref="ColorInterpolation.EncodedSrgb"/> gives what CSS, SVG and most
    /// programs for drawing show. In <see cref="ColorInterpolation.Linear"/> light, a gradient from black to white is bright very early.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">It is set to something that is not a value of the enumeration.</exception>
    public ColorInterpolation Interpolation
    {
        get;
        init
        {
            if (value is not (ColorInterpolation.Linear or ColorInterpolation.EncodedSrgb or ColorInterpolation.Oklab))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The interpolation is not a value of the enumeration.");
            }
            field = value;
            SetValues();
        }
    }

    /// <summary>
    /// Gets what is before the start and after the end, which are the offsets 0 and 1. By default, and with a value that does not exist, nothing is
    /// repeated: the stops that are there have their colors, and beyond all stops, the first and the last color go on.
    /// </summary>
    /// <remarks>
    /// <see cref="GradientSpread.Repeat"/> and <see cref="GradientSpread.Reflect"/> repeat what is between the offsets 0 and 1, also if the first stop is
    /// after 0 or the last one before 1. A stop before 0 or after 1 only counts through the mix with the next one.
    /// </remarks>
    public GradientSpread Spread
    {
        get;
        init => field = value is GradientSpread.Repeat or GradientSpread.Reflect ? value : GradientSpread.Pad;
    }

    /// <summary>Gets the matrix from the space of the gradient to the one of the shape. By default, both are the same.</summary>
    public Matrix3x2F64 Transform { get; init; } = Matrix3x2F64.Identity;

    /// <summary>Gets the numbers that are mixed for each stop: those of the <see cref="Interpolation"/>, multiplied by the alpha.</summary>
    internal ReadOnlySpan<Vector4> Values => _values;

    /// <summary>The <see cref="Stops"/>. Nobody may change them.</summary>
    internal GradientStop[] StopArray => _stops;

    /// <summary>Gets the colors as the numbers of a target, if a renderer has already computed them. <see cref="GradientPiecesCache"/> does it.</summary>
    /// <param name="isEncoded">Whether the target has the numbers of sRGB, and not linear light.</param>
    internal GradientPieces? GetPieces(bool isEncoded) => Volatile.Read(ref (isEncoded ? ref _encodedPieces : ref _lightPieces));

    /// <summary>Keeps the colors for the next frames. Several threads can draw the same gradient: the first pieces stay, and all of them have the same colors.</summary>
    /// <returns>The ones that the gradient has.</returns>
    internal GradientPieces KeepPieces(bool isEncoded, GradientPieces pieces)
        => Interlocked.CompareExchange(ref (isEncoded ? ref _encodedPieces : ref _lightPieces), pieces, null) ?? pieces;

    /// <inheritdoc />
    internal override bool IsVisible => _isVisible && Transform.IsFinite;

    /// <inheritdoc />
    internal override bool IsOpaque => _isOpaque;

    // Each frame needs them.
    private void SetValues()
    {
        for (var i = 0; i < _stops.Length; i++)
        {
            var color = _stops[i].Color;
            var (x, y, z) = Interpolation switch
            {
                ColorInterpolation.EncodedSrgb => color.ToSrgbF32(),
                ColorInterpolation.Oklab => color.ToOklab(),
                _ => (color.R, color.G, color.B),
            };
            _values[i] = new(new Vector3(x, y, z) * color.A, color.A);
        }
    }
}
