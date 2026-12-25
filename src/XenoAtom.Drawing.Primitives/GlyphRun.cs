// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// Glyphs of one font with one size at their places: what remains of a text when it is drawn. It never changes, and all threads can use it.
/// </summary>
/// <remarks>
/// <para>
/// To draw a glyph, scale its shape by <see cref="Size"/>, and then move its origin to its position. The glyphs are drawn in their order.
/// </para>
/// <para>
/// A run has no colors and knows nothing of the text that it was made from. Writing from the right to the left, marks over letters and
/// vertical lines are only a matter of the positions.
/// </para>
/// </remarks>
public sealed class GlyphRun
{
    private readonly uint[] _glyphs;
    private readonly PointF64[] _positions;
    private readonly int _start;

    // Found when somebody asks. Two threads may both do the work, but they find the same.
    private volatile Extent? _extent;

    /// <summary>Creates a run.</summary>
    /// <param name="source">What gives the shapes of the glyphs.</param>
    /// <param name="size">
    /// The size of the font, in the unit of the positions. For a source whose shapes are not in a square of the size 1, it is simply a scale.
    /// </param>
    /// <param name="glyphs">The numbers of the glyphs in the font. The run keeps a copy.</param>
    /// <param name="positions">
    /// Where the origin of each glyph is, with y pointing down. A glyph with a position that is infinite or <c>NaN</c> is not drawn. The run
    /// keeps a copy.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not above 0, or it is infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentException">There are more or fewer positions than glyphs.</exception>
    public GlyphRun(GlyphSource source, double size, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF64> positions)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!(size > 0 && double.IsFinite(size)))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size must be above 0 and finite.");
        }
        if (glyphs.Length != positions.Length)
        {
            throw new ArgumentException($"There are {glyphs.Length} glyphs, but {positions.Length} positions.", nameof(positions));
        }
        Source = source;
        Size = size;
        Count = glyphs.Length;
        _glyphs = glyphs.ToArray();
        _positions = positions.ToArray();
    }

    private GlyphRun(GlyphRun run, int start, int count)
    {
        Source = run.Source;
        Size = run.Size;
        Count = count;
        _glyphs = run._glyphs;
        _positions = run._positions;
        _start = run._start + start;
    }

    /// <summary>Gets what gives the shapes of the glyphs.</summary>
    public GlyphSource Source { get; }

    /// <summary>Gets the size of the font: the scale from the space of a glyph to the unit of the positions.</summary>
    public double Size { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int Count { get; }

    /// <summary>Gets the numbers of the glyphs in the font.</summary>
    public ReadOnlySpan<uint> Glyphs => _glyphs.AsSpan(_start, Count);

    /// <summary>Gets where the origin of each glyph is.</summary>
    public ReadOnlySpan<PointF64> Positions => _positions.AsSpan(_start, Count);

    /// <summary>
    /// Gets a rectangle around everything that the glyphs draw. This is not the size of a line of text, and it is empty if there is nothing to
    /// see. The source is asked for each glyph the first time.
    /// </summary>
    public RectF64 Bounds => (_extent ??= FindExtent()).Bounds;

    // How far a glyph draws from its origin at most, in the space of a glyph. With this, a renderer can skip most of a long run by the positions.
    internal double ReachOfGlyphs => (_extent ??= FindExtent()).ReachOfGlyphs;

    /// <summary>Returns a part of the run, such as one of its lines. It shares the memory, and its positions stay the same.</summary>
    /// <param name="start">The index of the first glyph.</param>
    /// <param name="count">The number of glyphs.</param>
    /// <exception cref="ArgumentOutOfRangeException">The part is not inside of the run.</exception>
    public GlyphRun Slice(int start, int count)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)start, (uint)Count, nameof(start));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)count, (uint)(Count - start), nameof(count));
        return count == Count ? this : new(this, start, count);
    }

    private Extent FindExtent()
    {
        var bounds = default(RectF64);
        var reach = 0.0;
        var positions = Positions;
        for (var i = 0; i < positions.Length; i++)
        {
            if (positions[i].IsFinite)
            {
                var box = Source.GetBounds(Glyphs[i]);
                bounds = RectF64.Union(bounds, (box * Size).Offset(positions[i] - default(PointF64)));
                var reachOfGlyph = Math.Max(Math.Max(-box.Left, box.Right), Math.Max(-box.Top, box.Bottom));
                if (reachOfGlyph > reach) // Not for NaN
                {
                    reach = reachOfGlyph;
                }
            }
        }
        return new(bounds, reach);
    }

    private sealed class Extent(RectF64 bounds, double reachOfGlyphs)
    {
        public readonly RectF64 Bounds = bounds;
        public readonly double ReachOfGlyphs = reachOfGlyphs;
    }
}
