// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// Maps local pixels of a base level (whole, window, small copy, or crop) onto the single reduced level of a gain map.
/// Shared by both the CPU and Vulkan renderers so whole images, windows, small copies and crops evaluate the exact same formula.
/// </summary>
internal readonly struct GainMapMapping
{
    public readonly int MapLevel;
    public readonly Size32 MapLevelSize;
    public readonly float OriginX;
    public readonly float OriginY;
    public readonly float ScaleX;
    public readonly float ScaleY;

    private GainMapMapping(int mapLevel, Size32 mapLevelSize, float originX, float originY, float scaleX, float scaleY)
        => (MapLevel, MapLevelSize, OriginX, OriginY, ScaleX, ScaleY) = (mapLevel, mapLevelSize, originX, originY, scaleX, scaleY);

    /// <summary>
    /// Computes the signed integer offset <c>k</c> such that <c>k</c> is the smallest integer satisfying
    /// <c>2 * mapSize &lt;= 3 * baseSize * 2^k</c> on both axes. Uses pure <see cref="long"/> shifts so nothing overflows.
    /// </summary>
    public static int GetLevelOffset(Size32 baseSize, Size32 mapSize)
        => Math.Max(GetAxisOffset(baseSize.Width, mapSize.Width), GetAxisOffset(baseSize.Height, mapSize.Height));

    private static int GetAxisOffset(int baseLength, int mapLength)
    {
        var m = 2L * mapLength;
        var b = 3L * baseLength;
        var k = 0;
        if (m > b)
        {
            while (m > b)
            {
                b <<= 1;
                k++;
            }
        }
        else
        {
            while ((m << 1) <= b)
            {
                m <<= 1;
                k--;
            }
        }
        return k;
    }

    /// <summary>Creates a mapping for image level <paramref name="baseLevel"/> with <paramref name="scaleX"/> × <paramref name="scaleY"/> base pixels per level pixel.</summary>
    public static GainMapMapping Create(Size32 baseSize, Size32 mapSize, int baseLevel, int levelOffset, double scaleX, double scaleY, double originX = 0, double originY = 0)
    {
        var maxLevel = GetMaxPartialLevel(mapSize);
        var mapLevel = Math.Clamp(baseLevel + levelOffset, 0, maxLevel);
        var invMapScale = 1.0 / (1L << mapLevel);
        var rx = scaleX * mapSize.Width / baseSize.Width * invMapScale;
        var ry = scaleY * mapSize.Height / baseSize.Height * invMapScale;
        var mapLevelSize = ImageReducer.GetPixels(new(Point32.Zero, mapSize), mapLevel).Size;
        return new(mapLevel, mapLevelSize, (float)originX, (float)originY, (float)rx, (float)ry);
    }

    /// <summary>Creates a mapping for whole mip level <paramref name="baseLevel"/> of size <paramref name="baseLevelSize"/>.</summary>
    public static GainMapMapping ForWholeLevel(Size32 baseSize, Size32 mapSize, int baseLevel, Size32 baseLevelSize, int levelOffset)
        => Create(baseSize, mapSize, baseLevel, levelOffset, (double)baseSize.Width / baseLevelSize.Width, (double)baseSize.Height / baseLevelSize.Height);

    /// <summary>Creates a mapping for a window or crop strip at <paramref name="baseLevel"/> beginning at level-0 pixel <paramref name="stripOrigin"/>.</summary>
    public static GainMapMapping ForWindow(Size32 baseSize, Size32 mapSize, int baseLevel, Point32 stripOrigin, int levelOffset)
    {
        var s = (double)(1L << baseLevel);
        return Create(baseSize, mapSize, baseLevel, levelOffset, s, s, stripOrigin.X / s, stripOrigin.Y / s);
    }

    /// <summary>Creates a mapping for mip <paramref name="mipIndex"/> of size <paramref name="mipSize"/> inside a small copy built at <paramref name="smallLevel"/>.</summary>
    public static GainMapMapping ForSmallCopy(Size32 baseSize, Size32 mapSize, int smallLevel, int mipIndex, Size32 smallCopySize, Size32 mipSize, int levelOffset)
    {
        var s = (double)(1L << smallLevel);
        return Create(baseSize, mapSize, smallLevel + mipIndex, levelOffset, s * smallCopySize.Width / mipSize.Width, s * smallCopySize.Height / mipSize.Height);
    }

    /// <summary>
    /// Evaluates the bilinear map coordinate for local index <paramref name="local"/> using the exact float operations of <c>GainMap.comp</c>.
    /// Float precision limits individual pixel coordinates to 2^23 (~8 million pixels) per side.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetCoord(int local, float origin, float scale) => ((origin + local) + 0.5f) * scale - 0.5f;

    /// <summary>Gets the exact global map pixel rectangle needed for an output area of <paramref name="areaSize"/> pixels.</summary>
    public Rect32 GetMapBounds(Size32 areaSize)
    {
        var (minX, maxX) = GetRange(areaSize.Width, OriginX, ScaleX, MapLevelSize.Width);
        var (minY, maxY) = GetRange(areaSize.Height, OriginY, ScaleY, MapLevelSize.Height);
        return new(minX, minY, maxX + 1, maxY + 1);

        static (int Min, int Max) GetRange(int length, float origin, float scale, int mapFull)
        {
            var mFirst = GetCoord(0, origin, scale);
            var mLast = GetCoord(length - 1, origin, scale);
            var min = Math.Clamp((int)MathF.Floor(mFirst), 0, mapFull - 1);
            var max = Math.Clamp((int)MathF.Floor(mLast) + 1, min, mapFull - 1);
            return (min, max);
        }
    }

    /// <summary>Gets the largest partial-pixel reduction level (where the reduced size reaches 1 × 1).</summary>
    public static int GetMaxPartialLevel(Size32 size)
    {
        var level = 0;
        var (w, h) = (size.Width, size.Height);
        while (w > 1 || h > 1)
        {
            w = (int)(((long)w + 1) / 2);
            h = (int)(((long)h + 1) / 2);
            level++;
        }
        return level;
    }
}

