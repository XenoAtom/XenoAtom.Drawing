// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a whole text can be drawn to. A library for text calls it, and the <c>PictureRecorder</c> of <c>XenoAtom.Drawing</c> is one.</summary>
/// <remarks>
/// <para>What comes later is drawn over what came before.</para>
/// <para>Later versions can add members to this interface. They have a body that uses the ones of today, so a target of today still compiles and works.</para>
/// </remarks>
public interface ITextTarget
{
    /// <summary>Draws glyphs of one font with one color.</summary>
    /// <param name="glyphs">The glyphs with their places.</param>
    /// <param name="color">The color. Glyphs that have colors of their own keep them.</param>
    /// <param name="transform">The matrix from the space of the places to the one of the target.</param>
    void DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform);

    /// <summary>Fills a rectangle, such as a line below the text.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="color">The color.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the target.</param>
    void FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform);
}
