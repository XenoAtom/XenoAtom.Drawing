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
}

internal static class BlendSpaceExtensions
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsEncoded(this BlendSpace space) => space != BlendSpace.Linear;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BlendSpace Normalize(this BlendSpace space) => space == BlendSpace.EncodedSrgb ? space : BlendSpace.Linear;
}