/// <summary>
/// Gain map evaluation (ISO/IEC 21496-1 Clause 6.4) and HDR highlight roll-off in linear Rec. 2020.
/// </summary>
internal static class GainMapFormula
{
    /// <summary>Clamp bound on <c>weight * logGain</c> (in stops) so <c>2^(weight * logGain)</c> is always finite.</summary>
    internal const double MaxLogGainExponent = 64.0;

    /// <summary>Maximum finite magnitude of a half-precision float, used to bound extreme gain map results identically on CPU and GPU.</summary>
    internal const double MaxHalfValue = 65504.0;

    /// <summary>
    /// Computes the effective headroom for a gain map: starts from <paramref name="outputHeadroom"/> (or <paramref name="baseHeadroom"/> when unset),
    /// and lowers to <paramref name="maxHeadroom"/> when set.
    /// </summary>
    public static double GetEffectiveGainMapHeadroom(double? outputHeadroom, double? maxHeadroom, double baseHeadroom)
        => Math.Min(outputHeadroom ?? baseHeadroom, maxHeadroom ?? double.PositiveInfinity);

    /// <summary>
    /// Computes the signed gain map weight in [-1, 1] for <paramref name="metadata"/> given <paramref name="outputHeadroom"/> and <paramref name="maxHeadroom"/>.
    /// </summary>
    public static double GetWeight(double? outputHeadroom, double? maxHeadroom, in GainMapMetadata metadata)
        => GetWeight(GetEffectiveGainMapHeadroom(outputHeadroom, maxHeadroom, metadata.BaseHeadroom), metadata.BaseHeadroom, metadata.AlternateHeadroom);

    /// <summary>
    /// Computes the effective headroom for PQ/HLG highlight roll-off. Without either value, returns positive infinity (no roll-off).
    /// <paramref name="maxHeadroom"/> only lowers the effective headroom.
    /// </summary>
    public static double GetEffectiveRollOffHeadroom(double? outputHeadroom, double? maxHeadroom)
        => Math.Min(outputHeadroom ?? double.PositiveInfinity, maxHeadroom ?? double.PositiveInfinity);

