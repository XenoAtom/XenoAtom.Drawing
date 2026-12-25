// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The order of the three colors in a pixel of the screen, from left to right.</summary>
public enum SubpixelOrder
{
    /// <summary>Nothing is known about it. Text is gray at its edges, which is right for every screen.</summary>
    None = 0,

    /// <summary>Red, green, blue: most screens for a desk.</summary>
    Rgb = 1,

    /// <summary>Blue, green, red.</summary>
    Bgr = 2,
}
