// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using static Pomme.Metal;
using static Pomme.Metal.MTLPixelFormat;

namespace XenoAtom.Drawing.Metal.Graphics;

internal static class FormatHelpers
{
    /// <summary>Gets the format of Metal for a texture.</summary>
    /// <param name="format">The format.</param>
    /// <param name="usage">With <see cref="TextureUsage.DepthStencil"/>, a format with one number is a depth.</param>
    public static MTLPixelFormat ToMetal(this PixelFormat format, TextureUsage usage = default) => format switch
    {
        PixelFormat.R16_UNorm when (usage & TextureUsage.DepthStencil) != 0 => MTLPixelFormatDepth16Unorm,
        PixelFormat.R32_Float when (usage & TextureUsage.DepthStencil) != 0 => MTLPixelFormatDepth32Float,
        PixelFormat.R8_UNorm => MTLPixelFormatR8Unorm,
        PixelFormat.R8_G8_UNorm => MTLPixelFormatRG8Unorm,
        PixelFormat.R16_UNorm => MTLPixelFormatR16Unorm,
        PixelFormat.R16_G16_UNorm => MTLPixelFormatRG16Unorm,
        PixelFormat.R32_Float => MTLPixelFormatR32Float,
        PixelFormat.R32_UInt => MTLPixelFormatR32Uint,
        PixelFormat.R5_G6_B5_UNorm => MTLPixelFormatB5G6R5Unorm, // Metal begins with the lowest bits
        PixelFormat.R8_G8_B8_A8_UNorm => MTLPixelFormatRGBA8Unorm,
        PixelFormat.R8_G8_B8_A8_UNorm_SRgb => MTLPixelFormatRGBA8Unorm_sRGB,
        PixelFormat.R8_G8_B8_A8_UInt => MTLPixelFormatRGBA8Uint,
        PixelFormat.B8_G8_R8_A8_UNorm => MTLPixelFormatBGRA8Unorm,
        PixelFormat.B8_G8_R8_A8_UNorm_SRgb => MTLPixelFormatBGRA8Unorm_sRGB,
        PixelFormat.R10_G10_B10_A2_UNorm => MTLPixelFormatRGB10A2Unorm,
        PixelFormat.B10_G10_R10_A2_UNorm => MTLPixelFormatBGR10A2Unorm,
        PixelFormat.R11_G11_B10_Float => MTLPixelFormatRG11B10Float,
        PixelFormat.R16_G16_B16_A16_UNorm => MTLPixelFormatRGBA16Unorm,
        PixelFormat.R16_G16_B16_A16_Float => MTLPixelFormatRGBA16Float,
        PixelFormat.R32_G32_B32_A32_Float => MTLPixelFormatRGBA32Float,
        PixelFormat.D32_Float_S8_UInt => MTLPixelFormatDepth32Float_Stencil8,
        PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgba_UNorm => MTLPixelFormatBC1_RGBA,
        PixelFormat.BC1_Rgb_UNorm_SRgb or PixelFormat.BC1_Rgba_UNorm_SRgb => MTLPixelFormatBC1_RGBA_sRGB,
        PixelFormat.BC2_UNorm => MTLPixelFormatBC2_RGBA,
        PixelFormat.BC2_UNorm_SRgb => MTLPixelFormatBC2_RGBA_sRGB,
        PixelFormat.BC3_UNorm => MTLPixelFormatBC3_RGBA,
        PixelFormat.BC3_UNorm_SRgb => MTLPixelFormatBC3_RGBA_sRGB,
        PixelFormat.BC7_UNorm => MTLPixelFormatBC7_RGBAUnorm,
        PixelFormat.BC7_UNorm_SRgb => MTLPixelFormatBC7_RGBAUnorm_sRGB,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The format does not exist."),
    };

