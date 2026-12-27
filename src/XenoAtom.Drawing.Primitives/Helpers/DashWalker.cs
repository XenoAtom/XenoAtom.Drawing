// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Cuts the contours of a path into dashes, and gives their outlines to a sink.</summary>
/// <remarks>
/// Where a dash ends is computed from the number of patterns before it, and not from the dash before. So the walker can go over any number of
/// dashes that a view hides, and the next one is where it would be without a view.
/// </remarks>
internal struct DashWalker
{
    // With more dashes and gaps than this in the view, a contour is solid. Nobody sees them, and they would take forever. Wide round caps count
    // for more.
    internal const double MaxDashesPerContour = 1 << 18;
    private const double SmallCapLineCount = 32;

    // Longer dashes end here, so that their sum is finite. A program can use the largest number for a gap that never ends.
    private const double LongestDash = 1e300;

    // Behind more patterns than this, not enough digits are left for the place of a dash.
    private const double MaxPatternsPerContour = 1e12;

    private readonly StrokeLists _lists;
    private readonly double _scale;
    private readonly double _tolerance;
    private readonly double _sum;
    private readonly double _offset;
    private readonly double _accuracy;
    private readonly double _shortest;

    // The dash or the gap where the walker is: how many patterns are before it, its index in the pattern, and where it ends. An even index is a
    // dash. All positions are lengths from the start of the contour.
    private double _pattern;
    private int _index;
    private double _end;
    private double _position;

    // Whether the outline has a dash that did not end.
    private bool _isDrawing;
    private SizeF64 _tangent;

    // Whether segments are hidden that the walker only measured, the last one of them, and the direction before it. If it is a curve, the lists
    // have it.
    private bool _isBehind;
    private bool _isBehindCurve;
    private PointF64 _hiddenStart;
    private PointF64 _hiddenEnd;
    private double _hiddenPosition;
    private SizeF64 _hiddenBefore;

    // The first dash of a closed contour is drawn last, because the last one can continue into it.
    private bool _isWaiting;
    private double _firstEnd;
    private bool _isLast;
    private bool _isDone;
    private int _steps;

    private DashWalker(StrokeLists lists, double sum, double offset, in StrokeSpace space)
    {
        _lists = lists;
        _scale = space.Scale;
        _tolerance = space.Tolerance;
        _sum = sum;
        _offset = offset;

        // A dash can end where the curve turns. A small error turns its cap, and the more so the wider it is.
        _accuracy = space.Tolerance / 256 * Math.Min(1, space.Tolerance / space.Radius);
        _shortest = space.Tolerance / 65536;
    }

    /// <summary>Makes the <see cref="StrokeLists.Dashes"/> of a stroke. Returns <c>false</c> if it has none, or none that make sense.</summary>
    public static bool TryCreate(in Stroke stroke, in StrokeSpace space, StrokeLists lists)
    {
        lists.Check?.Invoke();
        var sum = GetPatternLength(stroke, lists, out var count, lists.Check);
        if (sum == 0)
        {
            lists.HasTooManyDashes |= count > MaxDashesPerContour;
            return false;
        }
        lists.Dashes = new DashWalker(lists, sum, Math.IEEERemainder(stroke.DashOffset, sum), space);
        return true;
    }

    private static double GetPatternLength(in Stroke stroke, StrokeLists? lists, out long count, Action? check)
    {
        // An odd number of lengths is used twice, so that a dash always has an even index. A line that is shorter than the pattern can still
        // have nearly all of it, for example many dots before one long gap.
        var dashes = stroke.Dashes;
        count = dashes.Length + (long)(dashes.Length & 1) * dashes.Length;
        if (count > MaxDashesPerContour || !double.IsFinite(stroke.DashOffset))
        {
            return 0;
        }

        var sum = 0.0;
        lists?.DashEnds.Clear();
        for (var i = 0; i < count; i++)
        {
            if ((i & 4095) == 4095)
            {
                check?.Invoke();
            }
            var dash = dashes[i < dashes.Length ? i : i - dashes.Length];
            if (!(dash >= 0 && dash <= double.MaxValue))
            {
                return 0;
            }
            sum += Math.Min(dash, LongestDash);
            lists?.DashEnds.Add(sum);
        }
        return sum;
    }

    // The sum of the absolute entries bounds the largest scale in StrokeSpace. Leave room for rounding in its two hypotenuses.
    internal static double MaxRadius(double width, in Matrix3x2F64 matrix)
        => width * (Math.Abs(matrix.M11) + Math.Abs(matrix.M12) + Math.Abs(matrix.M21) + Math.Abs(matrix.M22)) * (0.5 + 1e-12);

