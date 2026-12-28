// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What happens to the numbers of a color at the end. The shader has the same values.</summary>
internal enum ColorConversion
{
    None = 0,
    ToSrgb = 1,
    ToLinear = 2,
    ToLinearFromP3 = 3,
}

/// <summary>How a picture gets into a target with some format.</summary>
/// <param name="WorkingFormat">The format in which it is drawn first, or null to draw into the target.</param>
/// <param name="Conversion">What happens on the way from there to the target.</param>
/// <param name="BlendSpace">What the colors that are drawn mix.</param>
/// <param name="IsClipped">Whether the final target only has numbers from 0 to 1.</param>
internal readonly record struct TargetPlan(PixelFormat? WorkingFormat, ColorConversion Conversion, BlendSpace BlendSpace, bool IsClipped)
{
    /// <summary>
    /// How many bits the final target has for a number, if a slow gradient would have bands there: 8 or 10. For all others it is 0.
    /// </summary>
    public int DitheredBits { get; private init; }

    /// <summary>Gets whether the last pass uses <see cref="OutputPass"/> instead of the default sRGB conversion.</summary>
    public bool UsesOutputPass { get; private init; }

    /// <summary>Gets the resolved primaries of the target.</summary>
    public ColorPrimaries OutputPrimaries { get; private init; }

    /// <summary>Gets the resolved transfer curve of the target.</summary>
    public OutputCurve OutputCurve { get; private init; }

    /// <summary>Gets the effective display headroom for gain maps and HDR roll-off, or <c>null</c> when none is set.</summary>
    public double? EffectiveHeadroom { get; init; }

    private enum Kind
    {
        /// <summary>Numbers of sRGB, but the GPU reads and writes linear light.</summary>
        Srgb,

        /// <summary>Numbers of sRGB, and the GPU knows nothing about it.</summary>
        Normalized,

        /// <summary>Linear light.</summary>
        Float,
    }

    /// <summary>Gets the same way with a target of the renderer itself. The pixels of this can be copied, and it is transparent at first.</summary>
    public TargetPlan WithWorkingTarget() => this with { WorkingFormat = WorkingFormat ?? LayerTargets.Format };

    /// <summary>Gets whether each mode at the root must keep the alpha of the working target at one.</summary>
    public bool KeepsAlpha { get; private init; }

    /// <summary>Gets a working format that preserves the colors beside a draw on a continued target.</summary>
    public TargetPlan WithOldPixels(PixelFormat format, bool isOpaque) => this with
    {
        WorkingFormat = format is PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R32_G32_B32_A32_Float ? format : LayerTargets.Format,
        KeepsAlpha = isOpaque || format is PixelFormat.R5_G6_B5_UNorm or PixelFormat.R11_G11_B10_Float,
    };

    /// <summary>Finds the way for a format, or returns <c>false</c> if the format itself is not supported.</summary>
    /// <exception cref="ArgumentException">The requested <see cref="RenderOptions.Output"/> does not fit the target format or options.</exception>
    public static bool TryCreate(PixelFormat format, in RenderOptions options, out TargetPlan plan, bool isSurface = false)
    {
        plan = default;
        if (GetKind(format) is not { } kind)
        {
            return false;
        }

        var bits = format switch
        {
            PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm => 10,
            PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R5_G6_B5_UNorm => 0,
            _ => kind == Kind.Float ? 0 : 8,
        };

        var output = options.Output;
        var blendSpace = options.BlendSpace.Normalize();
        var isEncoded = blendSpace.IsEncoded();
        var isDisplayP3 = blendSpace.IsDisplayP3();
        if (isSurface && isEncoded)
        {
            // A pattern could round a product up where alpha rounds to zero. The next recording would see that color.
            bits = 0;
        }
        var primaries = output.Primaries == ColorPrimaries.Automatic ? ColorPrimaries.Srgb : output.Primaries;
        var curve = output.Curve == OutputCurve.Automatic ? (kind == Kind.Float ? OutputCurve.Linear : OutputCurve.Srgb) : output.Curve;

        if (isSurface)
        {
            plan = new(null, ColorConversion.None, blendSpace, IsClipped: kind != Kind.Float) { DitheredBits = bits };
            return true;
        }

        if (!output.IsDefault)
        {
            var isSupported = kind switch
            {
                Kind.Srgb => curve == OutputCurve.Srgb,
                Kind.Normalized when format is PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm or PixelFormat.R16_G16_B16_A16_UNorm
                    => curve is OutputCurve.Srgb or OutputCurve.Pq or OutputCurve.Hlg,
                Kind.Normalized => curve == OutputCurve.Srgb,
                Kind.Float when format == PixelFormat.R11_G11_B10_Float => curve == OutputCurve.Linear,
                Kind.Float => curve != OutputCurve.ScRgb || primaries == ColorPrimaries.Srgb,
                _ => false,
            };
            if (!isSupported)
            {
                throw new ArgumentException($"The output ({primaries}, {curve}) is not supported for {format}.", "options");
            }
        }

        var effectiveHeadroom = GainMapFormula.GetTargetHeadroom(output.Headroom, curve);
        if (isDisplayP3)
        {
            if (kind == Kind.Normalized && primaries == ColorPrimaries.DisplayP3 && curve == OutputCurve.Srgb && output.Headroom is null)
            {
                plan = new(options.IsPrecise ? LayerTargets.Format : null, ColorConversion.None, blendSpace, IsClipped: true) { DitheredBits = bits, EffectiveHeadroom = effectiveHeadroom };
                return true;
            }
            if (kind == Kind.Float && primaries == ColorPrimaries.Srgb && curve == OutputCurve.Linear && output.Headroom is null)
            {
                plan = new(LayerTargets.Format, ColorConversion.ToLinearFromP3, blendSpace, IsClipped: false) { DitheredBits = 0, EffectiveHeadroom = effectiveHeadroom };
                return true;
            }
        }
        else
        {
            var isDefaultPath = (kind != Kind.Float && primaries == ColorPrimaries.Srgb && curve == OutputCurve.Srgb)
                || (kind == Kind.Float && primaries == ColorPrimaries.Srgb && curve == OutputCurve.Linear && output.Headroom is null);
            if (isDefaultPath)
            {
                // Each kind of target mixes the numbers that it has, and an sRGB format mixes light.
                var isDirect = isEncoded ? kind == Kind.Normalized : kind != Kind.Normalized;
                if (isDirect && (!options.IsPrecise || kind == Kind.Float))
                {
                    plan = new(null, ColorConversion.None, blendSpace, IsClipped: kind != Kind.Float) { DitheredBits = bits, EffectiveHeadroom = effectiveHeadroom };
                }
                else
                {
                    plan = new(LayerTargets.Format, isDirect ? ColorConversion.None : isEncoded ? ColorConversion.ToLinear : ColorConversion.ToSrgb, blendSpace, IsClipped: kind != Kind.Float) { DitheredBits = bits, EffectiveHeadroom = effectiveHeadroom };
                }
                return true;
            }
        }

        var isClipped = curve == OutputCurve.Srgb && (primaries == ColorPrimaries.Srgb || (isDisplayP3 && primaries == ColorPrimaries.DisplayP3));
        var workingFormat = format == PixelFormat.R32_G32_B32_A32_Float ? PixelFormat.R32_G32_B32_A32_Float : LayerTargets.Format;
        plan = new(workingFormat, ColorConversion.None, blendSpace, isClipped)
        {
            DitheredBits = curve == OutputCurve.Srgb ? bits : 0,
            UsesOutputPass = true,
            OutputPrimaries = primaries,
            OutputCurve = curve,
            EffectiveHeadroom = effectiveHeadroom,
        };
        return true;
    }

    /// <summary>Checks that the first draw of any recording can read the target as it mixes its colors.</summary>
    public void CheckContinuation(Framebuffer framebuffer)
    {
        var color = framebuffer.ColorTargets[0];
        var texture = color.Target;
        if (Conversion != ColorConversion.None || UsesOutputPass || (texture.Usage & TextureUsage.Sampled) == 0 || texture.Kind != TextureKind.Texture2D
            || texture.ArrayLayers != 1 || texture.MipLevels != 1 || (texture.Usage & TextureUsage.Cubemap) != 0 || texture.Format != color.Format)
        {
            throw new ArgumentException("ContinuesTarget needs a sampleable 2D color target with one layer and one level, in the format of the blend space.", nameof(framebuffer));
        }
    }

    /// <summary>Gets the numbers that a target can have for a color. So the clear of a pass and a rectangle leave the same pixels.</summary>
    /// <param name="color">The numbers of the color, multiplied by its alpha.</param>
    /// <param name="format">The format of the target.</param>
    public static Vector4 Round(Vector4 color, PixelFormat format)
    {
        if (GetSteps(format) is { } steps)
        {
            var isSrgb = GetKind(format) == Kind.Srgb;
            color = Vector4.Round(Vector4.Clamp(isSrgb ? ToSrgb(color) : color, Vector4.Zero, Vector4.One) * steps) / steps;
            return isSrgb ? Color.FromEncodedSrgb(color.X, color.Y, color.Z, color.W).ToLinear() : color;
        }
        switch (format)
        {
            case PixelFormat.R16_G16_B16_A16_Float:
                // Larger numbers would be infinite, and everything transparent over them not a number.
                var largest = new Vector4((float)Half.MaxValue);
                color = Vector4.Clamp(color, -largest, largest);
                return new((float)(Half)color.X, (float)(Half)color.Y, (float)(Half)color.Z, (float)(Half)color.W);
            case PixelFormat.R11_G11_B10_Float:
                return new(RoundSmallFloat(color.X, 6), RoundSmallFloat(color.Y, 6), RoundSmallFloat(color.Z, 5), 1);
            default:
                return color;
        }

        // A float with fewer digits, without a sign and with the exponents of Half.
        static float RoundSmallFloat(float value, int digits)
        {
            const float smallestNormal = 1f / (1 << 14);
            value = Math.Clamp(value, 0, 65536 - MathF.ScaleB(1, 15 - digits));
            var step = MathF.ScaleB(1, Math.Max(MathF.ILogB(Math.Max(value, smallestNormal)), -14) - digits);
            return MathF.Round(value / step) * step;
        }
    }

    /// <summary>
    /// Whether a target gets the same numbers for a color from the clear of a pass and from a shader, on each GPU. Vulkan lets a GPU round to either
    /// neighbor, and it can do so differently for the two.
    /// </summary>
    /// <param name="color">The numbers of the color, multiplied by its alpha.</param>
    /// <param name="format">The format of the target.</param>
    public static bool IsRoundedAlike(Vector4 color, PixelFormat format)
    {
        if (GetSteps(format) is not { } steps)
        {
            return Round(color, format) == color; // Some GPUs cut the last bits off
        }

        // Colors in bytes are steps of a target with 8 bits. Between two steps, GPUs are not exact: an Apple M4 Pro makes 2 of 1.235 steps in the one way.
        var places = (GetKind(format) == Kind.Srgb ? ToSrgb(color) : color) * steps;
        return Vector4.LessThanAll(Vector4.Abs(places - Vector4.Round(places)), new(1f / 64));
    }

    private static Vector4 ToSrgb(Vector4 color)
    {
        var (red, green, blue) = Color.FromLinear(color.X, color.Y, color.Z).ToEncodedSrgb();
        return new(red, green, blue, color.W);
    }

    // SourceOver.glsl. Only for a pipeline that uses the source alpha to blend with the destination.
    public static SpecializationConstant GetBlendBits(OutputDescription output, bool blends = true)
        => new(8, !blends ? 0u : output.ColorAttachments[0].Format switch
        {
            PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm => 8u,
            PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm => 10u,
            _ => 0u,
        });

    // The largest number of each channel, or null for a format with floats.
    private static Vector4? GetSteps(PixelFormat format) => format switch
    {
        PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm => new(1023, 1023, 1023, 3),
        PixelFormat.R16_G16_B16_A16_UNorm => new(65535),
        PixelFormat.R5_G6_B5_UNorm => new(31, 63, 31, 1),
        _ => GetKind(format) is Kind.Srgb or Kind.Normalized ? new(255) : null,
    };

    private static Kind? GetKind(PixelFormat format) => format switch
    {
        PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb => Kind.Srgb,
        PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm or PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R5_G6_B5_UNorm => Kind.Normalized,
        PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R32_G32_B32_A32_Float or PixelFormat.R11_G11_B10_Float => Kind.Float,
        _ => null,
    };
}
