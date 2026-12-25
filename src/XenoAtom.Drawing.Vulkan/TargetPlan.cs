// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What happens to the numbers of a color at the end. The shader has the same values.</summary>
internal enum ColorConversion
{
    None = 0,
    ToSrgb = 1,
    ToLinear = 2,
}

/// <summary>How a picture gets into a target with some format.</summary>
/// <param name="WorkingFormat">The format in which it is drawn first, or null to draw into the target.</param>
/// <param name="Conversion">What happens on the way from there to the target.</param>
/// <param name="IsEncoded">Whether the colors that are drawn have the numbers of sRGB, and not linear light.</param>
/// <param name="IsClipped">Whether the final target only has numbers from 0 to 1.</param>
internal readonly record struct TargetPlan(PixelFormat? WorkingFormat, ColorConversion Conversion, bool IsEncoded, bool IsClipped)
{
    /// <summary>
    /// How many bits the final target has for a number, if a slow gradient would have bands there: 8 or 10. For all others it is 0.
    /// </summary>
    public int DitheredBits { get; private init; }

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
    public TargetPlan WithWorkingTarget() => this with { WorkingFormat = WorkingFormat ?? PixelFormat.R16_G16_B16_A16_Float };

    /// <summary>Finds the way for a format, or returns <c>false</c> if there is none.</summary>
    public static bool TryCreate(PixelFormat format, in RenderOptions options, out TargetPlan plan)
    {
        plan = default;
        if (GetKind(format) is not { } kind)
        {
            return false;
        }

        var bits = format switch
        {
            PixelFormat.R10_G10_B10_A2_UNorm => 10,
            PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R5_G6_B5_UNorm => 0,
            _ => kind == Kind.Float ? 0 : 8,
        };

        // Each kind of target mixes the numbers that it has, and an sRGB format mixes light.
        var isEncoded = options.BlendSpace == BlendSpace.EncodedSrgb;
        var isDirect = isEncoded ? kind == Kind.Normalized : kind != Kind.Normalized;
        if (isDirect && (!options.IsPrecise || kind == Kind.Float))
        {
            plan = new(null, ColorConversion.None, isEncoded, IsClipped: kind != Kind.Float) { DitheredBits = bits };
        }
        else
        {
            plan = new(PixelFormat.R16_G16_B16_A16_Float, isDirect ? ColorConversion.None : isEncoded ? ColorConversion.ToLinear : ColorConversion.ToSrgb, isEncoded, IsClipped: kind != Kind.Float) { DitheredBits = bits };
        }
        return true;
    }

    private static Kind? GetKind(PixelFormat format) => format switch
    {
        PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb => Kind.Srgb,
        PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R5_G6_B5_UNorm => Kind.Normalized,
        PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R32_G32_B32_A32_Float or PixelFormat.R11_G11_B10_Float => Kind.Float,
        _ => null,
    };
}
