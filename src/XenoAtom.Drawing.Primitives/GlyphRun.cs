// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>
/// Glyphs of one font with one size at their places: what remains of a text when it is drawn. It never changes, and all threads can use it.
/// </summary>
/// <remarks>
/// <para>
/// To draw a glyph, scale its shape by <see cref="Size"/>, turn it by its rotation if it has one, and then move its origin to its position.
/// <see cref="GetGlyphTransform"/> gives all of this as one matrix. The glyphs are drawn in their order. A paint goes over the whole run, and
/// does not turn with a glyph.
/// </para>
/// <para>
/// A run has no colors. Writing from the right to the left, marks over letters and vertical lines are only a matter of the positions. It can
/// have the text that it was made from, for a target that keeps this text, such as a file in which somebody can search. To draw the glyphs,
/// nobody needs it.
/// </para>
/// </remarks>
public sealed class GlyphRun
{
    // How exact the outlines are cut for the gaps of a line, as a part of the size. Nobody sees a gap that is so much wider.
    private const double InkTolerance = 1.0 / 1024;

    private readonly uint[] _glyphs;
    private readonly PointF64[] _positions;
    private readonly GlyphRotation[]? _rotations;
    private readonly TextRange[]? _clusters;
    private readonly int _start;

    // Found when somebody asks. Two threads may both do the work, but they find the same.
    private volatile Extent? _extent;

    /// <summary>Creates a run.</summary>
    /// <param name="source">What gives the shapes of the glyphs.</param>
    /// <param name="size">
    /// The size of the font, in the unit of the positions. For a source whose shapes are not in a square of the size 1, it is simply a scale. With 0,
    /// nothing is drawn.
    /// </param>
    /// <param name="glyphs">The numbers of the glyphs in the font. The run keeps a copy.</param>
    /// <param name="positions">
    /// Where the origin of each glyph is, with y pointing down. A glyph with a position that is infinite or <c>NaN</c> is not drawn. The run
    /// keeps a copy.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative, infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentException">There are more or fewer positions than glyphs.</exception>
    public GlyphRun(GlyphSource source, double size, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF64> positions)
        : this(source, size, glyphs, positions, [])
    {
    }

