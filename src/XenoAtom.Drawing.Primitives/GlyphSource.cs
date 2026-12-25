// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// Gives the shapes of glyphs: a font with a size, and with everything else that changes how its glyphs look. It is the contract between a
/// library that knows fonts and a renderer that knows none.
/// </summary>
/// <remarks>
/// <para>
/// The numbers of the glyphs are those of the font. Any number is allowed, and one that the font does not have is
/// <see cref="GlyphKind.Empty"/>. The space of a glyph has the unit of the positions of a <see cref="GlyphRun"/>, which already contains the
/// size of the font. Its origin is on the baseline, where the pen is, and y points down: what stands above the baseline is negative.
/// </para>
/// <para>
/// <b>To write a source:</b> it never changes. Another size, another axis of a variable font or another palette is another source. It can be
/// used by several threads at the same time, and for as long as something refers to it, because pictures and caches keep it. A damaged font
/// gives empty glyphs, and no exception.
/// </para>
/// <para>
/// A renderer keeps the pixels of glyphs, with the source as the key. Two sources are equal if they are the same object. If programs can make
/// the same font twice, override <see cref="object.Equals(object)"/> and <see cref="object.GetHashCode"/>, and return <c>true</c> only if all
/// glyphs are the same.
/// </para>
/// </remarks>
public abstract class GlyphSource
{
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
