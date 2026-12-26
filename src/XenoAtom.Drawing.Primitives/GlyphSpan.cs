// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// Glyphs of one font with one size at their places, in memory of the caller: for a text that is new in each frame, such as a counter or a label that moves with
/// its letters. For a text that stays, a <see cref="GlyphRun"/> is faster.
/// </summary>
/// <remarks>
/// <para>
/// The one who draws it copies the glyphs, so the memory is free again after the call. After a change of the memory, make a new span. The default value has no
/// glyphs.
/// </para>
/// <para>
/// A renderer knows a <see cref="GlyphRun"/> again in the next frame, with the places of its images. For a span it looks for the image of each glyph in each frame.
/// The images themselves stay for the next frames in both cases: they belong to the source, the size and the glyph, and not to a run.
/// </para>
/// </remarks>
public readonly ref struct GlyphSpan
{
    /// <summary>Creates a span.</summary>
    /// <param name="source">What gives the shapes of the glyphs.</param>
    /// <param name="size">
    /// The size of the font, in the unit of the positions. For a source whose shapes are not in a square of the size 1, it is simply a scale. With 0,
    /// nothing is drawn.
    /// </param>
    /// <param name="glyphs">The numbers of the glyphs in the font.</param>
    /// <param name="positions">
    /// Where the origin of each glyph is, with y pointing down. A glyph with a position that is infinite or <c>NaN</c> is not drawn.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative, infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentException">There are more or fewer positions than glyphs.</exception>
    public GlyphSpan(GlyphSource source, double size, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF64> positions)
        : this(source, size, glyphs, positions, [])
    {
    }

    /// <summary>Creates a span with glyphs that are turned, such as for a text along a curve.</summary>
    /// <param name="source">What gives the shapes of the glyphs.</param>
    /// <param name="size">
    /// The size of the font, in the unit of the positions. For a source whose shapes are not in a square of the size 1, it is simply a scale. With 0,
    /// nothing is drawn.
    /// </param>
    /// <param name="glyphs">The numbers of the glyphs in the font.</param>
    /// <param name="positions">
    /// Where the origin of each glyph is, with y pointing down. A glyph with a position that is infinite or <c>NaN</c> is not drawn.
    /// </param>
    /// <param name="rotations">How each glyph is turned around its origin, or nothing if no glyph is turned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative, infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentException">There are more or fewer positions than glyphs, or there are rotations, but not one for each glyph.</exception>
    public GlyphSpan(GlyphSource source, double size, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF64> positions, ReadOnlySpan<GlyphRotation> rotations)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!(size >= 0 && double.IsFinite(size)))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size must be finite and not negative.");
        }
        if (glyphs.Length != positions.Length)
        {
            throw new ArgumentException($"There are {glyphs.Length} glyphs, but {positions.Length} positions.", nameof(positions));
        }
        if (!rotations.IsEmpty && glyphs.Length != rotations.Length)
        {
            throw new ArgumentException($"There are {glyphs.Length} glyphs, but {rotations.Length} rotations.", nameof(rotations));
        }
        Source = source;
        Size = Math.Abs(size); // Not -0.0
        Glyphs = glyphs;
        Positions = positions;
        Rotations = rotations.ContainsAnyExcept(default(GlyphRotation)) ? rotations : [];
    }

    internal GlyphSpan(GlyphRun run)
    {
        Source = run.Source;
        Size = run.Size;
        Glyphs = run.Glyphs;
        Positions = run.Positions;
        Rotations = run.Rotations;
        IsVertical = run.IsVertical;
    }

    /// <summary>Gets what gives the shapes of the glyphs.</summary>
    public GlyphSource Source { get; }

    /// <summary>Gets the size of the font: the scale from the space of a glyph to the unit of the positions.</summary>
    public double Size { get; }

    /// <summary>Gets the numbers of the glyphs in the font.</summary>
    public ReadOnlySpan<uint> Glyphs { get; }

    /// <summary>Gets where the origin of each glyph is.</summary>
    public ReadOnlySpan<PointF64> Positions { get; }

    /// <summary>Gets how each glyph is turned around its origin. This is empty if no glyph is turned.</summary>
    public ReadOnlySpan<GlyphRotation> Rotations { get; }

    /// <summary>Gets whether the line goes down, with upright glyphs below each other: see <see cref="GlyphRun.IsVertical"/>.</summary>
    public bool IsVertical { get; init; }

    // From the space of a glyph to the one of the positions. The caller checks the index.
    internal Matrix3x2F64 GetGlyphTransform(int index)
    {
        var position = Positions[index];
        var rotation = Rotations.IsEmpty ? default : Rotations[index];
        var (sin, cos) = (rotation.Sin * Size, rotation.Cos * Size);
        return new(cos, sin, 0 - sin, cos, position.X, position.Y);
    }

    /// <summary>Asks the source for each glyph.</summary>
    /// <param name="reachOfGlyphs">How far a glyph draws from its origin at most, in the space of a glyph. With this, a renderer can skip most of a long run by the positions.</param>
    /// <returns>A rectangle around everything that the glyphs draw. It is empty if there is nothing to see.</returns>
    internal RectF64 FindBounds(out double reachOfGlyphs)
    {
        reachOfGlyphs = 0;
        var bounds = default(RectF64);
        if (Size == 0)
        {
            return bounds; // The points where the glyphs would be are not the bounds of anything
        }
        for (var i = 0; i < Positions.Length; i++)
        {
            var position = Positions[i];
            var rotation = Rotations.IsEmpty ? default : Rotations[i];
            if (position.IsFinite && double.IsFinite(rotation.Sin))
            {
                var box = Source.GetBounds(Glyphs[i]);
                if (!rotation.IsIdentity)
                {
                    box = new Matrix3x2F64(rotation.Cos, rotation.Sin, 0 - rotation.Sin, rotation.Cos, 0, 0).TransformBounds(box);
                }
                bounds = RectF64.Union(bounds, (box * Size).Offset(position - default(PointF64)));
                var reach = Math.Max(Math.Max(-box.Left, box.Right), Math.Max(-box.Top, box.Bottom));
                if (reach > reachOfGlyphs) // Not for NaN
                {
                    reachOfGlyphs = reach;
                }
            }
        }
        return bounds;
    }
}
