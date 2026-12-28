// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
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
/// <para>
/// A view hides pieces. Because the outline is a sum, it can stop at a rib between them, and go on at another one, and nothing changes where
/// somebody sees it. But a join decides where the edges of both of its segments end. So the first piece of a hidden segment stays if somebody
/// sees the one before it, and the last piece if somebody sees the next one. Then all edges in the view have the ends that they have without
/// one. A closed contour starts in the middle of such a part. That one is left out at first, and is the last one in a second round.
/// </para>
/// <para>
/// What most segments need is always inlined, because NativeAOT has no profile that tells it, and that of the JIT can be wrong: lines and
/// curves share these methods, and after many lines, it takes the calls for curves for rare ones. Curves were up to 60 % slower then.
/// <see cref="AddPiece"/> stays a call: inlined, it makes 4 KB more code, and nothing is faster.
/// </para>
/// </remarks>
internal partial struct StrokeOutline
{
    /// <summary>The longest miter, in radii of the stroke, for any limit.</summary>
    public const double LargestMiter = 1.5e6;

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

    // The start of the contour, what is at the start of this part of it, and whether some of it is hidden.
    private PointF64 _start;
    private LineCap _startCap;
    private bool _isClosed;
    private bool _isCut;
    private bool _isSecondRound;

    // The last rib, and the piece before it. After a cusp, the rib can be a little behind the end of the segment.
    private PointF64 _point;
    private SizeF64 _tangent;
    private SizeF64 _chord;
    private SizeF64 _chordTangent;
    private int _crossedSide;
    private bool _isLine;
    private bool _hasRib;
    private bool _hasPiece;

    // The hidden segment that ends at the last rib, if there is no piece yet, and the direction before it. A curve is in the lists, and its pieces
    // are hidden from this one on.
    private HiddenSegment _hidden;
    private PointF64 _hiddenStart;
    private SizeF64 _hiddenTangent;
    private int _hiddenPiece;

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

    public StrokeOutline(in StrokeSpace space, in Stroke stroke, StrokeLists lists)
    {
        double radius = space.Radius, tolerance = space.Tolerance;
        _radius = radius;
        _join = stroke.Join;
        _cap = stroke.Cap;
        _smallTolerance = tolerance * SmallPart;

        // The direction of a shorter line can be a rounding error. It would turn the corner of a closed contour into a long miter, if the end
        // misses the start by the last bit. Control points and the ends of dashes are seldom wrong, and a tiny shape with a wide stroke needs
        // the directions of its curves. So for these, only a much shorter way counts as nothing. With the default tolerance, the part covers an
        // end that was rounded to float, up to 4096 pixels away.
        var shortest = tolerance / 512;
        _shortestLine2 = shortest * shortest;
        _shortest2 = _shortestLine2 / 1024;
        _tolerance = tolerance - 2 * _smallTolerance - shortest;

        // A miter is 1 / cos(half of the turn) long. A limit without a value makes none.
        var limit = stroke.MiterLimit;
        _miterCos = limit >= 1 ? Math.Max(2 / (limit * limit), 1e-12) : 3;

        // The largest step of a round join whose middle is near enough. An eighth of a circle is the most, because a small circle with four
        // lines has not enough area. The smallest step has the same limit as curves.
        var vers = GetArcStep(radius, tolerance);
        _arcCos = 1 - vers;
        _arcSin = Math.Sqrt(vers * (2 - vers));
        _arcEnd = 1 - vers * (1 + 1e-6);

        _lists = lists;
    }

    internal static double GetArcStep(double radius, double tolerance)
    {
        var cosHalf = Math.Max(1 - (tolerance - tolerance * SmallPart) / radius, LeastArcCos);
        var versHalf = Math.Max(1 - cosHalf, 1.2e-9);
        return 2 * versHalf * (1 + (1 - versHalf));
    }

    /// <summary>Gets how many lines the two round caps of a dash have together, or 0 for other caps.</summary>
    public readonly double CapLineCount => _cap == LineCap.Round ? GetCapLineCount(_arcCos) : 0;

    internal static double GetCapLineCount(double arcCos) => 2 * Math.PI / Math.Acos(arcCos);

