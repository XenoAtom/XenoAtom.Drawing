// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Makes the outline of a stroke for one contour after the other, in a space where the tolerance is the same in all directions.</summary>
/// <remarks>
/// <para>
/// Think of a rib: a line across the stroke, with its middle on the path, that moves along it. What it covers is the stroke, together with
/// the joins and the caps. Here, the rib stops at some places, and between two of them is a piece, a shape with four corners. The outline
/// is the sum of all pieces, each one with the same direction, so nothing that is covered twice can disappear.
/// </para>
/// <para>
/// On the inner side of a bend that is tighter than half of the width, two ribs cross. Their piece is then two triangles, and the second one
/// has the wrong direction. The outline turns it around: it goes through the crossings to the last rib of the bend, back along the ends of
/// the ribs, and through the crossings again. Those are points of the evolute of the curve.
/// </para>
/// <para>
/// The left side is the one with the smaller y for a line in the direction of x. The outline goes along the left side, and comes back on the
/// right one.
/// </para>
/// </remarks>
internal partial struct StrokeOutline
{
    // The cosine of a 16th of a circle.
    private const double LeastArcCos = 0.92387953251128674;

    // Everything that is not a curve gets this part of the tolerance: directions that are nearly equal, and cusps.
    private const double SmallPart = 1.0 / 32;

    // A rib leans at most by 84° against its piece.
    private const double LeastCos = 0.1;

    private readonly double _radius;
    private readonly double _tolerance;
    private readonly double _smallTolerance;
    private readonly double _shortest2;
    private readonly double _shortestLine2;
    private readonly double _arcCos;
    private readonly double _arcSin;
    private readonly double _arcEnd;
    private readonly double _miterCos;
    private readonly LineJoin _join;
    private readonly LineCap _cap;

    private readonly StrokeLists _lists;

    // The ends of the ribs that cross, and where their crossings start in the list of that side. The side is 1 for left, -1 for right.
    private int _bendSide;
    private int _bendStart;
    private PointF64 _crossing;

    // Where the last segment ended, for the next one.
    private PointF64 _end;

    // The last rib, and the piece before it. After a cusp, the rib can be a little behind the end of the segment.
    private PointF64 _point;
    private SizeF64 _tangent;
    private SizeF64 _chord;
    private int _crossedSide;
    private bool _isLine;
    private bool _hasRib;
    private bool _hasPiece;

    // How much the ribs of the curve can still turn around their middle.
    private double _turnLeft;

    // The inner side of a join, until the next piece is known.
    private int _innerSide;

    // The first piece, for the join that closes the contour.
    private SizeF64 _firstTangent;
    private SizeF64 _firstEndTangent;
    private SizeF64 _firstChord;
    private int _firstCrossedSide;
    private bool _isFirstLine;

    public StrokeOutline(in StrokeSpace space, in Stroke stroke)
    {
        double radius = space.Radius, tolerance = space.Tolerance;
        _radius = radius;
        _join = stroke.Join;
        _cap = stroke.Cap;
        _smallTolerance = tolerance * SmallPart;

        // The direction of a shorter line can be a rounding error. It would turn the corner of a closed contour into a long miter, if the end
        // misses the start by the last bit. Control points and the ends of dashes are seldom wrong, and a tiny shape with a wide stroke needs
        // the directions of its curves. So for these, only a much shorter way counts as nothing.
        var shortest = tolerance / 1024;
        _shortestLine2 = shortest * shortest;
        _shortest2 = _shortestLine2 / 1024;
        _tolerance = tolerance - 2 * _smallTolerance - shortest;

        // A miter is 1 / cos(half of the turn) long. A limit without a value makes none.
        var limit = stroke.MiterLimit;
        _miterCos = limit >= 1 ? Math.Max(2 / (limit * limit), 1e-12) : 3;

        // The largest step of a round join whose middle is near enough. An eighth of a circle is the most, because a small circle with four
        // lines has not enough area. The smallest step has the same limit as curves.
        var cosHalf = Math.Max(1 - (tolerance - _smallTolerance) / radius, LeastArcCos);
        var versHalf = Math.Max(1 - cosHalf, 1.2e-9);
        cosHalf = 1 - versHalf;
        var vers = 2 * versHalf * (1 + cosHalf);
        _arcCos = 1 - vers;
        _arcSin = Math.Sqrt(vers * (2 - vers));
        _arcEnd = 1 - vers * (1 + 1e-6);

        _lists = StrokeLists.Rent();
    }

    /// <summary>Gets how many lines a circle has.</summary>
    public readonly double CircleLineCount => 2 * Math.PI / Math.Acos(_arcCos);

    /// <summary>Gets the square of a distance from a control point to an end that counts as nothing.</summary>
    public readonly double Shortest2 => _shortest2;

