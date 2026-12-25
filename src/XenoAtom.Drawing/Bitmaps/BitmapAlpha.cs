// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the alpha of a bitmap means for its colors.</summary>
public enum BitmapAlpha
{
    /// <summary>All pixels are opaque. A format with an alpha has the full one everywhere.</summary>
    Opaque = 0,

    /// <summary>The colors do not depend on the alpha. Files have them so.</summary>
    Straight = 1,

    /// <summary>
    /// The colors are multiplied by the alpha <b>in linear light</b>, and encoded afterwards if the format is encoded.
    /// </summary>
    /// <remarks>
    /// Many other libraries multiply the encoded numbers. Their pixels are not the same: half transparent white is 188 here, and 128 there.
    /// </remarks>
    Premultiplied = 2,
}
