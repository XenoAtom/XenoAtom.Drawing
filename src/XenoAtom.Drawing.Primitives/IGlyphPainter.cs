// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Draws a glyph that has colors of its own. A <see cref="GlyphSource"/> calls it.</summary>
/// <remarks>
/// <para>
/// It can draw everything that a color font contains: layers of outlines, bitmaps, and the graphs of version 1 of the table <c>COLR</c>. The
/// painter has a stack of transforms, clips and groups. Each <c>Push</c> has its <c>Pop</c>, in the right order, also when the font is
/// damaged. The source limits how deep they go and how many calls there are.
/// </para>
/// <para>
/// Coordinates are in the space that all transforms on the stack make together, the last one first. Without any, that is the space of the
/// glyph. A fill covers everything inside of all clips of its group. Something limits every fill: a clip in its group or around it.
/// </para>
/// <para>
/// The gradients of color fonts change in linear light, with colors that are multiplied by their alpha before. What is drawn is blended as the
/// painter blends everything else.
/// </para>
/// <para>What a method gets by span is only valid during the call.</para>
/// <para>Later versions can add members to this interface. They have a body that uses the ones of today, so a painter of today still compiles and works.</para>
/// </remarks>
public interface IGlyphPainter
{
    /// <summary>Changes the space of what follows.</summary>
    /// <param name="transform">Goes from the new space to the one before.</param>
    void PushTransform(in Matrix3x2F64 transform);

    /// <summary>Goes back to the space before the last <see cref="PushTransform"/>.</summary>
    void PopTransform();

    /// <summary>Limits what follows to the inside of an outline.</summary>
    /// <param name="outline">The outline in the current space, with the rule <see cref="FillRule.NonZero"/>. The painter can keep it.</param>
    void PushClip(GeometryPath outline);

    /// <summary>Limits what follows to a rectangle.</summary>
    /// <param name="rect">The rectangle in the current space.</param>
    void PushClip(RectF64 rect);

    /// <summary>Removes the last clip.</summary>
    void PopClip();

    /// <summary>
    /// Starts a group: a layer without content, which gets everything until its <see cref="PopGroup"/>. The clips around it wait until then:
    /// they apply once, to the whole group. Otherwise, a pixel that is half inside of a clip would be cut twice.
    /// </summary>
    void PushGroup();

    /// <summary>Ends a group, and puts it on what was drawn before it in the group around.</summary>
    /// <param name="mode">
    /// How. Inside of the clips around the group, it changes everything that is there, also where the group is transparent:
    /// <see cref="BlendMode.SourceIn"/> removes what the group does not cover.
    /// </param>
    void PopGroup(BlendMode mode);

    /// <summary>Fills with a color.</summary>
    /// <param name="color">The color.</param>
    void Fill(GlyphColor color);

    /// <summary>Fills with a gradient whose colors change along a line, and are the same across it.</summary>
    /// <param name="start">Where offset 0 is.</param>
    /// <param name="end">Where offset 1 is. It is another point than <paramref name="start"/>.</param>
    /// <param name="colors">The colors.</param>
    void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors);

    /// <summary>Fills with a gradient between two circles, as SVG and HTML have it.</summary>
    /// <param name="startCenter">The center of the circle at offset 0.</param>
    /// <param name="startRadius">Its radius, not negative.</param>
    /// <param name="endCenter">The center of the circle at offset 1.</param>
    /// <param name="endRadius">Its radius, not negative.</param>
    /// <param name="colors">The colors. Where two circles go through a point, the one with the larger offset counts. Points without any stay as they are.</param>
    void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors);

    /// <summary>Fills with a gradient that turns around a point.</summary>
    /// <param name="center">The point.</param>
    /// <param name="startAngle">Where offset 0 is, in radians from the direction of x, clockwise if y points down.</param>
    /// <param name="endAngle">Where offset 1 is. It can be smaller: the colors then turn the other way.</param>
    /// <param name="colors">The colors. A point has the angle from 0 to 2π, and no other one.</param>
    void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors);

    /// <summary>
    /// Draws a bitmap. A font can have it in several sizes. The source gives the largest one, because it does not know the scale on the screen,
    /// and the painter makes it smaller.
    /// </summary>
    /// <param name="bitmap">The bitmap, and where it goes.</param>
    void DrawBitmap(in GlyphBitmap bitmap);
}
