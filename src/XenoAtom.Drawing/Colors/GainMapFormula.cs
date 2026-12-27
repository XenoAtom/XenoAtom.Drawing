// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// Gain map evaluation (ISO/IEC 21496-1 Clause 6.4) and HDR highlight roll-off in linear Rec. 2020.
/// </summary>
internal static class GainMapFormula
{
    /// <summary>
    /// Computes the effective headroom for a gain map. Without an output headroom, the base rendition is shown (1).
    /// <paramref name="maxHeadroom"/> only lowers the effective headroom.
    /// </summary>
    public static double GetEffectiveGainMapHeadroom(double? outputHeadroom, double? maxHeadroom)
        => Math.Min(outputHeadroom ?? 1.0, maxHeadroom ?? double.PositiveInfinity);

    /// <summary>
    /// Computes the effective headroom for PQ/HLG highlight roll-off. Without either value, returns positive infinity (no roll-off).
    /// <paramref name="maxHeadroom"/> only lowers the effective headroom.
    /// </summary>
    public static double GetEffectiveRollOffHeadroom(double? outputHeadroom, double? maxHeadroom)
        => Math.Min(outputHeadroom ?? double.PositiveInfinity, maxHeadroom ?? double.PositiveInfinity);

    /// <summary>
    /// Computes the signed gain map weight in [-1, 1] for a target display headroom, per ISO/IEC 21496-1 Clause 6.4.
    /// </summary>
    /// <remarks>
    /// When <paramref name="alternateHeadroom"/> equals <paramref name="baseHeadroom"/>, the weight is 0.
    /// When <paramref name="alternateHeadroom"/> is less than <paramref name="baseHeadroom"/> (HDR base), the weight is negated so that
    /// <c>2^(w * g)</c> moves from the HDR base toward the SDR alternate, matching libavif's <c>avifGetGainMapWeight</c>.
    /// </remarks>
    public static double GetWeight(double headroom, double baseHeadroom, double alternateHeadroom)
    {
        if (baseHeadroom == alternateHeadroom)
        {
            return 0.0;
        }
        var logBase = Math.Log2(baseHeadroom);
        var logAlt = Math.Log2(alternateHeadroom);
        var logTarget = Math.Log2(Math.Max(headroom, 1.0));
        var raw = Math.Clamp((logTarget - logBase) / (logAlt - logBase), 0.0, 1.0);
        return alternateHeadroom < baseHeadroom ? -raw : raw;
    }

    /// <summary>Resolves <see cref="ColorPrimaries.Automatic"/> against the format of the base bitmap.</summary>
    public static ColorPrimaries ResolvePrimaries(ColorPrimaries primaries, BitmapFormat baseFormat)
        => primaries == ColorPrimaries.Automatic
            ? (baseFormat == BitmapFormat.Rgba8DisplayP3 ? ColorPrimaries.DisplayP3 : ColorPrimaries.Srgb)
            : primaries;

    /// <summary>
    /// Applies a gain map to one base color in extended linear sRGB, returning extended linear sRGB with the same alpha.
    /// </summary>
    /// <param name="baseLinearSrgb">The base color in extended linear sRGB (straight alpha).</param>
    /// <param name="mapR">The normalized red gain map sample in [0, 1], not sRGB-decoded.</param>
    /// <param name="mapG">The normalized green gain map sample in [0, 1], not sRGB-decoded.</param>
    /// <param name="mapB">The normalized blue gain map sample in [0, 1], not sRGB-decoded.</param>
    /// <param name="metadata">The validated gain map metadata.</param>
    /// <param name="baseFormat">The format of the base bitmap, used when <see cref="GainMapMetadata.Primaries"/> is automatic.</param>
    /// <param name="weight">The signed weight from <see cref="GetWeight"/>.</param>
    public static Color ApplyPixel(Color baseLinearSrgb, double mapR, double mapG, double mapB, in GainMapMetadata metadata, BitmapFormat baseFormat, double weight)
    {
        if (weight == 0.0)
        {
            return baseLinearSrgb;
        }

        var primaries = ResolvePrimaries(metadata.Primaries, baseFormat);
        var rgb = new ColorVector(baseLinearSrgb.R, baseLinearSrgb.G, baseLinearSrgb.B);
        rgb = primaries switch
        {
            ColorPrimaries.DisplayP3 => ColorSpaceMatrix.SrgbToDisplayP3 * rgb,
            ColorPrimaries.Rec2020 => ColorSpaceMatrix.SrgbToRec2020 * rgb,
            _ => rgb,
        };

        var r = ApplyChannel(rgb.X, mapR, metadata.Red, weight);
        var g = ApplyChannel(rgb.Y, mapG, metadata.Green, weight);
        var b = ApplyChannel(rgb.Z, mapB, metadata.Blue, weight);

        var outRgb = new ColorVector(r, g, b);
        outRgb = primaries switch
        {
            ColorPrimaries.DisplayP3 => ColorSpaceMatrix.DisplayP3ToSrgb * outRgb,
            ColorPrimaries.Rec2020 => ColorSpaceMatrix.Rec2020ToSrgb * outRgb,
            _ => outRgb,
        };
        return Color.FromLinear(outRgb.X, outRgb.Y, outRgb.Z, baseLinearSrgb.A);
    }

