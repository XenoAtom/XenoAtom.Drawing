// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>How the glyphs of a frame are drawn.</summary>
/// <param name="Weight">How much their weight is corrected, from 0 to 1. Without linear light, there is nothing to correct.</param>
/// <param name="Look">What is done for small ones that are upright.</param>
internal readonly record struct TextOptions(double Weight, GlyphLook Look);

/// <summary>What makes a glyph look different, beside its outline and its size.</summary>
/// <param name="Order">The colors in a pixel of the screen, if each one gets a coverage of its own.</param>
/// <param name="IsFitted">Whether <see cref="GlyphFit"/> changes the outline.</param>
internal readonly record struct GlyphLook(SubpixelOrder Order, bool IsFitted);
