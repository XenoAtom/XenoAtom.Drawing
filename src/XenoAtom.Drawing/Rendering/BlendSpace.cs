// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>The numbers that are mixed where a color is transparent, or where the edge of a shape covers a part of a pixel.</summary>
/// <remarks>
/// It does not change how an image is scaled: its pixels are always mixed in linear light, and the result is then blended with these numbers. Nor
/// does it change a gradient, which has its <see cref="Gradient.Interpolation"/>.
/// </remarks>
public enum BlendSpace
{
    /// <summary>The light itself. This is accurate: half of white over black gives half of the light.</summary>
    Linear,

    /// <summary>
    /// The numbers of sRGB, as they are in <c>#rrggbb</c>. Browsers and most programs mix these, so take it for content that must look the same
    /// as there. Half of white over black is <c>#808080</c>, which has a fifth of the light.
    /// </summary>
    EncodedSrgb,

    /// <summary>
    /// The encoded numbers of Display P3, with the curve of sRGB and the primaries of Display P3. Matches an HTML canvas with
    /// <c>colorSpace: "display-p3"</c>.
    /// </summary>
    EncodedDisplayP3,
}

internal static class BlendSpaceExtensions
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsEncoded(this BlendSpace space) => space != BlendSpace.Linear;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDisplayP3(this BlendSpace space) => space == BlendSpace.EncodedDisplayP3;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlendSpace Normalize(this BlendSpace space)
        => space is BlendSpace.EncodedSrgb or BlendSpace.EncodedDisplayP3 ? space : BlendSpace.Linear;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorSpace ToColorSpace(this BlendSpace space) => space switch
    {
        BlendSpace.EncodedSrgb => ColorSpace.EncodedSrgb,
        BlendSpace.EncodedDisplayP3 => ColorSpace.DisplayP3,
        _ => ColorSpace.Linear,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GpuPaintTarget ToTargetFlag(this BlendSpace space) => space switch
    {
        BlendSpace.EncodedSrgb => GpuPaintTarget.Encoded,
        BlendSpace.EncodedDisplayP3 => GpuPaintTarget.Encoded | GpuPaintTarget.DisplayP3,
        _ => GpuPaintTarget.None,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlendSpace GetBlendSpace(this GpuPaintTarget target)
        => (target & GpuPaintTarget.Encoded) == 0 ? BlendSpace.Linear
            : (target & GpuPaintTarget.DisplayP3) != 0 ? BlendSpace.EncodedDisplayP3
            : BlendSpace.EncodedSrgb;
}
