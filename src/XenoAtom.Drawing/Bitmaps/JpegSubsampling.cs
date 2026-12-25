// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How many samples a JPEG file has for colors. The brightness always has one for each pixel, because the eye sees it more sharply.</summary>
public enum JpegSubsampling
{
    /// <summary>One sample of the colors for 2 × 2 pixels. The usual choice for photos.</summary>
    Chroma420 = 0,

    /// <summary>One sample of the colors for two pixels side by side.</summary>
    Chroma422 = 1,

    /// <summary>One sample of the colors for each pixel. The choice for screenshots and drawings, whose colored lines and texts stay sharp.</summary>
    Chroma444 = 2,
}
