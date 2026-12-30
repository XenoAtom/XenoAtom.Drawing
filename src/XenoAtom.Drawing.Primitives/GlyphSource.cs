// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// Gives the shapes of glyphs: a font, with everything except the size that changes how its glyphs look. It is the contract between a library
/// that knows fonts and a renderer that knows none.
/// </summary>
/// <remarks>
/// <para>
/// The numbers of the glyphs are those of the font. Any number is allowed, and one that the font does not have is
/// <see cref="GlyphKind.Empty"/>. Glyph 0 is a normal glyph, the box for a missing character, and is drawn.
/// </para>
/// <para>
/// In the space of a glyph, the square of the font (the em) has the size 1, and <see cref="GlyphRun.Size"/> scales it. The origin is on the
/// baseline, where the pen is, and y points down: what stands above the baseline is negative.
/// </para>
/// <para>
/// <b>To write a source:</b> it never changes. Other axes of a variable font or another palette are another source, and another size is not. It
/// can be used by several threads at the same time, and for as long as something refers to it. A damaged font gives empty glyphs, and no
/// exception. A renderer asks for the outlines of thousands of glyphs, so a source that gives one again allocates nothing for it.
/// </para>
/// <para>
/// <b>To draw from a source:</b> its identity is its reference. A cache of pixels has the source and the whole scale of a glyph on the screen in
/// its key. It holds the source weakly, because a source can keep the file of a font open.
/// </para>
/// </remarks>
public abstract class GlyphSource
{
    /// <summary>
    /// Gets the height of the letter x as a part of the size, such as 0.5. With it, a renderer can make small text sharp: it moves the tops of the
    /// small letters to whole pixels. The default is 0, which means that the source does not know it. Then, nothing is moved.
    /// </summary>
    public virtual double XHeightEm => 0;

    /// <summary>
    /// Gets the height of the letter H as a part of the size, such as 0.7, or 0 if the source does not know it. If the flat letters of a font,
    /// such as T and E, are all a little lower than its H, as in one with round ends, this is their height.
    /// </summary>
    public virtual double CapHeightEm => 0;

    /// <summary>Returns what there is for a glyph.</summary>
    /// <param name="glyph">The number of the glyph in the font.</param>
    public abstract GlyphKind GetKind(uint glyph);

    /// <summary>Returns a rectangle in the space of the glyph that contains everything it draws. It may be larger than needed.</summary>
    /// <param name="glyph">The number of the glyph in the font.</param>
    /// <returns>The rectangle. It is empty if there is nothing to draw.</returns>
    public abstract RectF64 GetBounds(uint glyph);

    /// <summary>Adds the outline of a glyph to a path. It is filled with <see cref="FillRule.NonZero"/>.</summary>
    /// <param name="glyph">The number of the glyph in the font.</param>
    /// <param name="builder">Gets closed contours in the space of the glyph. What is in it already stays.</param>
    /// <returns>
    /// <c>false</c> if the glyph has no outline. Then nothing is added. A <see cref="GlyphKind.Painting"/> can have one too, for a stroke or a clip.
    /// </returns>
    public abstract bool TryGetOutline(uint glyph, PathBuilder builder);

    /// <summary>Draws a glyph that is a <see cref="GlyphKind.Painting"/>, step by step. All calls come before the method returns.</summary>
    /// <param name="glyph">The number of the glyph in the font.</param>
    /// <param name="painter">What draws it.</param>
    /// <returns><c>false</c> if the glyph is not a painting. Then the painter gets no call.</returns>
    public virtual bool TryPaint(uint glyph, IGlyphPainter painter) => false;
}