    /// <summary>Gets the format of a texture of the application, or <see langword="null"/> if the renderer does not know it.</summary>
    public static PixelFormat? FromMetal(MTLPixelFormat format) => format switch
    {
        MTLPixelFormatR8Unorm => PixelFormat.R8_UNorm,
        MTLPixelFormatRG8Unorm => PixelFormat.R8_G8_UNorm,
        MTLPixelFormatR16Unorm => PixelFormat.R16_UNorm,
        MTLPixelFormatRG16Unorm => PixelFormat.R16_G16_UNorm,
        MTLPixelFormatB5G6R5Unorm => PixelFormat.R5_G6_B5_UNorm,
        MTLPixelFormatRGBA8Unorm => PixelFormat.R8_G8_B8_A8_UNorm,
        MTLPixelFormatRGBA8Unorm_sRGB => PixelFormat.R8_G8_B8_A8_UNorm_SRgb,
        MTLPixelFormatBGRA8Unorm => PixelFormat.B8_G8_R8_A8_UNorm,
        MTLPixelFormatBGRA8Unorm_sRGB => PixelFormat.B8_G8_R8_A8_UNorm_SRgb,
        MTLPixelFormatRGB10A2Unorm => PixelFormat.R10_G10_B10_A2_UNorm,
        MTLPixelFormatBGR10A2Unorm => PixelFormat.B10_G10_R10_A2_UNorm,
        MTLPixelFormatRG11B10Float => PixelFormat.R11_G11_B10_Float,
        MTLPixelFormatRGBA16Unorm => PixelFormat.R16_G16_B16_A16_UNorm,
        MTLPixelFormatRGBA16Float => PixelFormat.R16_G16_B16_A16_Float,
        MTLPixelFormatRGBA32Float => PixelFormat.R32_G32_B32_A32_Float,
        MTLPixelFormatBC1_RGBA => PixelFormat.BC1_Rgba_UNorm,
        MTLPixelFormatBC1_RGBA_sRGB => PixelFormat.BC1_Rgba_UNorm_SRgb,
        MTLPixelFormatBC2_RGBA => PixelFormat.BC2_UNorm,
        MTLPixelFormatBC2_RGBA_sRGB => PixelFormat.BC2_UNorm_SRgb,
        MTLPixelFormatBC3_RGBA => PixelFormat.BC3_UNorm,
        MTLPixelFormatBC3_RGBA_sRGB => PixelFormat.BC3_UNorm_SRgb,
        MTLPixelFormatBC7_RGBAUnorm => PixelFormat.BC7_UNorm,
        MTLPixelFormatBC7_RGBAUnorm_sRGB => PixelFormat.BC7_UNorm_SRgb,
        _ => null,
    };

    /// <summary>Gets how many bytes a pixel has, or a block of 4 × 4 pixels of a compressed format.</summary>
    public static uint GetSize(this PixelFormat format) => format switch
    {
        PixelFormat.R8_UNorm => 1,
        PixelFormat.R8_G8_UNorm or PixelFormat.R16_UNorm or PixelFormat.R5_G6_B5_UNorm => 2,
        PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R16_G16_B16_A16_Float => 8,
        PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgb_UNorm_SRgb or PixelFormat.BC1_Rgba_UNorm or PixelFormat.BC1_Rgba_UNorm_SRgb => 8,
        PixelFormat.R32_G32_B32_A32_Float or >= PixelFormat.BC2_UNorm => 16,
        PixelFormat.D32_Float_S8_UInt => 5,
        _ => 4,
    };

    public static bool IsCompressed(this PixelFormat format) => format >= PixelFormat.BC1_Rgb_UNorm;

    /// <summary>Gets the bytes of a row of pixels, or of blocks.</summary>
    public static uint GetRowPitch(this PixelFormat format, uint width) => (format.IsCompressed() ? (width + 3) / 4 : width) * format.GetSize();

    /// <summary>Gets how many rows of pixels, or of blocks, there are.</summary>
    public static uint GetRowCount(this PixelFormat format, uint height) => format.IsCompressed() ? (height + 3) / 4 : height;

    /// <summary>Gets whether the texture has an alpha that the format of the renderer does not have.</summary>
    public static bool NeedsOpaqueSwizzle(this PixelFormat format) => format is PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgb_UNorm_SRgb;
}

/// <summary>The name of <see cref="FormatHelpers.GetSize"/> in XenoAtom.Graphics.</summary>
internal static class FormatSizeHelpers
{
    public static uint GetSizeInBytes(PixelFormat format) => format.GetSize();
}
