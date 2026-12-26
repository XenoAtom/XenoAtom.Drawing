// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the channels of an image or of a profile are.</summary>
internal enum ColorModel
{
    Gray,
    Rgb,

    /// <summary>Four inks: cyan, magenta, yellow and black.</summary>
    Cmyk,
}