    public void Free()
    {
        _lists.Return();
    }

    /// <summary>Starts a contour.</summary>
    public void Begin(PointF64 start)
    {
        _lists.Clear();
        _bendSide = 0;
        _innerSide = 0;
        _crossedSide = 0;
        _end = start;
        _point = start;
        _hasRib = false;
        _hasPiece = false;
    }

    /// <summary>Ends an open contour, with a cap at each end.</summary>
    /// <param name="dotTangent">The direction of the cap if nothing has a length.</param>
    public void EndOpen(SizeF64 dotTangent)
    {
        if (!_hasPiece)
        {
            AddDot(dotTangent);
            return;
        }

        EndBend();
        var normal = GetNormal(_tangent);
        var firstNormal = GetNormal(_firstTangent);
        PointF64 firstLeft = _lists.Left[0], firstRight = _lists.Right[0];
        if (_cap == LineCap.Round)
        {
            AddArc(ref _lists.Left, _point, normal, -normal, true);
        }
        else if (_cap == LineCap.Square)
        {
            var length = _tangent * _radius;
            if (_isLine)
            {
                _lists.Left.Peek() += length;
                _lists.Right.Peek() += length;
            }
            else
            {
                _lists.Left.Add(_lists.Left.Peek() + length);
                _lists.Left.Add(_lists.Right.Peek() + length);
            }

            length = _firstTangent * _radius;
            if (_isFirstLine)
            {
                _lists.Left[0] -= length;
                _lists.Right[0] -= length;
            }
        }

        _lists.Left.AddReversed(_lists.Right.AsSpan());
        _lists.Right.Clear();
        if (_cap == LineCap.Round)
        {
            AddArc(ref _lists.Left, firstRight + firstNormal, -firstNormal, firstNormal, true);
        }
        else if (_cap == LineCap.Square && !_isFirstLine)
        {
            var length = _firstTangent * _radius;
            _lists.Left.Add(firstRight - length);
            _lists.Left.Add(firstLeft - length);
        }
    }

    /// <summary>Ends a closed contour, whose last segment ends where the first one starts.</summary>
    /// <param name="dotTangent">The direction of the cap if nothing has a length.</param>
    public void EndClosed(SizeF64 dotTangent)
    {
        if (!_hasPiece)
        {
            AddDot(dotTangent);
            return;
        }

        // A bend that is the whole contour, and turns around a single point: a circle that is smaller than the width. Its second triangles
        // are the circle that the ends of the ribs make.
        var isSmooth = IsSmooth(_firstTangent);
        if (isSmooth && _bendSide != 0 && _bendStart == 1)
        {
            ref var side = ref GetSide(_bendSide);
            if (side.Count == 2)
            {
                side.Clear();
                side.AddReversed(_lists.Bend.AsSpan());
                _bendSide = 0;
            }
        }

        if (isSmooth)
        {
            // The first point of each side is there already.
            EndBend();
            _lists.Left.RemoveLast();
            _lists.Right.RemoveLast();
        }
        else
        {
            var needsStart = AddOuterJoin(_firstTangent, _isFirstLine);
            ref var outer = ref GetSide(-_innerSide);
            if (needsStart)
            {
                outer.RemoveLast();
            }
            else
            {
                RemoveFirst(ref outer);
            }

            ref var inner = ref GetSide(_innerSide);
            if (TryGetInnerCorner(ref inner, _firstTangent, _firstChord, _firstEndTangent, _firstCrossedSide, out var corner))
            {
                inner.Peek() = corner;
                RemoveFirst(ref inner);
            }
            else
            {
                inner.Add(_point);
            }
        }
        _lists.Right.AsSpan().Reverse();

        // The last point takes the place of the first one, because the contour is closed.
        static void RemoveFirst(ref UnsafeList<PointF64> list)
        {
            list[0] = list.Peek();
            list.RemoveLast();
        }
    }

    /// <summary>Gives the outline to a sink, after the end of a contour. A closed contour has two outlines.</summary>
    public readonly void Write<TSink>(in StrokeSpace space, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        Write(_lists.Left.AsSpan(), space, ref sink);
        Write(_lists.Right.AsSpan(), space, ref sink);
    }

    private static void Write<TSink>(Span<PointF64> points, in StrokeSpace space, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        if (points.Length < 3)
        {
            return;
        }
        if (space.HasAfter)
        {
            space.After.Transform(points, points);
        }
        sink.BeginContour(points[0]);
        sink.AddLines(points[1..]);
        sink.EndContour(true);
    }