    // TryAddContour tests the whole polygon first. Even if each return to a smaller view costs another pattern,
    // the count that decides is at most that of the whole polygon.
    public static bool MayReachLimit(in Stroke stroke, double length, in Matrix3x2F64 matrix, Action? check = null)
    {
        var radius = MaxRadius(stroke.Width, matrix);
        if (!double.IsFinite(length) || !double.IsFinite(radius))
        {
            return true;
        }
        var sum = GetPatternLength(stroke, null, out var count, check);
        var lines = stroke.Cap == LineCap.Round ? StrokeOutline.GetCapLineCount(1 - StrokeOutline.GetArcStep(radius, PathFlattener.DefaultTolerance)) : 0;
        // The walker adds up to 2^31 lengths. At most 2^-52 of each running sum is lost to rounding.
        // For tiny lengths the relative error can be larger.
        return sum < 1e-280 || length is > 0 and < 1e-280 || Math.Ceiling(length * (1 + 1e-6) / sum) >= MaxPatterns(count, lines, stroke.DashOffset);
    }

    // When the contour starts inside a dash or a gap, it can have a piece of it at each end.
    private static double MaxPatterns(long count, double lines, double offset)
        => (MaxDashesPerContour / Math.Max(1, lines / SmallCapLineCount) - (offset == 0 ? 0 : 1)) / count;

    /// <summary>Gives the outlines of all dashes of a contour to a sink.</summary>
    /// <param name="verbs">The verbs of the contour, with the move at its start.</param>
    /// <param name="points">The points of the contour.</param>
    /// <param name="space">The space of the stroke, as in <see cref="TryCreate"/>.</param>
    /// <param name="view">The part that counts towards the limit, even if only a few tiles are drawn.</param>
    /// <param name="outline">What makes the outlines.</param>
    /// <param name="sink">What takes the lines.</param>
    /// <returns><c>false</c> if the contour has to be solid. Then nothing is done.</returns>
    public bool TryAddContour<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in StrokeSpace space, in StrokeView view, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        _lists.Check?.Invoke();
        // The way through the control points is not shorter than the curves.
        var isClosed = verbs[^1] == PathVerb.Close;
        var longest = isClosed ? StrokeRuler.LengthOf(points[0] - points[^1]) : 0;
        for (var i = 1; i < points.Length; i++)
        {
            if ((i & 4095) == 0)
            {
                _lists.Check?.Invoke();
            }
            longest += StrokeRuler.LengthOf(points[i] - points[i - 1]);
        }
        var patternCount = Math.Ceiling(longest / _sum);
        if (!(longest > 0 && patternCount <= MaxPatternsPerContour))
        {
            _lists.HasTooManyDashes |= longest > 0;
            return false;
        }

        // The pattern at the end counts as a whole one.
        var maxPatternCount = MaxPatterns(_lists.DashEnds.Count, outline.CapLineCount, _offset);
        // A control polygon can be longer than the curve, even when the whole curve is in view.
        if (patternCount > maxPatternCount && !(CountSeenPatterns(verbs, points, space, view, outline.Shortest2) <= maxPatternCount))
        {
            _lists.HasTooManyDashes = true;
            return false;
        }

        // Where the offset is in the dashes. A dash without a length is there if it is exactly at the offset. A negative offset is in the
        // pattern before the first one: added to a long gap, it would lose its digits.
        _pattern = _offset < 0 ? -1 : 0;
        _index = FindIndex(_offset < 0 ? _sum + _offset : _offset);
        if (GetEnd(_pattern, _index) == 0 && Ends[_index] > (_index > 0 ? Ends[_index - 1] : 0))
        {
            Advance();
        }
        _end = GetEnd(_pattern, _index);
        _position = 0;
        _isDrawing = false;
        _isBehind = false;
        _isLast = false;
        _isWaiting = isClosed && IsDash;
        _firstEnd = _isWaiting ? _end : -1;

