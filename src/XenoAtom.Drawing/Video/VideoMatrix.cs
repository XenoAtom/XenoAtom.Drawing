// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How a video makes one brightness and two color differences of red, green and blue. The formulas are those of ITU-T H.273.</summary>
public enum VideoMatrix : byte
{
    /// <summary>BT.709, for video in high definition. Its number in H.273 is 1.</summary>
    Bt709 = 0,

    /// <summary>BT.601, for older video and for JPEG. Its numbers in H.273 are 5 and 6.</summary>
    Bt601 = 1,

    /// <summary>BT.2020 with a brightness that is not constant, for video with more colors, such as HDR. Its number in H.273 is 9.</summary>
    Bt2020 = 2,

    /// <summary>No matrix: the planes are green, blue and red, in this order. Its number in H.273 is 0.</summary>
    Identity = 3,
}
