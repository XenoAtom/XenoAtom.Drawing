// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// Colors that go over into each other: a <see cref="LinearGradient"/>, a <see cref="RadialGradient"/> or a <see cref="SweepGradient"/>.
/// </summary>
/// <remarks>
/// <para>
/// A gradient has no size: it fills everything, and the shape says what of it can be seen. The colors are multiplied by their alpha before they
/// are mixed. So a color that goes over into a transparent one only fades, whatever the light of the transparent one is. Only a hue is never multiplied: in a
/// space with one, it turns to the one of the transparent color. SVG mixes the colors in another way: see <see cref="IsAlphaSeparate"/>.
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
    internal const float MaxLight = 1e30f;

    private readonly GradientStop[] _stops;
    private readonly bool _isVisible;
    private readonly bool _isOpaque;
    private readonly byte _gamut;
    private GradientPieces? _lightPieces;
    private GradientPieces? _encodedPieces;
    private GradientPieces? _displayP3Pieces;

    private protected Gradient(ReadOnlySpan<GradientStop> stops)
    {
        _stops = new GradientStop[stops.Length];
        var (offset, isFinite, maxAlpha, minAlpha) = (double.NegativeInfinity, true, 0f, 1f);
        for (var i = 0; i < stops.Length; i++)
        {
            var stop = stops[i];
            isFinite &= double.IsFinite(stop.Offset) && stop.Color.IsFinite && stop.Components is null or { IsFinite: true };
            offset = Math.Max(offset, stop.Offset);
            var color = Clamp(stop.Color);
            (maxAlpha, minAlpha) = (Math.Max(maxAlpha, color.A), Math.Min(minAlpha, color.A));
            double? middle = null;
            if (i + 1 < stops.Length && stop.MiddleOffset is { } value)
            {
                isFinite &= double.IsFinite(value);
                middle = Math.Max(offset, value);
            }
            _stops[i] = (stop.Components is null ? new(offset, color) : stop with { Offset = offset }) with { MiddleOffset = middle };
            offset = middle ?? offset;
        }
        _isVisible = isFinite && maxAlpha >= Paint.MinAlpha;
        _isOpaque = stops.Length > 0 && minAlpha >= 1;
    }

    /// <summary>
    /// Gets the colors in their order. An offset is at least the one before it, and so is a <see cref="GradientStop.MiddleOffset"/>. Two colors at the same place
    /// are a hard change from the first one to the second.
    /// </summary>
    public ReadOnlySpan<GradientStop> Stops => _stops;

    /// <summary>The foreground for a color glyph that takes one color from its paint.</summary>
    internal Color FirstColor => BoundedGamut is { } gamut ? _stops[0].Color.FitTo(gamut) : _stops[0].Color;

    /// <summary>
    /// Gets the numbers that are mixed between two colors. By default, it is <see cref="ColorSpace.Oklab"/>, whose steps look equal.
    /// </summary>
    /// <remarks>
    /// This has nothing to do with how the finished color is blended. <see cref="ColorSpace.EncodedSrgb"/> gives what CSS, SVG and most
    /// programs for drawing show. In <see cref="ColorSpace.Linear"/> light, a gradient from black to white is bright very early. In a space with a hue, the way
    /// goes around the circle of all hues: see <see cref="HueDirection"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">It is set to something that is not a value of the enumeration.</exception>
    public ColorSpace Interpolation
    {
        get;
        init
        {
            if (!ColorSpaces.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The interpolation is not a value of the enumeration.");
            }
            field = value;
        }
    } = ColorSpace.Oklab;

    /// <summary>
    /// Gets the space whose colors the gradient can use. By default it is <see langword="null"/> and the gradient keeps every color.
    /// </summary>
    /// <remarks>
    /// The colors are fitted with <see cref="Color.FitTo"/> after interpolation. Even when both stops fit, the colors between them can be outside
    /// the gamut. A space without limits, such as <see cref="ColorSpace.Oklab"/>, leaves them unchanged. This option does not change the stops.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The space is not a value of the enumeration.</exception>
    public ColorSpace? Gamut
    {
        get => _gamut == 0 ? null : (ColorSpace)(_gamut - 1);
        init
        {
            if (value is { } space)
            {
                if (!ColorSpaces.IsDefined(space))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The gamut is not a value of the enumeration.");
                }
                _gamut = (byte)((int)space + 1);
            }
        }
    }

    /// <summary>The gamut to fit to, or null for a space without limits.</summary>
    internal ColorSpace? BoundedGamut => Gamut is ColorSpace.Oklab or ColorSpace.Oklch or ColorSpace.Lab or ColorSpace.Lch ? null : Gamut;

    /// <summary>Gets the way of the hue from one color to the next. By default, it is the shorter one. In a space without a hue, it changes nothing.</summary>
    /// <remarks>
    /// A gray has no hue, so it takes the one of the other color. If the hue of a gray counts, create its stop with <see cref="GradientStop.Components"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">It is set to something that is not a value of the enumeration.</exception>
    public HueDirection HueDirection
    {
        get;
        init
        {
            ColorComponents.ThrowIfNotDefined(value);
            field = value;
        }
    }

    /// <summary>
    /// Gets whether the numbers of a color and its alpha are mixed each for themselves, as SVG and the canvas of HTML do it. By default, a color counts as much
    /// as its alpha, as in CSS.
    /// </summary>
    /// <remarks>
    /// From red to a transparent blue, the middle is a half transparent violet then, and not a half transparent red. From white to
    /// <see cref="Colors.Transparent"/>, which is black, it is a gray.
    /// </remarks>
    public bool IsAlphaSeparate { get; init; }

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

    /// <summary>Gets the numbers of a stop in the <see cref="Interpolation"/>. Its alpha can still be outside of 0 to 1.</summary>
    /// <param name="index">The index of the stop.</param>
    /// <param name="isRounded">Whether they were converted, and are not the ones that somebody has written.</param>
    internal ColorComponents GetComponents(int index, out bool isRounded)
    {
        ref readonly var stop = ref _stops[index];
        var color = Clamp(stop.Color);
        if (stop.Components is not { } components || color.WithAlpha(stop.Color.A) != stop.Color)
        {
            isRounded = true;
            return ColorComponents.From(color, Interpolation);
        }
        isRounded = components.Space != Interpolation;
        return components.ConvertTo(Interpolation);
    }

    /// <summary>Gets what the way between two colors depends on, beside the <see cref="Stops"/>.</summary>
    internal int WayKey => (int)Interpolation | (int)HueDirection << 8 | (IsAlphaSeparate ? 1 << 16 : 0) | _gamut << 17;

    /// <summary>The <see cref="Stops"/>. Nobody may change them.</summary>
    internal GradientStop[] StopArray => _stops;

    /// <summary>Gets the colors as the numbers of a target, if a renderer has already computed them. <see cref="GradientPiecesCache"/> does it.</summary>
    /// <param name="blendSpace">What the target mixes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal GradientPieces? GetPieces(BlendSpace blendSpace) => Volatile.Read(ref GetPiecesField(blendSpace));

    /// <summary>Keeps the colors for the next frames. Several threads can draw the same gradient: the first pieces stay, and all of them have the same colors.</summary>
    /// <returns>The ones that the gradient has.</returns>
    internal GradientPieces KeepPieces(BlendSpace blendSpace, GradientPieces pieces)
        => Interlocked.CompareExchange(ref GetPiecesField(blendSpace), pieces, null) ?? pieces;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref GradientPieces? GetPiecesField(BlendSpace blendSpace)
    {
        if (blendSpace == BlendSpace.Linear)
        {
            return ref _lightPieces;
        }
        return ref blendSpace == BlendSpace.EncodedSrgb ? ref _encodedPieces : ref _displayP3Pieces;
    }

    /// <inheritdoc />
    internal override bool IsVisible => _isVisible && Transform.IsFinite;

    /// <inheritdoc />
    internal override bool IsOpaque => _isOpaque;

    // An alpha above 1 is as opaque as 1.
    private static Color Clamp(Color color)
        => Color.FromLinear(Vector4.Clamp(color.ToLinear(), new(-MaxLight, -MaxLight, -MaxLight, 0), new(MaxLight, MaxLight, MaxLight, 1)));
}
