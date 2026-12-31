// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>A path with the places of its markers.</summary>
/// <param name="path">The path.</param>
/// <param name="innerVerbs">The curves after which an arc goes on. The file has no point there. In ascending order.</param>
internal sealed class SvgShape(GeometryPath path, IReadOnlyList<int> innerVerbs)
{
    public static SvgShape Empty { get; } = new(GeometryPath.Empty, []);

    private Vertex[]? _vertices;

    public GeometryPath Path => path;

    /// <summary>Gets the points of the path with their directions.</summary>
    public Vertex[] Vertices => _vertices ??= FindVertices();

    private Vertex[] FindVertices()
    {
        var verbs = path.Verbs;
        var points = path.Points;
        var vertices = new List<Vertex>();
        var (point, inner, first) = (0, 0, 0); // The next point, the next inner verb, and the first vertex of the contour
        for (var i = 0; i < verbs.Length; i++)
        {
            var isInner = inner < innerVerbs.Count && innerVerbs[inner] == i;
            inner += isInner ? 1 : 0;
            if (verbs[i] == PathVerb.Move)
            {
                if (i > 0 && verbs[i - 1] == PathVerb.Close && points[point] == vertices[^1].Point)
                {
                    // A contour that goes on after `Z` without an `M`: both have this point
                    first = vertices.Count - 1;
                    point++;
                    continue;
                }
                first = vertices.Count;
                vertices.Add(new(points[point++], default, default) { IsStart = true });
                continue;
            }

            var count = verbs[i] switch { PathVerb.Line => 1, PathVerb.Quadratic => 2, PathVerb.Cubic => 3, _ => 0 };
            var start = points[point - 1];
            var piece = points.Slice(point, count);
            point += count;
            var end = verbs[i] == PathVerb.Close ? vertices[first].Point : piece[^1];

            // A curve can start with controls that are all at its start
            var (leaving, arriving) = (end - start, end - start);
            for (var j = count - 2; j >= 0; j--)
            {
                leaving = piece[j] != start ? piece[j] - start : leaving;
            }
            for (var j = 0; j < count - 1; j++)
            {
                arriving = piece[j] != end ? end - piece[j] : arriving;
            }
            vertices[^1] = vertices[^1] with { Out = leaving };
            vertices.Add(new(end, arriving, default) { IsInside = isInner });
            if (verbs[i] == PathVerb.Close)
            {
                // The end of the contour is its start, so both have the direction between the last line and the first one
                var last = arriving == default && vertices.Count >= 2 ? vertices[^2].In : arriving;
                vertices[first] = vertices[first] with { In = last };
                vertices[^1] = vertices[^1] with { In = last, Out = vertices[first].Out };
            }
        }
        FillDirections(vertices);
        vertices.RemoveAll(static vertex => vertex.IsInside);
        return [.. vertices];
    }

    // SVG 2, "Path directionality": a line without a length starts in the direction before it and ends in the one after it, or in the other one if there is only one.
    private static void FillDirections(List<Vertex> vertices)
    {
        var before = new SizeF64[vertices.Count];
        var last = default(SizeF64);
        for (var i = 0; i < vertices.Count - 1; i++)
        {
            last = vertices[i].IsStart ? default : last;
            before[i] = last;
            last = IsPoint(i) ? last : vertices[i + 1].In;
        }
        var next = default(SizeF64);
        for (var i = vertices.Count - 2; i >= 0; i--)
        {
            if (vertices[i + 1].IsStart)
            {
                next = default;
            }
            else if (IsPoint(i))
            {
                (vertices[i], vertices[i + 1]) = (vertices[i] with { Out = before[i] == default ? next : before[i] }, vertices[i + 1] with { In = next == default ? before[i] : next });
            }
            else
            {
                next = vertices[i].Out;
            }
        }

        bool IsPoint(int index) => !vertices[index + 1].IsStart && vertices[index].Out == default;
    }

    /// <summary>A point of a path.</summary>
    /// <param name="Point">Where it is.</param>
    /// <param name="In">The direction in which the path arrives, or 0 at a start.</param>
    /// <param name="Out">The direction in which it leaves, or 0 at an end.</param>
    public readonly record struct Vertex(PointF64 Point, SizeF64 In, SizeF64 Out)
    {
        /// <summary>Gets whether a contour starts there.</summary>
        public bool IsStart { get; init; }

        /// <summary>Gets whether it is only between two curves of one arc.</summary>
        public bool IsInside { get; init; }

        /// <summary>Gets the angle of a marker: the middle between the two directions.</summary>
        public double GetAngle()
        {
            if (In == default || Out == default)
            {
                return GetAngle(In == default ? Out : In);
            }
            var (first, second) = (GetAngle(In), GetAngle(Out));
            if (Math.Abs(In.Width * Out.Height - In.Height * Out.Width) <= 1e-12 * -(In.Width * Out.Width + In.Height * Out.Height))
            {
                return first - Math.PI / 2; // The path goes back the way it came, so both sides are as long. Chromium and Firefox take this one
            }

            // On the shorter side
            return Math.Abs(first - second) > Math.PI ? (first + second) / 2 + Math.PI : (first + second) / 2;
        }

        private static double GetAngle(SizeF64 way) => Math.Atan2(way.Height, way.Width);
    }
}