    /// <summary>Adds a line, except if it is too short to have a direction.</summary>
    /// <param name="end">Where it ends.</param>
    /// <param name="isPart">Whether it is a part of a longer line, whose direction is known.</param>
    public void AddLine(PointF64 end, bool isPart)
    {
        var chord = end - _end;
        var length2 = chord.LengthSquared;
        if (length2 <= (isPart ? _shortest2 : _shortestLine2))
        {
            return;
        }
        var tangent = chord * (1 / Math.Sqrt(length2));
        StartSegment(tangent, true);
        AddPiece(end, tangent, true);
        _end = end;
    }

    // ---- The pieces ----

    private void StartSegment(SizeF64 tangent, bool isLine)
    {
        if (!_hasRib)
        {
            var normal = GetNormal(tangent);
            _lists.Left.Add(_point + normal);
            _lists.Right.Add(_point - normal);
            _tangent = tangent;
            _firstTangent = tangent;
            _isFirstLine = isLine;
            _hasRib = true;
        }
        else if (!IsSmooth(tangent))
        {
            AddOuterJoin(tangent, isLine);
            _tangent = tangent;
        }
    }

    // Whether a direction is so near to the last one that the same rib is good for both. A thin stroke does not show a large angle either, but
    // the piece that follows needs a rib that crosses it.
    private readonly bool IsSmooth(SizeF64 tangent)
    {
        var turn = Math.Abs(SizeF64.Cross(_tangent, tangent));
        return turn <= LeastCos && _radius * turn <= _smallTolerance && SizeF64.Dot(_tangent, tangent) > 0;
    }

    // The outer side of a join. Returns whether the first point of the next segment is there too: a miter between two lines needs only one point.
    private bool AddOuterJoin(SizeF64 tangent, bool isLine)
    {
        EndBend();
        var isLeft = SizeF64.Cross(_tangent, tangent) >= 0;
        _innerSide = isLeft ? -1 : 1;
        ref var outer = ref GetSide(-_innerSide);
        SizeF64 from = GetNormal(_tangent), to = GetNormal(tangent);
        if (!isLeft)
        {
            from = -from;
            to = -to;
        }

        // 1 + the cosine of the turn. The sum of both directions keeps its digits when they are nearly opposite, and the dot product does not.
        var cos1 = (_tangent + tangent).LengthSquared * 0.5;
        if (_join == LineJoin.Miter && cos1 >= _miterCos)
        {
            var corner = _point + (from + to) * (1 / cos1);
            if (_isLine)
            {
                outer.Peek() = corner;
            }
            else
            {
                outer.Add(corner);
            }
            if (isLine)
            {
                return false;
            }
        }
        else if (_join == LineJoin.Round)
        {
            AddArc(ref outer, _point, from, to, isLeft);
        }
        outer.Add(_point + to);
        return true;
    }

    // The points between two ends of an arc. The angle is at most half of a circle.
    private readonly void AddArc(ref UnsafeList<PointF64> list, PointF64 center, SizeF64 from, SizeF64 to, bool isClockwise)
    {
        var sin = isClockwise ? _arcSin : -_arcSin;
        var end = _arcEnd * _radius * _radius;
        for (var i = 0; i < PathFlattener.MaxLinesPerCurve && SizeF64.Dot(from, to) < end; i++)
        {
            from = new SizeF64(from.Width * _arcCos - from.Height * sin, from.Width * sin + from.Height * _arcCos);
            list.Add(center + from);
        }
    }

    // The piece from the last rib to a new one.
    private void AddPiece(PointF64 end, SizeF64 tangent, bool isLine)
    {
        var chord = end - _point;
        if (!(SizeF64.Dot(chord, _tangent) >= 0 && SizeF64.Dot(chord, tangent) >= 0))
        {
            // Only possible when the rib is behind. The way is then tiny, and would give the piece the wrong direction.
            end = _point;
            chord = default;
        }
        var normal = GetNormal(tangent);

        // The ribs cross on the inner side if both reach the crossing.
        var crossedSide = 0;
        var crossing = default(PointF64);
        var turn = SizeF64.Cross(_tangent, tangent);
        if (turn != 0)
        {
            var reach = _radius * Math.Abs(turn);
            var distance = SizeF64.Dot(chord, tangent);
            if (distance < reach && SizeF64.Dot(chord, _tangent) < reach)
            {
                crossedSide = turn > 0 ? -1 : 1;
                crossing = _point + GetNormal(_tangent) * (crossedSide * Math.Max(0, distance / reach));
            }
        }

        if (_innerSide != 0)
        {
            ref var inner = ref GetSide(_innerSide);
            if (TryGetInnerCorner(ref inner, _tangent, chord, tangent, crossedSide, out var corner))
            {
                inner.Peek() = corner;
            }
            else
            {
                // Through the middle of the rib, the inner side is the sum of both segments.
                inner.Add(_point);
                inner.Add(_point + GetNormal(_tangent) * _innerSide);
            }
            _innerSide = 0;
        }

        if (crossedSide != _bendSide)
        {
            EndBend();
            if (crossedSide != 0)
            {
                ref var side = ref GetSide(crossedSide);
                _bendSide = crossedSide;
                _bendStart = side.Count;
                _lists.Bend.Clear();
                _lists.Bend.Add(side.Peek());
            }
        }

        if (crossedSide != 1)
        {
            _lists.Left.Add(end + normal);
        }
        if (crossedSide != -1)
        {
            _lists.Right.Add(end - normal);
        }
        if (crossedSide != 0)
        {
            ref var side = ref GetSide(crossedSide);
            if (side.Count == _bendStart || (side.Peek() - crossing).LengthSquared > _smallTolerance * _smallTolerance)
            {
                side.Add(crossing);
            }
            _crossing = crossing;
            _lists.Bend.Add(end + normal * crossedSide);
        }

        if (!_hasPiece)
        {
            _hasPiece = true;
            _firstChord = chord;
            _firstEndTangent = tangent;
            _firstCrossedSide = crossedSide;
        }
        _point = end;
        _tangent = tangent;
        _chord = chord;
        _crossedSide = crossedSide;
        _isLine = isLine;
    }

