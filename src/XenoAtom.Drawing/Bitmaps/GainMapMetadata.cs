// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>
/// The numbers that turn one channel of a gain map into a linear-light multiplier, as in ISO/IEC 21496-1.
/// The default value is a neutral channel with unit gain and gamma 1.
/// </summary>
/// <remarks>
/// When evaluated, the log2 exponent <c>weight * logGain</c> is clamped to [-64, 64] and the resulting channel value is clamped to the finite
/// half-precision float range [-65,504, 65,504] so extreme finite inputs never produce <see cref="double.NaN"/> or infinity.
/// </remarks>
public readonly record struct GainMapChannel
{
    private readonly double? _gamma;

    /// <summary>Gets the minimum gain in base-2 logarithm (stops) when the stored map value is 0.</summary>
    public double MinStops { get; init; }

    /// <summary>Gets the maximum gain in base-2 logarithm (stops) when the stored map value is 1. Must be at least <see cref="MinStops"/>.</summary>
    public double MaxStops { get; init; }

    /// <summary>
    /// Gets the encoding gamma of the stored map values. A stored value <c>v</c> in [0, 1] is decoded as <c>v^(1 / Gamma)</c> before interpolating between
    /// <see cref="MinStops"/> and <see cref="MaxStops"/>. The default is 1; must be greater than 0.
    /// </summary>
    public double Gamma
    {
        get => _gamma ?? 1.0;
        init => _gamma = value == 1.0 ? null : value;
    }

    /// <summary>Gets the linear offset added to the base channel before multiplying by the gain.</summary>
    public double BaseOffset { get; init; }

    /// <summary>Gets the linear offset subtracted from the result after multiplying by the gain.</summary>
    public double AlternateOffset { get; init; }
}

/// <summary>
/// How a gain map converts between the base rendition of an image and its alternate rendition, as in ISO/IEC 21496-1.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="BaseHeadroom"/> and <see cref="AlternateHeadroom"/> are linear peak-to-white ratios of at least 1 (1 for SDR, 4 for two stops of HDR).
/// <see cref="GainMapChannel.MinStops"/> and <see cref="GainMapChannel.MaxStops"/> stay in base-2 logarithm (stops), as stored in ISO/IEC 21496-1 and XMP.
/// </para>
/// <para>
/// <see cref="Primaries"/> chooses the linear primaries in which the gain is applied. <see cref="ColorPrimaries.Automatic"/> uses the primaries of
/// <see cref="GainMapImage.Base"/> (Display P3 for <see cref="BitmapFormat.Rgba8DisplayP3"/>, sRGB for other formats). If the base file had another
/// profile such as Adobe RGB, its pixels are converted at decoding, so the gain applies to those converted colors.
/// </para>
/// </remarks>
public readonly struct GainMapMetadata : IEquatable<GainMapMetadata>
{
    private readonly double? _baseHeadroom;
    private readonly double? _alternateHeadroom;

    /// <summary>Gets the gain parameters for the red channel.</summary>
    public GainMapChannel Red { get; init; }

    /// <summary>Gets the gain parameters for the green channel.</summary>
    public GainMapChannel Green { get; init; }

    /// <summary>Gets the gain parameters for the blue channel.</summary>
    public GainMapChannel Blue { get; init; }

    /// <summary>
    /// Gets the linear HDR headroom of the base image (peak luminance divided by normal white, at least 1). The default is 1 (an SDR base).
    /// </summary>
    public double BaseHeadroom
    {
        get => _baseHeadroom ?? 1.0;
        init => _baseHeadroom = value;
    }

    /// <summary>
    /// Gets the linear HDR headroom of the alternate image (peak luminance divided by normal white, at least 1). The default is 1.
    /// When this is less than <see cref="BaseHeadroom"/>, the base is the HDR rendition and the gain weight is negative.
    /// </summary>
    public double AlternateHeadroom
    {
        get => _alternateHeadroom ?? 1.0;
        init => _alternateHeadroom = value;
    }

    /// <summary>
    /// Gets the primaries in which the gain applies. <see cref="ColorPrimaries.Automatic"/> uses the primaries of <see cref="GainMapImage.Base"/>.
    /// </summary>
    public ColorPrimaries Primaries { get; init; }

    /// <inheritdoc />
    public bool Equals(GainMapMetadata other)
        => Red.Equals(other.Red)
           && Green.Equals(other.Green)
           && Blue.Equals(other.Blue)
           && BaseHeadroom.Equals(other.BaseHeadroom)
           && AlternateHeadroom.Equals(other.AlternateHeadroom)
           && Primaries == other.Primaries;

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is GainMapMetadata other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Red, Green, Blue, BaseHeadroom, AlternateHeadroom, (int)Primaries);

    /// <summary>Compares two gain map metadata values.</summary>
    public static bool operator ==(in GainMapMetadata left, in GainMapMetadata right) => left.Equals(right);

    /// <summary>Compares two gain map metadata values.</summary>
    public static bool operator !=(in GainMapMetadata left, in GainMapMetadata right) => !left.Equals(right);
}
