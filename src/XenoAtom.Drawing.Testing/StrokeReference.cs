namespace XenoAtom.Drawing.Testing;

/// <summary>
/// What a stroke covers, straight from the definition: a line across the path, as long as the width, moves along it. Together with the joins,
/// the caps and the dashes, that gives many small convex pieces in the space of the path. A matrix transforms them, and what one of them
/// covers, the stroke covers.
/// </summary>
public sealed class StrokeReference
{
    private readonly List<Piece> _pieces = [];
    private readonly HashSet<(int Last, int First)> _closings = [];
    private int _order;
    private double _position;
    private readonly double _longestPart;
    private readonly Stroke _stroke;
    private readonly Matrix3x2F64 _matrix;
    private readonly double _radius;
    private readonly double _precision;
    private readonly double _largestAngle;

    /// <summary>Creates the pieces of a stroke.</summary>
    /// <param name="path">The path.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="matrix">What to do with the pieces.</param>
    /// <param name="precision">How far the pieces can be from the exact stroke, after the matrix.</param>
    /// <exception cref="ArgumentOutOfRangeException">The precision is not finite and positive or a half turn needs more than 65,536 pieces.</exception>
    /// <exception cref="InvalidOperationException">A contour needs more than 262,144 dash and gap steps.</exception>
    public StrokeReference(GeometryPath path, Stroke stroke, Matrix3x2F64 matrix, double precision)
    {
        if (!(precision > 0 && double.IsFinite(precision)))
        {
            throw new ArgumentOutOfRangeException(nameof(precision));
        }
        if (!path.IsFinite || !matrix.IsFinite || !(stroke.Width > 0 && double.IsFinite(stroke.Width)))
        {
            return;
        }
        _stroke = stroke;
        _matrix = matrix;
        _radius = stroke.Width / 2;
        var scale = Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12 + matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22);
        _precision = precision / scale;
        _longestPart = stroke.Width * scale;
        _largestAngle = Math.Min(0.05, Math.Sqrt(8 * _precision / _radius));
        if (_largestAngle < Math.PI / 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(precision), "A half turn needs more than 65,536 pieces.");
        }

        var steps = new List<Step>();
        PointF64 start = default, last = default;
        bool hasSegment = false;
        var index = 0;
        foreach (var verb in path.Verbs)
        {
            var points = path.Points[index..];
            switch (verb)
            {
                case PathVerb.Move:
                    AddContour(steps, start, hasSegment, false);
                    start = last = points[0];
                    index++;
                    hasSegment = false;
                    continue;
                case PathVerb.Line:
                    AddLine(steps, last, points[0]);
                    last = points[0];
                    index++;
                    break;
                case PathVerb.Quadratic:
                    AddCurve(steps, last, last + (points[0] - last) * (2.0 / 3), points[1] + (points[0] - points[1]) * (2.0 / 3), points[1]);
                    last = points[1];
                    index += 2;
                    break;
                case PathVerb.Cubic:
                    AddCurve(steps, last, points[0], points[1], points[2]);
                    last = points[2];
                    index += 3;
                    break;
                case PathVerb.Close:
                    AddLine(steps, last, start);
                    AddContour(steps, start, true, true);
                    hasSegment = false;
                    continue;
            }
            hasSegment = true;
        }
        AddContour(steps, start, hasSegment, false);
    }

    /// <summary>Gets the number of pieces.</summary>
    public int PieceCount => _pieces.Count;

    /// <summary>Gets the corners of all pieces.</summary>
    public PointF64[] GetPoints() => [.. _pieces.SelectMany(piece => piece.Points)];

    /// <summary>Returns whether a point is covered.</summary>
    public bool Contains(PointF64 point) => GetNear(point, 0).Any(piece => piece.GetDistance(point) == 0);

    /// <summary>Returns whether an outline can have a winding at a point, if its edges can be wrong by a distance.</summary>
    /// <remarks>
    /// What is farther away from all pieces must not be covered. What is deeper inside has to be. Where two parts of the path come together,
    /// the edges of both can be wrong, so one part has to cover everything around the point alone, without a gap in the path and without a
    /// loop. The winding is never negative.
    /// </remarks>
    public bool Allows(PointF64 point, int winding, double distance) => winding switch
    {
        < 0 => false,
        0 => !ContainsAround(point, distance, 32, 2) || !ContainsAround(point, distance, 720, 20),
        _ => GetNear(point, distance).Any(piece => piece.GetDistance(point) <= distance),
    };

    private bool ContainsAround(PointF64 point, double distance, int directionCount, int ringCount)
    {
        var near = GetNear(point, distance).Where(piece => piece.GetDistance(point) <= distance).ToList();
        if (near.Count == 0)
        {
            return false;
        }

        // The pieces are in the order of the path. In a closed contour, the last one comes before the first one. Straight through the area
        // is the longest way that a part can have without a loop.
        var parts = new List<List<Piece>>();
        foreach (var piece in near)
        {
            if (parts.Count == 0 || piece.Order > parts[^1][^1].Order + 1 || piece.Position - parts[^1][0].Position > _longestPart + 2 * distance)
            {
                parts.Add([]);
            }
            parts[^1].Add(piece);
        }
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts.FindIndex(other => other != parts[i] && _closings.Contains((other[^1].Order, parts[i][0].Order))) is >= 0 and var before)
            {
                parts.Add([.. parts[before], .. parts[i]]);
                break;
            }
        }
        return parts.Any(part => GetPointsAround().All(other => part.Any(piece => piece.GetDistance(other) == 0)));

        IEnumerable<PointF64> GetPointsAround()
        {
            yield return point;
            for (var ring = ringCount; ring > 0; ring--)
            {
                for (var i = 0; i < directionCount; i++)
                {
                    var (sin, cos) = Math.SinCos(Math.Tau * i / directionCount);
                    yield return point + new SizeF64(cos, sin) * (distance * ring / ringCount);
                }
            }
        }
    }

    private List<Piece> GetNear(PointF64 point, double distance) => _pieces.FindAll(piece =>
        point.X >= piece.Bounds.Left - distance && point.Y >= piece.Bounds.Top - distance && point.X <= piece.Bounds.Right + distance && point.Y <= piece.Bounds.Bottom + distance);

    /// <summary>Gives the pieces to a rasterizer. All have the same direction.</summary>
    public ReferenceRasterizer ToRasterizer()
    {
        var rasterizer = new ReferenceRasterizer();
        foreach (var piece in _pieces)
        {
            rasterizer.AddContour(piece.Points);
        }
        return rasterizer;
    }

    // ---- The way of the middle ----

    private static void AddLine(List<Step> steps, PointF64 from, PointF64 to)
    {
        var way = to - from;
        var length = double.Hypot(way.Width, way.Height);
        if (length > 0)
        {
            var tangent = way / length;
            steps.Add(new Step(from, tangent, to, tangent, length));
        }
    }

    private void AddCurve(List<Step> steps, PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3)
    {
        var points = new[] { p0, p1, p2, p3 };
        var size = points.Max(point => (point - p0).Length);
        if (size == 0)
        {
            return;
        }

        var bend = 6 * Math.Max(((p0 - p1) + (p2 - p1)).Length, ((p1 - p2) + (p3 - p2)).Length);
        var count = Math.Clamp((int)Math.Sqrt(bend / (8 * _precision)), 8, 5000);
        var first = points.Select(point => point - p0).First(way => way != default);
        var last = points.Reverse().Select(point => p3 - point).First(way => way != default);
        var from = (T: 0.0, Point: p0, Tangent: first / double.Hypot(first.Width, first.Height));
        var endTangent = last / double.Hypot(last.Width, last.Height);
        for (var i = 1; i <= count; i++)
        {
            Refine(1.0 * i / count, 0);
        }

        // Smaller steps where the direction changes much. A cusp has a place where it changes at once.
        void Refine(double t, int depth)
        {
            var to = (T: t, Point: t == 1 ? p3 : GetPoint(t), Tangent: endTangent);
            if (t < 1)
            {
                var speed = GetSpeed(t);
                if (speed.Length <= size * 1e-14)
                {
                    var back = GetBend(t);
                    if (back.Length <= (GetBend(1) - GetBend(0)).Length * 1e-6)
                    {
                        // The curve stops here, and goes on in the same direction.
                        MoveTo((t, to.Point, from.Tangent), 0);
                        return;
                    }

                    // The curve stops here, and goes back where it comes from: half of a turn.
                    back /= back.Length;
                    MoveTo((t, to.Point, -back), Math.Atan2(SizeF64.Cross(from.Tangent, -back), SizeF64.Dot(from.Tangent, -back)));
                    MoveTo((t, to.Point, back), Math.PI);
                    return;
                }
                to.Tangent = speed / double.Hypot(speed.Width, speed.Height);
            }

            // The direction can turn and turn back between two places. The control point in the middle of the derivative shows it.
            var angle = Math.Atan2(SizeF64.Cross(from.Tangent, to.Tangent), SizeF64.Dot(from.Tangent, to.Tangent));
            var control = GetSpeed(from.T) + GetBend(from.T) * (t - from.T);
            var middleAngle = Math.Atan2(SizeF64.Cross(from.Tangent, control), SizeF64.Dot(from.Tangent, control));
            if ((Math.Abs(angle) > _largestAngle || Math.Abs(middleAngle) > _largestAngle) && depth < 40)
            {
                Refine((from.T + t) * 0.5, depth + 1);
                Refine(t, depth + 1);
                return;
            }
            MoveTo(to, angle);
        }

        void MoveTo((double T, PointF64 Point, SizeF64 Tangent) to, double angle)
        {
            var middle = from.Tangent;
            for (var parts = Math.Ceiling(Math.Abs(angle) / _largestAngle); parts > 1; parts--)
            {
                var next = Rotate(middle, angle / Math.Ceiling(Math.Abs(angle) / _largestAngle));
                steps.Add(new Step(from.Point, middle, from.Point, next, 0));
                middle = next;
            }

            // An arc is longer than its chord.
            var length = (to.Point - from.Point).Length * (Math.Abs(angle) <= _largestAngle ? 1 + angle * angle / 24 : 1);
            steps.Add(new Step(from.Point, middle, to.Point, to.Tangent, length));
            from = to;
        }

        PointF64 GetPoint(double t)
        {
            var s = 1 - t;
            return new(s * s * s * p0.X + 3 * s * s * t * p1.X + 3 * s * t * t * p2.X + t * t * t * p3.X, s * s * s * p0.Y + 3 * s * s * t * p1.Y + 3 * s * t * t * p2.Y + t * t * t * p3.Y);
        }

        SizeF64 GetBend(double t) => ((p0 - p1) + (p2 - p1)) * (1 - t) + ((p1 - p2) + (p3 - p2)) * t;

        SizeF64 GetSpeed(double t) => (p1 - p0) * ((1 - t) * (1 - t)) + (p2 - p1) * (2 * t * (1 - t)) + (p3 - p2) * (t * t);
    }

    // ---- Dashes ----

    private void AddContour(List<Step> steps, PointF64 start, bool hasSegment, bool isClosed)
    {
        if (steps.Count == 0)
        {
            if (hasSegment)
            {
                AddDot(start, new SizeF64(1, 0));
            }
            return;
        }

        var dashes = _stroke.Dashes.ToArray();
        var period = dashes.Sum() * (dashes.Length % 2 == 0 ? 1 : 2);
        if (!(period > 0 && double.IsFinite(period)) || !double.IsFinite(_stroke.DashOffset) || dashes.Any(dash => dash < 0))
        {
            AddWay(steps, isClosed);
        }
        else
        {
            AddDashes(steps, isClosed, dashes.Length % 2 == 0 ? dashes : [.. dashes, .. dashes]);
        }
        steps.Clear();
    }

    private void AddDashes(List<Step> steps, bool isClosed, double[] dashes)
    {
        double length = steps.Sum(step => step.Length), sum = dashes.Sum();
        if (length / sum * dashes.Length > 262144)
        {
            throw new InvalidOperationException("The reference needs more than 262,144 dash and gap steps.");
        }
        var offset = _stroke.DashOffset % sum;
        var position = -(offset < 0 ? offset + sum : offset);
        var ways = new List<(double From, double To, List<Step> Steps)>();
        for (var i = 0; position < length * (1 - 1e-12); i++)
        {
            if (i == 262144)
            {
                throw new InvalidOperationException("The reference needs more than 262,144 dash and gap steps.");
            }
            var end = position + dashes[i % dashes.Length];
            if (i % 2 == 0 && (end > 0 || (end == 0 && position == 0)))
            {
                ways.Add((Math.Max(0, position), Math.Min(length, end), Cut(steps, Math.Max(0, position), Math.Min(length, end))));
            }
            position = end;
        }

        // The last dash and the first one are one, if the contour is closed and both reach its start.
        if (isClosed && ways.Count > 0 && ways[0].From == 0 && ways[^1].To == length && ways[0].To > 0)
        {
            if (ways.Count == 1)
            {
                AddWay(steps, true);
                return;
            }
            ways[^1].Steps.AddRange(ways[0].Steps);
            ways.RemoveAt(0);
        }

        foreach (var (from, to, way) in ways)
        {
            if (from == to)
            {
                AddDot(way[0].From, way[0].FromTangent);
            }
            else
            {
                AddWay(way, false);
            }
        }
    }

    private static List<Step> Cut(List<Step> steps, double from, double to)
    {
        var result = new List<Step>();
        var position = 0.0;
        foreach (var step in steps)
        {
            var end = position + step.Length;
            if (from == to ? from >= position && from < end : end > from && position < to)
            {
                double part0 = Math.Max(0, (from - position) / step.Length), part1 = Math.Min(1, (to - position) / step.Length);
                result.Add(new Step(GetPoint(part0), GetTangent(part0), GetPoint(part1), GetTangent(part1), (part1 - part0) * step.Length));
                if (from == to)
                {
                    break;
                }
            }
            else if (step.Length == 0 && position > from && position < to)
            {
                result.Add(step);
            }
            position = end;

            PointF64 GetPoint(double part) => part == 0 ? step.From : part == 1 ? step.To : PointF64.Lerp(step.From, step.To, part);

            SizeF64 GetTangent(double part)
            {
                var tangent = SizeF64.Lerp(step.FromTangent, step.ToTangent, part);
                return tangent / tangent.Length;
            }
        }
        return result;
    }

    // ---- The pieces ----

    private void AddWay(List<Step> steps, bool isClosed)
    {
        _order += 10;
        if (isClosed)
        {
            _closings.Add((_order + steps.Count - 1, _order));
        }
        else
        {
            AddCap(steps[0].From, -steps[0].FromTangent);
        }
        for (var i = 0; i < steps.Count; i++)
        {
            if (i > 0 || isClosed)
            {
                AddJoin(steps[(i + steps.Count - 1) % steps.Count], steps[i]);
            }
            AddStep(steps[i]);
            _order++;
            _position += (_matrix.Transform(steps[i].To) - _matrix.Transform(steps[i].From)).Length;
        }
        if (!isClosed)
        {
            AddCap(steps[^1].To, steps[^1].ToTangent);
        }
    }

    private void AddStep(Step step)
    {
        SizeF64 normal0 = GetNormal(step.FromTangent), normal1 = GetNormal(step.ToTangent);
        PointF64 left0 = step.From + normal0, right0 = step.From - normal0, left1 = step.To + normal1, right1 = step.To - normal1;
        SizeF64 way0 = right0 - left0, way1 = right1 - left1;
        var cross = SizeF64.Cross(way0, way1);
        var part0 = SizeF64.Cross(left1 - left0, way1) / cross;
        var part1 = SizeF64.Cross(left1 - left0, way0) / cross;
        if (part0 >= 0 && part0 <= 1 && part1 >= 0 && part1 <= 1)
        {
            // Both lines cross, so they cover two triangles.
            var crossing = left0 + way0 * part0;
            Add(crossing, left0, left1);
            Add(crossing, right0, right1);
        }
        else
        {
            // Two triangles too, because the four corners need not be convex. Together, they are the same with each of both diagonals.
            Add(left0, right0, right1);
            Add(left0, right1, left1);
            Add(left0, right0, left1);
            Add(right0, right1, left1);
        }
    }

    private void AddJoin(Step from, Step to)
    {
        double cross = SizeF64.Cross(from.ToTangent, to.FromTangent), dot = SizeF64.Dot(from.ToTangent, to.FromTangent);
        if (Math.Abs(cross) < 1e-7 && dot > 0)
        {
            return;
        }

        var point = to.From;
        var side = cross >= 0 ? 1 : -1;
        SizeF64 normal0 = GetNormal(from.ToTangent) * side, normal1 = GetNormal(to.FromTangent) * side;
        var angle = Math.Atan2(Math.Abs(cross), dot);
        if (_stroke.Join == LineJoin.Round)
        {
            AddSector(point, normal0, angle * side);
        }
        else
        {
            Add(point, point + normal0, point + normal1);
            if (_stroke.Join == LineJoin.Miter && 1 / Math.Cos(angle / 2) <= _stroke.MiterLimit)
            {
                var corner = point + (normal0 + normal1) / (1 + dot);
                Add(point + normal0, corner, point + normal1);
            }
        }
    }

    private void AddCap(PointF64 point, SizeF64 tangent)
    {
        var normal = GetNormal(tangent);
        if (_stroke.Cap == LineCap.Round)
        {
            AddSector(point, normal, Math.PI);
        }
        else if (_stroke.Cap == LineCap.Square)
        {
            var way = tangent * _radius;
            Add(point + normal, point + normal + way, point - normal + way, point - normal);
        }
    }

    private void AddDot(PointF64 point, SizeF64 tangent)
    {
        _order += 10;
        AddCap(point, tangent);
        AddCap(point, -tangent);
    }

    private void AddSector(PointF64 center, SizeF64 from, double angle)
    {
        var count = (int)Math.Ceiling(Math.Abs(angle) / _largestAngle);
        for (var i = 0; i < count; i++)
        {
            var to = Rotate(from, angle / count);
            Add(center, center + from, center + to);
            from = to;
        }
    }

    private void Add(params PointF64[] points)
    {
        // All in the same direction, whatever the matrix does.
        points = [.. points.Select(_matrix.Transform)];
        var area = 0.0;
        for (var i = 2; i < points.Length; i++)
        {
            area += SizeF64.Cross(points[i - 1] - points[0], points[i] - points[0]);
        }
        if (area == 0)
        {
            return;
        }
        if (area < 0)
        {
            Array.Reverse(points);
        }
        _pieces.Add(new Piece(points, RectF64.FromPoints(points), _order, _position));
    }

    private SizeF64 GetNormal(SizeF64 tangent) => new(tangent.Height * _radius, -tangent.Width * _radius);

    private static SizeF64 Rotate(SizeF64 value, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return new(value.Width * cos - value.Height * sin, value.Width * sin + value.Height * cos);
    }

    // A small part of the way, with its direction at both ends.
    private readonly record struct Step(PointF64 From, SizeF64 FromTangent, PointF64 To, SizeF64 ToTangent, double Length);

    // A convex piece, and the place of its step in the path.
    private sealed record Piece(PointF64[] Points, RectF64 Bounds, int Order, double Position)
    {
        // Two pieces share an edge, so it belongs to both.
        public double GetDistance(PointF64 point)
        {
            var isInside = true;
            var nearest = double.PositiveInfinity;
            for (var i = 0; i < Points.Length; i++)
            {
                PointF64 from = Points[i], to = Points[(i + 1) % Points.Length];
                SizeF64 edge = to - from, way = point - from;
                isInside &= SizeF64.Cross(edge, way) >= -1e-12 * edge.Length;
                var part = edge.LengthSquared == 0 ? 0 : Math.Clamp(SizeF64.Dot(way, edge) / edge.LengthSquared, 0, 1);
                nearest = Math.Min(nearest, (way - edge * part).Length);
            }
            return isInside ? 0 : nearest;
        }
    }
}