        AddSegments(verbs, points, space, ref outline, ref sink);
        CatchUp(ref outline);
        if (_isWaiting)
        {
            // The first dash is longer than the contour.
            return false;
        }
        if (_isDrawing && !(_firstEnd > 0))
        {
            EndDash(space, ref outline, ref sink);
        }
        if (_firstEnd >= 0)
        {
            // If the last dash reaches the end of the contour, this is still the same one.
            _index = 0;
            _end = _position + _firstEnd;
            _isLast = true;
            AddSegments(verbs, points, space, ref outline, ref sink);
            if (_isDrawing)
            {
                EndDash(space, ref outline, ref sink);
            }
        }
        return true;
    }

    private readonly bool IsDash => (_index & 1) == 0;

    // Where each dash and each gap of the pattern ends, in the units of the path.
    private readonly ReadOnlySpan<double> Ends => _lists.DashEnds.AsSpan();

    // The end of a pattern is the start of the next one, to the last bit. Otherwise, a dash without a length between them would get one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly double GetEnd(double pattern, int index)
    {
        var end = Ends[index];
        if (end == _sum)
        {
            end = 0;
            pattern++;
        }
        return (pattern * _sum + end - _offset) * _scale;
    }

    // The first dash or gap that ends at a place of the pattern, or behind it.
    private readonly int FindIndex(double place)
    {
        var ends = Ends;
        int least = 0, largest = ends.Length - 1;
        while (least < largest)
        {
            var middle = (least + largest) >> 1;
            if (ends[middle] >= place)
            {
                largest = middle;
            }
            else
            {
                least = middle + 1;
            }
        }
        return least;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Advance()
    {
        if (++_index == Ends.Length)
        {
            _index = 0;
            _pattern++;
        }
    }

    // Goes to the first dash or gap that ends at a position, or behind it. Returns false if this is where the walker is, or before it.
    private bool TrySkipTo(double position, out double start)
    {
        start = 0;
        if (!(position > _end))
        {
            return false;
        }
        var place = position / _scale + _offset;
        var pattern = Math.Floor(place / _sum);
        if (!(pattern >= _pattern && pattern <= 2 * MaxPatternsPerContour))
        {
            return false;
        }
        var index = FindIndex(place - pattern * _sum);
        if (pattern == _pattern && index <= _index)
        {
            return false;
        }
        start = index > 0 ? GetEnd(pattern, index - 1) : GetEnd(pattern - 1, Ends.Length - 1);
        _pattern = pattern;
        _index = index;
        _end = GetEnd(pattern, index);
        _isWaiting = false;
        return true;
    }

    // Goes over the hidden segments. A dash that started there goes on.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CatchUp(ref StrokeOutline outline)
    {
        if (_isBehind)
        {
            _isBehind = false;
            TrySkipTo(_position - Math.Min(_shortest, _sum * _scale), out _);
            if (IsDash && !_isWaiting)
            {
                BeginBehind(ref outline);
                _isDrawing = true;
            }
        }
    }

    // Starts with what the dash has of the last hidden segment, because a join with it can be next.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private readonly void BeginBehind(ref StrokeOutline outline)
    {
        var segment = new StrokeSegment { Start = _hiddenStart, End = _hiddenEnd, IsCurve = _isBehindCurve, Curve = _isBehindCurve ? _lists.HiddenCurve : default };
        var start = _index > 0 ? GetEnd(_pattern, _index - 1) : GetEnd(_pattern - 1, Ends.Length - 1);
        var t = 0.0;
        if (start > _hiddenPosition)
        {
            Span<(double End, double Length)> parts = stackalloc (double, double)[StrokeCurve.MaxPartCount];
            t = Math.Clamp(new StrokeRuler(in segment, _accuracy, parts).GetParameter(start - _hiddenPosition), 0, 1);
        }
        var isOlder = _hiddenPosition > 0 && start < _hiddenPosition - _shortest;
        outline.BeginHidden(segment.GetPoint(t), isOlder ? StrokeSpace.Normalize(_hiddenBefore) : segment.GetTangent(t));
        if (t < 1)
        {
            if (segment.IsCurve)
            {
                outline.AddCurve(segment.Curve.GetPart(t, 1));
            }
            else
            {
                outline.AddLine(segment.End, t > 0);
            }
        }
    }

    // How many patterns the parts of a contour have that a view does not hide, or a few more.
    [SkipLocalsInit]
    private readonly double CountSeenPatterns(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in StrokeSpace space, in StrokeView view, double shortest2)
    {
        Span<(double End, double Length)> parts = stackalloc (double, double)[StrokeCurve.MaxPartCount];
        double position = 0, seen = 0, lastEnd = 0;
        var count = 0;
        var segments = new StrokeSegments(verbs, points, space.Before, shortest2);
        var visited = 0;
        while (segments.MoveNext())
        {
            if ((++visited & 4095) == 0)
            {
                _lists.Check?.Invoke();
            }
            var ruler = new StrokeRuler(in segments.Current, _accuracy, parts);
            double t = 0, viewStep = 1;
            while (t < 1)
            {
                (var hiddenEnd, t) = view.IsLimited ? view.FindNext(segments.Current, t, ref viewStep) : (0.0, 1.0);
                if (hiddenEnd < 1)
                {
                    double start = position + ruler.GetDistance(hiddenEnd), end = position + ruler.GetDistance(t);
                    // Across a short gap keep counting. Each return after a longer gap can cost a pattern.
                    if (start > lastEnd + _tolerance)
                    {
                        count++;
                        lastEnd = start;
                    }
                    seen += end - lastEnd;
                    lastEnd = end;
                }
            }
            position += ruler.Length;
        }
        // Even a small part of the last pattern can contain every dash.
        return Math.Ceiling(seen / _scale / _sum) + count;
    }

    private void AddSegments<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in StrokeSpace space, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        _isDone = false;
        var segments = new StrokeSegments(verbs, points, space.Before, outline.Shortest2);
        var isLimited = _lists.View.IsLimited && !_isLast;
        var visited = 0;
        while (!_isDone && segments.MoveNext())
        {
            if ((++visited & 4095) == 0)
            {
                _lists.Check?.Invoke();
            }
            // Most lines of a long path can be hidden, and those need only their length. AddSegment would do the same: a line that is completely
            // on one side of the view has no part that FindNext can find.
            ref readonly var segment = ref segments.Current;
            if (isLimited && !_isDrawing && !segment.IsCurve && _lists.View.IsHidden(segment.Start, segment.End))
            {
                SkipLine(segment);
                continue;
            }
            AddSegment(segment, space, ref outline, ref sink);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SkipLine(in StrokeSegment line)
    {
        var length = StrokeRuler.LengthOf(line.End - line.Start);
        if (length > 0)
        {
            SetBehind(line);
            _position += length;
        }
    }

    // The walker is behind a hidden segment that starts at its position.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetBehind(in StrokeSegment segment)
    {
        _hiddenBefore = _isBehindCurve ? _lists.HiddenCurve.EndTangent : _hiddenEnd - _hiddenStart;
        _isBehind = true;
        _isBehindCurve = segment.IsCurve;
        _hiddenStart = segment.Start;
        _hiddenEnd = segment.End;
        _hiddenPosition = _position;
        if (segment.IsCurve)
        {
            _lists.HiddenCurve = segment.Curve;
        }
    }

    [SkipLocalsInit]
    private void AddSegment<TSink>(in StrokeSegment segment, in StrokeSpace space, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        Span<(double End, double Length)> parts = stackalloc (double, double)[StrokeCurve.MaxPartCount];
        var ruler = new StrokeRuler(in segment, _accuracy, parts);
        if (!(ruler.Length > 0))
        {
            return;
        }

        // The place on the segment is a parameter from 0 to 1. A view hides it until hiddenEnd, and not from there to seenEnd.
        double t0 = 0, hiddenEnd = 0, seenEnd = 1, viewStep = 1;
        var isLimited = _lists.View.IsLimited && !_isLast;
        if (isLimited)
        {
            (hiddenEnd, seenEnd) = _lists.View.FindNext(segment, 0, ref viewStep);
        }
        while (true)
        {
            if ((_steps++ & 255) == 0)
            {
                _lists.Check?.Invoke();
            }
            if (isLimited && !_isDrawing && t0 < 1)
            {
                if (t0 >= seenEnd)
                {
                    (hiddenEnd, seenEnd) = _lists.View.FindNext(segment, t0, ref viewStep);
                }
                if (hiddenEnd >= 1)
                {
                    SetBehind(segment);
                    break;
                }
                CatchUp(ref outline);

                // A little less far than possible, because of rounding errors. A large tolerance can be millions of patterns: one is enough.
                if (hiddenEnd > t0 && !_isDrawing && TrySkipTo(_position + ruler.GetDistance(hiddenEnd) - Math.Min(_tolerance, _sum * _scale), out var start))
                {
                    t0 = Math.Clamp(ruler.GetParameter(start - _position), t0, 1);
                }
            }

            if (IsDash && !_isDrawing && !_isWaiting)
            {
                outline.Begin(segment.GetPoint(t0), false);
                _tangent = segment.GetTangent(t0);
                _isDrawing = true;
            }

            // What ends next to the end of the segment ends there. Otherwise, a rounding error could turn the cap of a dash around a corner.
            var distance = _end - _position;
            var isInside = distance < ruler.Length - _shortest;
            var t1 = isInside ? Math.Clamp(ruler.GetParameter(distance), t0, 1) : 1;
            if (_isDrawing && t1 > t0)
            {
                if (segment.IsCurve)
                {
                    outline.AddCurve(segment.Curve.GetPart(t0, t1));
                }
                else
                {
                    outline.AddLine(t1 == 1 ? segment.End : segment.GetPoint(t1), t0 > 0 || t1 < 1);
                }
            }
            if (!isInside)
            {
                break;
            }

            t0 = t1;
            if (_isWaiting)
            {
                _isWaiting = false;
            }
            else if (_isDrawing)
            {
                EndDash(space, ref outline, ref sink);
                if (_isLast)
                {
                    _isDone = true;
                    return;
                }
            }
            Advance();
            _end = GetEnd(_pattern, _index);
        }
        _position += ruler.Length;
    }

    private void EndDash<TSink>(in StrokeSpace space, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        outline.EndOpen(_tangent);
        outline.Write(space, ref sink);
        _isDrawing = false;
    }
}
