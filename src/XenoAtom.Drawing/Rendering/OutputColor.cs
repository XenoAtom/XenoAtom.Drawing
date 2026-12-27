// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>The red, green and blue primaries of a color space, all with D65 white.</summary>
public enum ColorPrimaries : byte
{
    /// <summary>The primaries of the target format: sRGB for Vulkan and sRGB bitmaps, Display P3 for <see cref="BitmapFormat.Rgba8DisplayP3"/>.</summary>
    Automatic = 0,

    /// <summary>The primaries of sRGB and BT.709.</summary>
    Srgb = 1,

    /// <summary>The primaries of Display P3, the wider gamut of modern screens.</summary>
    DisplayP3 = 2,

    /// <summary>The primaries of ITU-R BT.2020, used by HDR displays.</summary>
    Rec2020 = 3,
}

/// <summary>The transfer curve and scaling with which colors are written into a target.</summary>
public enum OutputCurve : byte
{
    /// <summary>The curve of the target format: sRGB for integer and sRGB formats, linear light where 1 is normal white for float formats.</summary>
    Automatic = 0,

    /// <summary>The curve of sRGB. Normal white is 1, and colors outside of 0 to 1 are clipped.</summary>
    Srgb = 1,

    /// <summary>Linear light where 1 is normal screen white. Requires a float target.</summary>
    Linear = 2,

    /// <summary>
    /// Linear light with the primaries of sRGB where 1 is 80 cd/m², as on Windows in HDR mode. Colors are scaled by
    /// <see cref="OutputColor.WhiteLevel"/> divided by 80. Requires a signed float target.
    /// </summary>
    ScRgb = 3,

    /// <summary>
    /// The absolute perceptual quantizer curve of SMPTE ST 2084, where 1 is 10,000 cd/m² and normal white is <see cref="OutputColor.WhiteLevel"/>.
    /// Requires a target with at least 10 bits per channel, without an sRGB format, and a <see cref="RenderOptions.Background"/>.
    /// </summary>
    Pq = 4,

    /// <summary>
    /// The relative hybrid log-gamma curve of ITU-R BT.2100 as in CSS Color HDR, where normal white is at 0.75 and peak white is 3.7743 times as bright.
    /// Requires a target with at least 10 bits per channel, without an sRGB format, and a <see cref="RenderOptions.Background"/>.
    /// </summary>
    Hlg = 5,
}

/// <summary>
/// How colors are converted for the screen in the last step: primaries, transfer curve, normal white level and display headroom.
/// The default value keeps the behavior of the target format with no extra pass.
/// </summary>
public readonly struct OutputColor : IEquatable<OutputColor>
{
    private readonly double? _whiteLevel;
    private readonly double? _headroom;

    /// <summary>Gets the primaries of the target. By default, <see cref="ColorPrimaries.Automatic"/> uses the primaries of the target format.</summary>
    public ColorPrimaries Primaries { get; init; }

    /// <summary>Gets the transfer curve of the target. By default, <see cref="OutputCurve.Automatic"/> uses the curve of the target format.</summary>
    public OutputCurve Curve { get; init; }

    /// <summary>
    /// Gets the luminance of normal white in candelas per square meter, used by <see cref="OutputCurve.ScRgb"/> and <see cref="OutputCurve.Pq"/>.
    /// The default is 203 cd/m², as ITU-R BT.2408 and CSS Color HDR recommend.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or not greater than 0.</exception>
    public double WhiteLevel
    {
        get => _whiteLevel ?? ToneCurve.DefaultWhiteLevel;
        init
        {
            if (!(value > 0 && double.IsFinite(value)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The white level must be a finite number greater than 0.");
            }
            _whiteLevel = value;
        }
    }

    /// <summary>
    /// Gets the brightest white that the screen can show, divided by normal white, or <c>null</c> to apply no headroom limit.
    /// Values brighter than the headroom are clipped for HDR curves and float targets. For <see cref="OutputCurve.Srgb"/>, colors are always clipped at 1.
    /// <see cref="GainMapImage"/> and HDR images with <see cref="Bitmap.PeakLuminance"/> or <see cref="VideoFormat.PeakLuminance"/> adapt to this headroom
    /// (starting from <see cref="GainMapMetadata.BaseHeadroom"/> for gain maps or unbounded for roll-off when unset), capped lower by
    /// <see cref="ImageOptions.MaxHeadroom"/> or <see cref="ImagePattern.MaxHeadroom"/> when set.
    /// Use a separate renderer for each screen with a different headroom so gain-map and roll-off textures are not recomputed on every frame.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or less than 1.</exception>
    public double? Headroom
    {
        get => _headroom;
        init
        {
            if (value is { } headroom && !(headroom >= 1 && double.IsFinite(headroom)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The headroom must be a finite number of at least 1.");
            }
            _headroom = value;
        }
    }

    /// <summary>Gets whether no conversion beyond the target's own format is requested.</summary>
    internal bool IsDefault => Primaries == ColorPrimaries.Automatic && Curve == OutputCurve.Automatic && _headroom is null;

    /// <summary>Gets whether this output produces the same pixels as <paramref name="other"/> for <see cref="RedrawHistory"/>.</summary>
    internal bool HasSameLook(in OutputColor other)
        => Primaries == other.Primaries && Curve == other.Curve
           && (Curve is not (OutputCurve.ScRgb or OutputCurve.Pq) || WhiteLevel.Equals(other.WhiteLevel))
           && Nullable.Equals(EffectiveHeadroom(), other.EffectiveHeadroom());

    private double? EffectiveHeadroom() => GainMapFormula.GetTargetHeadroom(_headroom, Curve);

    /// <summary>Checks that the enumeration values exist.</summary>
    internal void Validate(string paramName)
    {
        if (Primaries > ColorPrimaries.Rec2020)
        {
            throw new ArgumentOutOfRangeException(paramName, Primaries, $"The color primaries {Primaries} do not exist.");
        }
        if (Curve > OutputCurve.Hlg)
        {
            throw new ArgumentOutOfRangeException(paramName, Curve, $"The output curve {Curve} does not exist.");
        }
    }

    /// <inheritdoc />
    public bool Equals(OutputColor other)
        => Primaries == other.Primaries && Curve == other.Curve && WhiteLevel.Equals(other.WhiteLevel) && Nullable.Equals(_headroom, other._headroom);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is OutputColor other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine((int)Primaries, (int)Curve, WhiteLevel, _headroom);

    /// <summary>Compares two output color settings.</summary>
    public static bool operator ==(in OutputColor left, in OutputColor right) => left.Equals(right);

    /// <summary>Compares two output color settings.</summary>
    public static bool operator !=(in OutputColor left, in OutputColor right) => !left.Equals(right);
}
