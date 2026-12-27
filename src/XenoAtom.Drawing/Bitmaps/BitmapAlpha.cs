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
    /// The pixels of such a library are <see cref="PremultipliedEncoded"/>.
    /// </para>
    /// </remarks>
    PremultipliedLinear = 2,

    /// <summary>
    /// The colors are multiplied by the alpha <b>after they are encoded</b>, as Skia, WPF, Cairo, windows with transparency and the canvas of a browser have
    /// them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Half transparent white is 128. With 8 bits, a color with a small alpha has few steps left, so <see cref="Straight"/> is better for pixels that are kept.
    /// </para>
    /// <para>
    /// A channel of an encoded pixel that exceeds the alpha counts as the alpha. With <see cref="BitmapFormat.RgbaF16Linear"/>, both ways of
    /// multiplying are the same. Changing between them keeps every bit, even for light added at zero alpha.
    /// </para>
    /// </remarks>
    PremultipliedEncoded = 3,
}
