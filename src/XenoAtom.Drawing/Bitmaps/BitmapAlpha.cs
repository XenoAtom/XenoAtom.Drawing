// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the alpha of a bitmap means for its colors.</summary>
public enum BitmapAlpha
{
    /// <summary>All pixels are opaque. If the format has an alpha, nothing looks at it.</summary>
    Opaque = 0,

    /// <summary>The colors do not depend on the alpha. Files have them so.</summary>
    Straight = 1,

    /// <summary>
    /// The colors are multiplied by the alpha <b>in linear light</b>, and encoded afterwards if the format is encoded. A renderer draws such pixels
    /// into a transparent target whose format has sRGB or floats.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Skia, WPF, Cairo and many others mean something else with "premultiplied":</b> they multiply the numbers that are already encoded. Half
    /// transparent white is 188 here, and 128 there. The bytes do not say which one they are, so the wrong value gives wrong colors, and no exception.
    /// With <see cref="BitmapFormat.RgbaF16Linear"/>, where nothing is encoded, both are the same.
    /// </para>
    /// <para>
    /// For pixels of such a library, ask it for ones that are not multiplied, and take <see cref="Straight"/>: <c>SKAlphaType.Unpremul</c> of Skia,
    /// or <c>PixelFormats.Bgra32</c> of WPF. Cairo has only the multiplied ones: divide their red, green and blue by the alpha.
    /// </para>
    /// </remarks>
    PremultipliedLinear = 2,
}
