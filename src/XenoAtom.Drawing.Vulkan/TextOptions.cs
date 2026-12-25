// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>How the glyphs of a frame are drawn.</summary>
/// <param name="Weight">How much their weight is corrected, from 0 to 1. Without linear light, there is nothing to correct.</param>
/// <param name="Order">The colors in a pixel of the screen, if each one gets a coverage of its own.</param>
internal readonly record struct TextOptions(double Weight, SubpixelOrder Order);