    /// <summary>
    /// Determines whether PQ/HLG highlight roll-off is active for a content peak luminance and display/draw headroom,
    /// returning the effective headroom in <paramref name="headroom"/>.
    /// </summary>
    public static bool TryGetRollOffHeadroom(double? outputHeadroom, double? maxHeadroom, double? peakLuminance, out double headroom)
    {
        if (peakLuminance is { } peak)
        {
            var h = GetEffectiveRollOffHeadroom(outputHeadroom, maxHeadroom);
            if (double.IsFinite(h) && peak / ToneCurve.DefaultWhiteLevel > h)
            {
                headroom = h;
                return true;
            }
        }
        headroom = 0.0;
        return false;
    }

    /// <summary>
    /// Computes the four GPU/SIMD parameters <c>(Knee, Peak, D, 1 - D / L)</c> for the rational highlight roll-off curve.
    /// Caller must ensure <paramref name="peakLuminance"/> / 203 &gt; <paramref name="headroom"/> &gt;= 1.
    /// </summary>
    public static Vector4 GetRollOffParameters(double headroom, double peakLuminance)
    {
        var peak = peakLuminance / ToneCurve.DefaultWhiteLevel;
        var knee = Math.Min(1.0, 0.75 + 0.25 * (headroom - 1.0));
        var l = peak - knee;
        var d = headroom - knee;
        return new((float)knee, (float)peak, (float)d, (float)(1.0 - d / l));
    }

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
        var h = Math.Max(headroom, 1.0);
        if (alternateHeadroom > baseHeadroom)
        {
            if (h <= baseHeadroom) return 0.0;
            if (h >= alternateHeadroom) return 1.0;
        }
        else
        {
            if (h >= baseHeadroom) return 0.0;
            if (h <= alternateHeadroom) return -1.0;
        }