    /// <summary>Creates a run with glyphs that are turned, such as for a text along a curve.</summary>
    /// <param name="source">What gives the shapes of the glyphs.</param>
    /// <param name="size">
    /// The size of the font, in the unit of the positions. For a source whose shapes are not in a square of the size 1, it is simply a scale. With 0,
    /// nothing is drawn.
    /// </param>
    /// <param name="glyphs">The numbers of the glyphs in the font. The run keeps a copy.</param>
    /// <param name="positions">
    /// Where the origin of each glyph is, with y pointing down. A glyph with a position that is infinite or <c>NaN</c> is not drawn. The run
    /// keeps a copy.
    /// </param>
    /// <param name="rotations">How each glyph is turned around its origin, or nothing if no glyph is turned. The run keeps a copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative, infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentException">There are more or fewer positions than glyphs, or there are rotations, but not one for each glyph.</exception>
    public GlyphRun(GlyphSource source, double size, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF64> positions, ReadOnlySpan<GlyphRotation> rotations)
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
        Count = glyphs.Length;
        _glyphs = glyphs.ToArray();
        _positions = positions.ToArray();
        _rotations = rotations.ContainsAnyExcept(default(GlyphRotation)) ? rotations.ToArray() : null;
    }

    /// <summary>Creates a run that has the text that it was made from.</summary>
    /// <param name="source">What gives the shapes of the glyphs.</param>
    /// <param name="size">
    /// The size of the font, in the unit of the positions. For a source whose shapes are not in a square of the size 1, it is simply a scale. With 0,
    /// nothing is drawn.
    /// </param>
    /// <param name="glyphs">The numbers of the glyphs in the font. The run keeps a copy.</param>
    /// <param name="positions">
    /// Where the origin of each glyph is, with y pointing down. A glyph with a position that is infinite or <c>NaN</c> is not drawn. The run
    /// keeps a copy.
    /// </param>
    /// <param name="rotations">How each glyph is turned around its origin, or nothing if no glyph is turned. The run keeps a copy.</param>
    /// <param name="text">The text. Several runs can have parts of the same one.</param>
    /// <param name="clusters">The part of the text that each glyph shows, as <see cref="Clusters"/> says. The run keeps a copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative, infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentException">
    /// There are more or fewer positions or clusters than glyphs, or there are rotations, but not one for each glyph. Or a cluster is not a part
    /// of the text.
    /// </exception>
    public GlyphRun(
        GlyphSource source, double size, ReadOnlySpan<uint> glyphs, ReadOnlySpan<PointF64> positions, ReadOnlySpan<GlyphRotation> rotations, string text,
        ReadOnlySpan<TextRange> clusters)
        : this(source, size, glyphs, positions, rotations)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (glyphs.Length != clusters.Length)
        {
            throw new ArgumentException($"There are {glyphs.Length} glyphs, but {clusters.Length} clusters.", nameof(clusters));
        }
        foreach (var cluster in clusters)
        {
            if (!(cluster.Start >= 0 && cluster.Start <= cluster.End && cluster.End <= text.Length))
            {
                throw new ArgumentException($"The cluster from {cluster.Start} to {cluster.End} is not a part of a text with the length {text.Length}.", nameof(clusters));
            }
        }
        Text = text;
        _clusters = clusters.ToArray();
    }

    private GlyphRun(GlyphRun run, int start, int count)
    {
        Source = run.Source;
        Size = run.Size;
        Count = count;
        _glyphs = run._glyphs;
        _positions = run._positions;
        _start = run._start + start;

        // A part without a turned glyph is like a run that never had one, so a renderer draws it in the same way.
        _rotations = run._rotations is { } rotations && rotations.AsSpan(_start, count).ContainsAnyExcept(default(GlyphRotation)) ? rotations : null;
        Text = run.Text;
        IsVertical = run.IsVertical;
        _clusters = run._clusters;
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

    /// <summary>Gets how each glyph is turned around its origin. This is empty if no glyph of the run is turned, as in most texts, also if the run is a slice of one with turned glyphs.</summary>
    public ReadOnlySpan<GlyphRotation> Rotations => _rotations is null ? [] : _rotations.AsSpan(_start, Count);

    /// <summary>
    /// Gets the text that the run was made from, or null if it has none. It can be longer than what the glyphs show, such as the whole paragraph
    /// for one of its lines. <see cref="Clusters"/> has their parts of it.
    /// </summary>
    public string? Text { get; }

    /// <summary>Gets the part of <see cref="Text"/> that each glyph shows. This is empty if the run has no text.</summary>
    /// <remarks>
    /// <para>Glyphs that show characters together have the same part, such as a letter and its marks. The one of a ligature has several characters.</para>
    /// <para>
    /// The parts are in the order of the glyphs, which is not always the one of the text: from right to left, they go backwards. A glyph that is not in
    /// the text, such as a hyphen at the end of a line, has a part without a length.
    /// </para>
    /// <para>
    /// The parts of a <see cref="Slice"/> are still those of the whole text. If it is cut between two glyphs with the same part, both slices have
    /// this part.
    /// </para>
    /// </remarks>
    public ReadOnlySpan<TextRange> Clusters => _clusters is null ? [] : _clusters.AsSpan(_start, Count);

    /// <summary>
    /// Gets whether the line goes down, with upright glyphs below each other. The places say where they are, in both cases. But a renderer moves the glyphs of
    /// small text to whole pixels across the line and to parts of a pixel along it, because there the distances matter.
    /// </summary>
    public bool IsVertical { get; init; }

    // The one test that a renderer needs for a run whose glyphs are not turned.
    internal bool HasRotations => _rotations is not null;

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

    /// <summary>Gets the matrix from the space of a glyph to the one of the positions: its size, its rotation and its position.</summary>
    /// <param name="index">The index of the glyph in this run.</param>
    /// <returns>The matrix. If one of its numbers is infinite or <c>NaN</c>, the glyph is not drawn.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There is no such glyph.</exception>
    public Matrix3x2F64 GetGlyphTransform(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count, nameof(index));
        var position = Positions[index];
        var rotation = _rotations is null ? default : Rotations[index];
        var (sin, cos) = (rotation.Sin * Size, rotation.Cos * Size);
        return new(cos, sin, 0 - sin, cos, position.X, position.Y);
    }

    /// <summary>Finds where the ink of the glyphs lies between two heights, such as for an underline with gaps around the descenders.</summary>
    /// <remarks>
    /// <para>
    /// Each glyph gives one part, from its ink on the left to its ink on the right, so a line does not go on inside of a letter such as g. A glyph that has
    /// colors of its own counts with its <see cref="GlyphSource.GetBounds"/>. Parts that touch each other are joined. How much room a line leaves
    /// beside them is up to the caller.
    /// </para>
    /// <para>In a vertical run (<see cref="IsVertical"/>), the two heights are places from left to right, and the parts go from top to bottom.</para>
    /// <para>This reads the outlines again in each call. Call it when a line of text is made, and not for each frame.</para>
    /// </remarks>
    /// <param name="top">The upper edge of the line, in the unit of the positions. It can be infinite.</param>
    /// <param name="bottom">The lower edge. If it is not below the upper one, there are no parts.</param>
    /// <param name="destination">Where the parts are written, from left to right. If it is too short, it gets the first ones.</param>
    /// <returns>
    /// The number of parts. It is larger than the length of <paramref name="destination"/> when that is too short: call the method again with a longer one.
    /// </returns>
    public int GetInk(double top, double bottom, Span<(double Start, double End)> destination)
    {
        if (!(top < bottom) || Size == 0)
        {
            return 0;
        }

        // A vertical line becomes a horizontal one, if x and y change their places.
        var toLine = IsVertical ? new Matrix3x2F64(0, 1, 1, 0, 0, 0) : Matrix3x2F64.Identity;
        var parts = new UnsafeList<(double Start, double End)>();
        var outline = new PathBuilder();
        for (var i = 0; i < Count; i++)
        {
            var transform = GetGlyphTransform(i) * toLine;
            var bounds = Source.GetBounds(Glyphs[i]);
            if (!transform.IsFinite || bounds.IsEmpty)
            {
                continue;
            }
            bounds = transform.TransformBounds(bounds);
            if (!(bounds.Top < bottom && bounds.Bottom > top))
            {
                continue;
            }
            var ink = new InkFinder(top, bottom) { Start = bounds.Left, End = bounds.Right };
            if (Source.GetKind(Glyphs[i]) == GlyphKind.Outline && Source.TryGetOutline(Glyphs[i], outline.Clear()))
            {
                (ink.Start, ink.End) = (double.PositiveInfinity, double.NegativeInfinity);
                PathFlattener.Flatten(outline, transform, Math.Max(Size * InkTolerance, double.Epsilon), new(double.NegativeInfinity, top, double.PositiveInfinity, bottom), ref ink);
            }
            if (ink.Start < ink.End)
            {
                parts.Add((ink.Start, ink.End));
            }
        }

        // Glyphs can be in any order, and marks stand over other glyphs.
        parts.AsSpan().Sort(static (left, right) => left.Start.CompareTo(right.Start));
        var count = 0;
        for (var i = 0; i < parts.Count;)
        {
            var (start, end) = parts[i++];
            while (i < parts.Count && parts[i].Start <= end)
            {
                end = Math.Max(end, parts[i++].End);
            }
            if (count < destination.Length)
            {
                destination[count] = (start, end);
            }
            count++;
        }
        return count;
    }

    private Extent FindExtent()
    {
        if (Size == 0)
        {
            return new(default, 0); // The points where the glyphs would be are not the bounds of anything
        }
        var bounds = default(RectF64);
        var reach = 0.0;
        var positions = Positions;
        for (var i = 0; i < positions.Length; i++)
        {
            var rotation = _rotations is null ? default : Rotations[i];
            if (positions[i].IsFinite && double.IsFinite(rotation.Sin))
            {
                var box = Source.GetBounds(Glyphs[i]);
                if (!rotation.IsIdentity)
                {
                    box = new Matrix3x2F64(rotation.Cos, rotation.Sin, 0 - rotation.Sin, rotation.Cos, 0, 0).TransformBounds(box);
                }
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

    // Takes the lines of an outline, and finds how far those between two heights go to the left and to the right.
    private struct InkFinder(double top, double bottom) : ILineSink
    {
        private PointF64 _first;
        private PointF64 _last;

        public double Start;
        public double End;

        public void BeginContour(PointF64 start) => _first = _last = start;

        public void AddLines(scoped ReadOnlySpan<PointF64> points)
        {
            foreach (var point in points)
            {
                Add(_last, point);
                _last = point;
            }
        }

        public void EndContour(bool isClosed) => Add(_last, _first); // A contour that is filled is closed.

        private void Add(PointF64 from, PointF64 to)
        {
            var (upper, lower) = from.Y <= to.Y ? (from, to) : (to, from);
            if (upper.Y >= bottom || lower.Y <= top)
            {
                return; // Also one that only touches an edge.
            }
            var first = upper.Y < top ? GetX(top) : upper.X;
            var last = lower.Y > bottom ? GetX(bottom) : lower.X;
            Start = Math.Min(Start, Math.Min(first, last));
            End = Math.Max(End, Math.Max(first, last));

            double GetX(double y) => upper.X + (lower.X - upper.X) * ((y - upper.Y) / (lower.Y - upper.Y));
        }
    }

    private sealed class Extent(RectF64 bounds, double reachOfGlyphs)
    {
        public readonly RectF64 Bounds = bounds;
        public readonly double ReachOfGlyphs = reachOfGlyphs;
    }
}