    /// <summary>Evaluates one channel of ISO/IEC 21496-1 Clause 6.4.</summary>
    public static double ApplyChannel(double baseValue, double mapValue, in GainMapChannel channel, double weight)
    {
        var v = Math.Clamp(mapValue, 0.0, 1.0);
        var decoded = v == 0.0 ? 0.0 : Math.Pow(v, 1.0 / channel.Gamma);
        var logGain = channel.Min + (channel.Max - channel.Min) * decoded;
        return (baseValue + channel.BaseOffset) * Math.Pow(2.0, weight * logGain) - channel.AlternateOffset;
    }

    /// <summary>
    /// Applies hue-preserving C1 rational highlight roll-off in linear Rec. 2020.
    /// </summary>
    /// <param name="r">Linear Rec. 2020 red (1 = normal white).</param>
    /// <param name="g">Linear Rec. 2020 green (1 = normal white).</param>
    /// <param name="b">Linear Rec. 2020 blue (1 = normal white).</param>
    /// <param name="headroom">Effective display headroom (&gt;= 1), or positive infinity for no roll-off.</param>
    /// <param name="peakLuminance">Content peak luminance in cd/m², relative to 203 cd/m² normal white.</param>
    public static (double R, double G, double B) ApplyRollOffRec2020(double r, double g, double b, double headroom, double peakLuminance)
    {
        var peak = peakLuminance / ToneCurve.DefaultWhiteLevel;
        if (!double.IsFinite(headroom) || peak <= headroom)
        {
            return (r, g, b);
        }

        var knee = Math.Min(1.0, 0.75 + 0.25 * (headroom - 1.0));
        var max = Math.Max(r, Math.Max(g, b));
        if (max <= knee)
        {
            return (r, g, b);
        }

        var u = Math.Min(max, peak) - knee;
        var l = peak - knee;
        var d = headroom - knee;
        var mapped = knee + (d * u) / (d + u * (1.0 - d / l));
        var scale = mapped / max;
        return (r * scale, g * scale, b * scale);
    }

    /// <summary>
    /// Applies hue-preserving C1 rational highlight roll-off to a linear sRGB color by computing the maximum channel in Rec. 2020.
    /// </summary>
    public static Color ApplyRollOffLinearSrgb(Color color, double headroom, double peakLuminance)
    {
        var peak = peakLuminance / ToneCurve.DefaultWhiteLevel;
        if (!double.IsFinite(headroom) || peak <= headroom)
        {
            return color;
        }

        var rec2020 = ColorSpaceMatrix.SrgbToRec2020 * new ColorVector(color.R, color.G, color.B);
        var knee = Math.Min(1.0, 0.75 + 0.25 * (headroom - 1.0));
        var max = Math.Max(rec2020.X, Math.Max(rec2020.Y, rec2020.Z));
        if (max <= knee)
        {
            return color;
        }

        var u = Math.Min(max, peak) - knee;
        var l = peak - knee;
        var d = headroom - knee;
        var mapped = knee + (d * u) / (d + u * (1.0 - d / l));
        var scale = (float)(mapped / max);
        return Color.FromLinear(color.R * scale, color.G * scale, color.B * scale, color.A);
    }
}
