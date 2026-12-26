// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Where the samples of the color differences are, if there are fewer of them than pixels.</summary>
public enum ChromaPosition : byte
{
    /// <summary>In the column of the left pixel, and in the middle between two rows. H.264, H.265 and VP9 mean it when a file says nothing.</summary>
    Left = 0,

    /// <summary>In the middle of the pixels, as in JPEG and MPEG-1.</summary>
    Center = 1,

    /// <summary>At the left pixel of the upper row, as in most videos with BT.2020.</summary>
    TopLeft = 2,
}
