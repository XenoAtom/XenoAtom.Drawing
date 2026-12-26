// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>A glyph with its place. The lengths are parts of the size of the font: see <see cref="FontInstance.PartsPerEm"/>.</summary>
/// <param name="id">The number of the glyph in the font. 0 is the glyph for a character that the font does not have.</param>
/// <param name="cluster">The place in the text of the characters that the glyph shows.</param>
/// <param name="advance">The distance to the next glyph, to the right, or down in a vertical text.</param>
/// <param name="offsetX">How far to the right of its place the glyph is drawn.</param>
/// <param name="offsetY">How far below its place the glyph is drawn.</param>
internal readonly struct ShapedGlyph(uint id, int cluster, int advance, int offsetX, int offsetY)
{
    public readonly uint Id = id;
    public readonly int Cluster = cluster;
    public readonly int Advance = advance;
    public readonly int OffsetX = offsetX;
    public readonly int OffsetY = offsetY;
}