    // The last rib of a bend is reached: go back along the ends of the ribs, and again through the crossings.
    private void EndBend()
    {
        if (_bendSide == 0)
        {
            return;
        }
        ref var side = ref GetSide(_bendSide);
        if (side.Peek() != _crossing)
        {
            // Not all crossings are there, but the last rib has to go through its own.
            side.Add(_crossing);
        }
        var crossingCount = side.Count - _bendStart;
        side.AddReversed(_lists.Bend.AsSpan());
        side.Repeat(_bendStart, crossingCount);
        side.Add(_lists.Bend.Peek());
        _bendSide = 0;
    }

    // Finds where the inner edges of two pieces meet. Going there directly, and not through the middle of the rib, takes away the part that
    // both pieces cover. It must not take away more, so each piece only gives the half that is nearer to the join.
    private readonly bool TryGetInnerCorner(ref UnsafeList<PointF64> side, SizeF64 startTangent, SizeF64 nextChord, SizeF64 nextTangent, int nextCrossedSide, out PointF64 corner)
    {
        corner = default;
        if (_crossedSide == _innerSide || nextCrossedSide == _innerSide)
        {
            return false;
        }

        // All relative to the point of the join. The edges go from a to b, and from c to d.
        SizeF64 a = side[side.Count - 2] - _point, b = side.Peek() - _point;
        SizeF64 c = GetNormal(startTangent) * _innerSide, d = nextChord + GetNormal(nextTangent) * _innerSide;
        SizeF64 first = b - a, second = d - c;
        var cross = SizeF64.Cross(first, second);
        var onFirst = SizeF64.Cross(c - a, second) / cross;
        var onSecond = SizeF64.Cross(c - a, first) / cross;
        if (!(onFirst >= 0 && onFirst <= 1 && onSecond >= 0 && onSecond <= 1))
        {
            return false;
        }

        // Everything that belongs to the other piece, and the corner, has to be on this side of the middle.
        var meeting = a + first * onFirst;
        double middle = -0.5 * _chord.LengthSquared, nextMiddle = 0.5 * nextChord.LengthSquared;
        corner = _point + meeting;
        return SizeF64.Dot(a, _chord) <= middle && SizeF64.Dot(meeting, _chord) >= middle && SizeF64.Dot(c, _chord) >= middle
               && SizeF64.Dot(d, nextChord) >= nextMiddle && SizeF64.Dot(meeting, nextChord) <= nextMiddle && SizeF64.Dot(b, nextChord) <= nextMiddle;
    }

    // A contour without a length.
    private void AddDot(SizeF64 tangent)
    {
        SizeF64 along = tangent * _radius, normal = GetNormal(tangent);
        if (_cap == LineCap.Round)
        {
            _lists.Left.Add(_point + normal);
            AddArc(ref _lists.Left, _point, normal, -normal, true);
            _lists.Left.Add(_point - normal);
            AddArc(ref _lists.Left, _point, -normal, normal, true);
        }
        else if (_cap == LineCap.Square)
        {
            _lists.Left.Add(_point + normal - along);
            _lists.Left.Add(_point + normal + along);
            _lists.Left.Add(_point - normal + along);
            _lists.Left.Add(_point - normal - along);
        }
    }

    private readonly SizeF64 GetNormal(SizeF64 tangent) => new(tangent.Height * _radius, -tangent.Width * _radius);

    private readonly ref UnsafeList<PointF64> GetSide(int side) => ref side > 0 ? ref _lists.Left : ref _lists.Right;
}