    /// <summary>Gets the square of a distance from a control point to an end that counts as nothing.</summary>
    public readonly double Shortest2 => _shortest2;

    /// <summary>Gets whether the second round has everything that it needs.</summary>
    public bool IsDone { get; private set; }

    /// <summary>Starts a contour.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Begin(PointF64 start, bool isClosed)
    {
        _lists.Clear();
        _start = start;
        _startCap = _cap;
        _isClosed = isClosed;
        _isCut = false;
        _isSecondRound = false;
        IsDone = false;
        _bendSide = 0;
        _innerSide = 0;
        _crossedSide = 0;
        _end = start;
        _point = start;
        _hasRib = false;
        _hasPiece = false;
    }

    /// <summary>Starts an open contour at a point in its middle. Everything before is hidden.</summary>
    /// <param name="point">The point.</param>
    /// <param name="tangent">The direction in which the contour arrives there.</param>
    public void BeginHidden(PointF64 point, SizeF64 tangent)
    {
        Begin(point, false);
        SkipTo(point, tangent);
    }

    /// <summary>Ends an open contour, with a cap at each end.</summary>
    /// <param name="dotTangent">The direction of the cap if nothing has a length.</param>
    public void EndOpen(SizeF64 dotTangent)
    {
        if (!_hasPiece)
        {
            AddDot(dotTangent);
        }
        else if (_hasRib)
        {
            EndPart(_cap);
        }
    }

    // Ends a part of the contour that is not closed. The left side becomes the whole outline.
    private void EndPart(LineCap endCap)
    {
        EndBend();
        var normal = GetNormal(_tangent);
        var firstNormal = GetNormal(_firstTangent);
        PointF64 firstLeft = _lists.Left[0], firstRight = _lists.Right[0];
        if (endCap == LineCap.Round)
        {
            AddArc(ref _lists.Left, _point, normal, -normal, true);
        }
        else if (endCap == LineCap.Square)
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
        }
        if (_startCap == LineCap.Square && _isFirstLine)
        {
            var length = _firstTangent * _radius;
            _lists.Left[0] -= length;
            _lists.Right[0] -= length;
        }