        var logBase = Math.Log2(baseHeadroom);
        var logAlt = Math.Log2(alternateHeadroom);
        if (logAlt == logBase)
        {
            return 0.0;
        }
        var raw = Math.Clamp((Math.Log2(h) - logBase) / (logAlt - logBase), 0.0, 1.0);
        return alternateHeadroom < baseHeadroom ? -raw : raw;
    }

    /// <summary>
    /// Gets the effective display headroom for a resolved output curve, or <c>null</c> when no headroom was specified.
    /// An sRGB target caps headroom at 1; an HLG target caps headroom at <see cref="ToneCurve.HlgPeak"/>.
    /// </summary>
    public static double? GetTargetHeadroom(double? headroom, OutputCurve resolvedCurve)
        => headroom is not { } h ? null : resolvedCurve switch
        {
            OutputCurve.Srgb => 1.0,
            OutputCurve.Hlg => Math.Min(h, ToneCurve.HlgPeak),
            _ => h,
        };

    /// <summary>
    /// Computes the conversion matrices from the base bitmap's linear primaries to the gain application primaries,
    /// and from the gain application primaries to extended linear sRGB.
    /// </summary>
    public static void GetMatrices(
        ColorPrimaries primaries,
        BitmapFormat baseFormat,
        out ColorSpaceMatrix baseToGain,
        out bool hasBaseToGain,
        out ColorSpaceMatrix gainToSrgb,
        out bool hasGainToSrgb)
    {
        var basePrimaries = baseFormat == BitmapFormat.Rgba8DisplayP3 ? ColorPrimaries.DisplayP3 : ColorPrimaries.Srgb;
        var gainPrimaries = ResolvePrimaries(primaries, baseFormat);
        var identity = new ColorSpaceMatrix(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

        if (basePrimaries == gainPrimaries)
        {
            baseToGain = identity;
            hasBaseToGain = false;
        }
        else
        {
            hasBaseToGain = true;
            baseToGain = (basePrimaries, gainPrimaries) switch
            {
                (ColorPrimaries.Srgb, ColorPrimaries.DisplayP3) => ColorSpaceMatrix.SrgbToDisplayP3,
                (ColorPrimaries.Srgb, ColorPrimaries.Rec2020) => ColorSpaceMatrix.SrgbToRec2020,
                (ColorPrimaries.DisplayP3, ColorPrimaries.Srgb) => ColorSpaceMatrix.DisplayP3ToSrgb,
                (ColorPrimaries.DisplayP3, ColorPrimaries.Rec2020) => ColorSpaceMatrix.SrgbToRec2020 * ColorSpaceMatrix.DisplayP3ToSrgb,
                _ => identity,
            };
        }

        if (gainPrimaries == ColorPrimaries.Srgb)
        {
            gainToSrgb = identity;
            hasGainToSrgb = false;
        }
        else
        {
            hasGainToSrgb = true;
            gainToSrgb = gainPrimaries == ColorPrimaries.DisplayP3
                ? ColorSpaceMatrix.DisplayP3ToSrgb
                : ColorSpaceMatrix.Rec2020ToSrgb;
        }
    }

    /// <summary>Resolves <see cref="ColorPrimaries.Automatic"/> against the format of the base bitmap.</summary>
    public static ColorPrimaries ResolvePrimaries(ColorPrimaries primaries, BitmapFormat baseFormat)
        => primaries == ColorPrimaries.Automatic
            ? (baseFormat == BitmapFormat.Rgba8DisplayP3 ? ColorPrimaries.DisplayP3 : ColorPrimaries.Srgb)
            : primaries;

    /// <summary>
    /// Applies a gain map to one base color in extended linear sRGB, returning extended linear sRGB with the same alpha.
    /// </summary>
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
        return Color.FromLinear(ClampHalf(outRgb.X), ClampHalf(outRgb.Y), ClampHalf(outRgb.Z), baseLinearSrgb.A);
    }

    /// <summary>Evaluates one channel of ISO/IEC 21496-1 Clause 6.4, bounding extreme values to finite half-float range.</summary>
    public static double ApplyChannel(double baseValue, double mapValue, in GainMapChannel channel, double weight)
    {
        var v = Math.Clamp(mapValue, 0.0, 1.0);
        var decoded = v == 0.0 ? 0.0 : Math.Pow(v, 1.0 / channel.Gamma);
        // Subtracting a large negative minimum from the maximum can lose the entire maximum.
        var logGain = channel.MinStops * (1 - decoded) + channel.MaxStops * decoded;
        var exponent = double.IsNaN(logGain) ? 0.0 : Math.Clamp(weight * logGain, -MaxLogGainExponent, MaxLogGainExponent);
        var result = (baseValue + channel.BaseOffset) * Math.Pow(2.0, exponent) - channel.AlternateOffset;
        return ClampHalf(result);
    }

    /// <summary>
    /// Computes the multiplicative scale factor for hue-preserving C1 rational highlight roll-off given the maximum Rec. 2020 linear channel.
    /// Returns 1 when no roll-off is needed.
    /// </summary>
    public static double GetRollOffScale(double maxChannel, double headroom, double peakLuminance)
    {
        var peak = peakLuminance / ToneCurve.DefaultWhiteLevel;
        if (!double.IsFinite(headroom) || peak <= headroom)
        {
            return 1.0;
        }

        var knee = Math.Min(1.0, 0.75 + 0.25 * (headroom - 1.0));
        if (!(maxChannel > knee))
        {
            return 1.0;
        }

        var u = Math.Min(maxChannel, peak) - knee;
        var l = peak - knee;
        var d = headroom - knee;
        var mapped = knee + (d * u) / (d + u * (1.0 - d / l));
        return mapped / maxChannel;
    }

    /// <summary>Applies hue-preserving C1 rational highlight roll-off in linear Rec. 2020.</summary>
    public static (double R, double G, double B) ApplyRollOffRec2020(double r, double g, double b, double headroom, double peakLuminance)
    {
        var scale = GetRollOffScale(Math.Max(r, Math.Max(g, b)), headroom, peakLuminance);
        return scale == 1.0 ? (r, g, b) : (r * scale, g * scale, b * scale);
    }

    /// <summary>Applies hue-preserving C1 rational highlight roll-off to a linear sRGB color using the maximum channel in Rec. 2020.</summary>
    public static Color ApplyRollOffLinearSrgb(Color color, double headroom, double peakLuminance)
    {
        var rec2020 = ColorSpaceMatrix.SrgbToRec2020 * new ColorVector(color.R, color.G, color.B);
        var scale = (float)GetRollOffScale(Math.Max(rec2020.X, Math.Max(rec2020.Y, rec2020.Z)), headroom, peakLuminance);
        return scale == 1.0f ? color : Color.FromLinear(color.R * scale, color.G * scale, color.B * scale, color.A);
    }

    private static double ClampHalf(double value) => double.IsNaN(value) ? 0.0 : Math.Clamp(value, -MaxHalfValue, MaxHalfValue);
}
