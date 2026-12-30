// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How a blur balances speed against exactness.</summary>
/// <remarks>
/// Both modes use the same requested standard deviation. <see cref="Exact"/> approximates a Gaussian more closely.
/// <see cref="Fast"/> can halve the picture more often and may show more variation near sharp edges.
/// </remarks>
public enum BlurQuality : byte
{
    /// <summary>
    /// The default exact Gaussian blur: halves with a four-pixel binomial filter and enlarges with a cubic B-spline.
    /// </summary>
    Exact = 0,

    /// <summary>
    /// A faster blur with the same radius: halves with a 2×2 box filter, enlarges with bilinear filtering, and halves further before the separable passes.
    /// </summary>
    Fast = 1,
}

internal static class BlurQualityExtensions
{
    public static BlurQuality Normalize(this BlurQuality quality) => quality == BlurQuality.Fast ? BlurQuality.Fast : BlurQuality.Exact;

    public static bool IsFast(this BlurQuality? quality, BlurQuality fallback) => (quality?.Normalize() ?? fallback) == BlurQuality.Fast;
}
