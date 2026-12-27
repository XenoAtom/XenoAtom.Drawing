// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How many samples an image or a video has for its two color differences. The brightness always has one for each pixel.</summary>
public enum ChromaSubsampling : byte
{
    /// <summary>One sample for 2 × 2 pixels, as nearly all photos and videos have it.</summary>
    Chroma420 = 0,

    /// <summary>One sample for two pixels side by side.</summary>
    Chroma422 = 1,

    /// <summary>One sample for each pixel.</summary>
    Chroma444 = 2,
}