        _lists.Left.AddReversed(_lists.Right.AsSpan());
        _lists.Right.Clear();
        if (_startCap == LineCap.Round)
        {
            AddArc(ref _lists.Left, firstRight + firstNormal, -firstNormal, firstNormal, true);
        }
        else if (_startCap == LineCap.Square && !_isFirstLine)
        {
            var length = _firstTangent * _radius;
            _lists.Left.Add(firstRight - length);
            _lists.Left.Add(firstLeft - length);
        }
    }

    /// <summary>Ends a closed contour, whose last segment ends where the first one starts.</summary>
    /// <param name="dotTangent">The direction of the cap if nothing has a length.</param>
    /// <returns><c>false</c> if the contour needs a second round: add its segments again until <see cref="IsDone"/>.</returns>
    public bool EndClosed(SizeF64 dotTangent)
    {
        if (!_hasPiece)
        {
            AddDot(dotTangent);
            return true;
        }
        if (_isCut)
        {
            BeginSecondRound();
            return false;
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
            if (TryGetInnerCorner(inner.Peek(), _firstTangent, _firstChord, _firstEndTangent, _firstCrossedSide, out var corner))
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
        return true;

        // The last point takes the place of the first one, because the contour is closed.
        static void RemoveFirst(ref UnsafeList<PointF64> list)
        {
            list[0] = list.Peek();
            list.RemoveLast();
        }
    }

    // The rib at the start is the one that EndClosed uses.
    private void BeginSecondRound()
    {
        if (IsSmooth(_firstTangent))
        {
            if (_hasRib)
            {
                EndAt(_start, _firstTangent);
            }
            _point = _start;
            _tangent = _firstTangent;
        }
        _end = _start;
        _isSecondRound = true;
    }

    /// <summary>Gives the outline to a sink, after the end of a contour. A closed contour has two outlines.</summary>
    public readonly void Write<TSink>(in StrokeSpace space, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        var start = 0;
        foreach (var end in _lists.PartEnds.AsSpan())
        {
            Write(_lists.Parts.AsSpan()[start..end], space, ref sink);
            start = end;
        }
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
            if (space.Offset != default)
            {
                Matrix3x2F64.CreateTranslation(space.Offset).Transform(points, points);
            }
        }
        sink.BeginContour(points[0]);
        sink.AddLines(points[1..]);
        sink.EndContour(true);
    }

    /// <summary>Adds a line, except if it is too short to have a direction.</summary>
    /// <param name="end">Where it ends.</param>
    /// <param name="isPart">Whether it is a part of a longer line, whose direction is known.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddLine(PointF64 end, bool isPart)
    {
        var chord = end - _end;
        var length2 = chord.LengthSquared;
        if (length2 <= (isPart ? _shortest2 : _shortestLine2))
        {
            return;
        }
        var tangent = chord * (1 / Math.Sqrt(length2));
        if (_lists.View.IsLimited && _lists.View.IsHidden(_end, end))
        {
            AddHiddenLine(end, tangent);
            return;
        }
        StartSegment(tangent, true);
        AddPiece(end, tangent, true);
        _end = end;
    }

    // ---- What a view hides ----

    private enum HiddenSegment
    {
        None,
        Line,
        Curve,
    }

    // Whether the last segment is hidden, so that nothing of it is there. The first segment of a contour has none before it.
    private readonly bool IsBehindHidden
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _hasPiece && !_hasRib && _hidden != HiddenSegment.None;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddHiddenLine(PointF64 end, SizeF64 tangent)
    {
        var start = _end;
        if (IsBehindHidden)
        {
            // Most hidden lines are behind another one, so the part has ended already.
            (_hidden, _hiddenStart, _hiddenTangent) = (HiddenSegment.Line, start, _tangent);
            (_point, _tangent, _end) = (end, tangent, end);
            IsDone = _isSecondRound;
            return;
        }
        var before = _hasPiece ? _tangent : tangent;
        if (_hasRib)
        {
            StartSegment(tangent, true);
            AddPiece(end, tangent, true);
        }
        SkipSegment(end, tangent, tangent);
        (_hidden, _hiddenStart, _hiddenTangent) = (HiddenSegment.Line, start, before);
    }

    // Skips a curve from one of its pieces on. The first one is 1.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SkipCurve(in StrokeCurve curve, int piece, SizeF64 before)
    {
        SkipSegment(curve.End, curve.StartTangent, curve.EndTangent);
        (_hidden, _hiddenStart, _hiddenTangent, _hiddenPiece) = (HiddenSegment.Curve, curve.Start, before, piece);
        _lists.HiddenCurve = curve;
    }

    // Starts a part with the last piece of the hidden segment, and joins the next segment to it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartWithHidden(SizeF64 tangent, bool isLine)
    {
        var (end, endTangent, isCurve) = (_point, _tangent, _hidden == HiddenSegment.Curve);
        (_hidden, _point, _tangent) = (HiddenSegment.None, _hiddenStart, _hiddenTangent);
        if (isCurve)
        {
            // It skips its other pieces, but this is not the end of the second round.
            var isSecondRound = _isSecondRound;
            _isSecondRound = false;
            AddPieces<CutCurve>(_lists.HiddenCurve, LastBefore1, 1, 1, _hiddenPiece);
            _isSecondRound = isSecondRound;
        }
        else
        {
            var hiddenTangent = StrokeSpace.Normalize(end - _hiddenStart);
            StartSegment(hiddenTangent, true);
            AddPiece(end, hiddenTangent, true);
        }

        if (_tangent != endTangent)
        {
            // A smooth contour is closed here.
            EndAt(end, endTangent);
        }
        if (!IsSmooth(tangent))
        {
            AddOuterJoin(tangent, isLine);
            _tangent = tangent;
        }
    }

    // Turns the last rib a little, to the direction of the first one.
    private void EndAt(PointF64 point, SizeF64 tangent)
    {
        EndBend();
        var normal = GetNormal(tangent);
        _lists.Left.Peek() = point + normal;
        _lists.Right.Peek() = point - normal;
        _point = point;
        _tangent = tangent;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SkipSegment(PointF64 end, SizeF64 startTangent, SizeF64 endTangent)
    {
        if (!_hasPiece)
        {
            _firstTangent = startTangent;
        }
        SkipTo(end, endTangent);
        _end = end;
    }

    // Ends this part of the contour at the last rib. The next one can start at a point behind it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SkipTo(PointF64 point, SizeF64 tangent)
    {
        if (_hasRib)
        {
            // The start of a closed contour is in the middle of a part. And a part can be only a rib, if the next piece is hidden too.
            if ((!_isClosed || _isCut) && (_lists.Left.Count > 1 || _lists.Right.Count > 1))
            {
                EndPart(LineCap.Butt);
                _lists.Parts.AddRange(_lists.Left.AsSpan());
                _lists.PartEnds.Add(_lists.Parts.Count);
            }
            _lists.Left.Clear();
            _lists.Right.Clear();
            _bendSide = 0;
            _innerSide = 0;
            _crossedSide = 0;
            _hasRib = false;
        }
        _startCap = LineCap.Butt;
        _isCut = true;
        _hasPiece = true;
        _hidden = HiddenSegment.None;
        IsDone = _isSecondRound;
        _point = point;
        _tangent = tangent;
    }

    // ---- The pieces ----

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StartSegment(SizeF64 tangent, bool isLine)
    {
        if (!_hasRib)
        {
            if (!_hasPiece)
            {
                _tangent = tangent;
                _firstTangent = tangent;
                _isFirstLine = isLine;
            }
            else if (_hidden != HiddenSegment.None)
            {
                StartWithHidden(tangent, isLine);
                return;
            }
            else if (!IsSmooth(tangent))
            {
                _tangent = tangent;
            }
            StartPart();
        }
        else if (!IsSmooth(tangent))
        {
            AddOuterJoin(tangent, isLine);
            _tangent = tangent;
        }
    }

    private void StartPart()
    {
        var normal = GetNormal(_tangent);
        _lists.Left.Add(_point + normal);
        _lists.Right.Add(_point - normal);
        _hasRib = true;
    }

    // Whether a direction is so near to the last one that the same rib is good for both. A thin stroke does not show a large angle either, but
    // the piece that follows needs a rib that crosses it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool IsSmooth(SizeF64 tangent)
    {
        var turn = Math.Abs(SizeF64.Cross(_tangent, tangent));
        return turn <= LeastCos && _radius * turn <= _smallTolerance && SizeF64.Dot(_tangent, tangent) > 0;
    }

    // The outer side of a join. Returns whether the first point of the next segment is there too: a miter between two lines needs only one point.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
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
            if (TryGetInnerCorner(inner.Peek(), _tangent, chord, tangent, crossedSide, out var corner))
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
        _chordTangent = _tangent;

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
        // The edges of a line that starts with the rib of a slightly different direction are not parallel to it. A miter would move them.
        _isLine = isLine && turn == 0;
    }

    // The last rib of a bend is reached, if there is a bend.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EndBend()
    {
        if (_bendSide != 0)
        {
            TurnBend();
        }
    }

    // Goes back along the ends of the ribs, and again through the crossings.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void TurnBend()
    {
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
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool TryGetInnerCorner(PointF64 end, SizeF64 startTangent, SizeF64 nextChord, SizeF64 nextTangent, int nextCrossedSide, out PointF64 corner)
    {
        corner = default;
        if (_crossedSide == _innerSide || nextCrossedSide == _innerSide)
        {
            return false;
        }

        // All relative to the point of the join. The edges go from a to b, and from c to d. The first one can start at a corner already, but then
        // this is on the other half of its piece. So a is the end of the rib: the result does not depend on what is before the piece.
        var reach = _radius * _innerSide;
        SizeF64 a = GetNormal(_chordTangent, reach) - _chord, b = end - _point;
        SizeF64 c = GetNormal(startTangent, reach), d = nextChord + GetNormal(nextTangent, reach);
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
        if (_lists.View.IsLimited && _lists.View.IsHidden(_point, _point))
        {
            return;
        }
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly SizeF64 GetNormal(SizeF64 tangent) => GetNormal(tangent, _radius);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SizeF64 GetNormal(SizeF64 tangent, double radius) => new(VectorHelper.Swap(tangent.Vector) * Vector128.Create(radius, -radius));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly ref UnsafeList<PointF64> GetSide(int side) => ref side > 0 ? ref _lists.Left : ref _lists.Right;
}
