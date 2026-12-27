// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>An outline of lines and curves, which can be filled or stroked. It never changes, and all threads can use it.</summary>
/// <remarks>
/// <para>
/// A <see cref="PathBuilder"/> makes it. A path has any number of contours, one after the other. Each one starts with
/// <see cref="PathVerb.Move"/>, has lines and curves, and ends with <see cref="PathVerb.Close"/> if it is closed. To fill a path, every
/// contour counts as closed. A stroke has caps at the ends of the open ones.
/// </para>
/// <para>
/// Two paths are equal if they are the same object. <see cref="ContentComparer"/> compares what is in them.
/// </para>
/// </remarks>
[DebuggerDisplay("{_verbs.Length} verbs, {_points.Length} points, Bounds = {Bounds}")]
public sealed class GeometryPath
{
    private readonly PathVerb[] _verbs;
    private readonly PointF64[] _points;

    // Around all points, also the control points.
    private readonly RectF64 _controlBounds;

    // Found when somebody asks. Two threads may both do the work, but they find the same. 0 is unknown.
    private volatile int _shape;
    private volatile int _convexity;
    private volatile int _contentHash;

    // The same, but of three numbers: the last one is written when the others are there.
    private int _contourCount;
    private double _length;
    private volatile int _edgeCount;

    // The arrays belong to the path from now on. There is at least one contour, each has more than its start, and none is empty.
    internal GeometryPath(PathVerb[] verbs, PointF64[] points)
    {
        _verbs = verbs;
        _points = points;
        IsFinite = PathData.TryGetBounds(verbs, points, out var bounds, out _controlBounds);
        Bounds = bounds;
    }

    /// <summary>Gets a path without contours.</summary>
    public static GeometryPath Empty { get; } = new([], []);

    /// <summary>Reads a path in the syntax of SVG, the text of the attribute <c>d</c>, such as <c>M0 50Q50 0 100 50Z</c>.</summary>
    /// <param name="text">The text. An empty one gives an empty path.</param>
    /// <remarks>
    /// All commands of SVG 2 are there. Lines and curves stay what they are, and arcs become the curves of <see cref="PathBuilder.ArcTo"/>.
    /// The time grows only with the length of the text.
    /// </remarks>
    /// <exception cref="FormatException">There is an error. The message says where, and what should be there.</exception>
    public static GeometryPath Parse(ReadOnlySpan<char> text)
    {
        var builder = new PathBuilder();
        var reader = new SvgPathReader(text, builder);
        return reader.TryRead() ? builder.Build() : throw new FormatException(reader.GetErrorMessage());
    }

    /// <summary>Reads a path in the syntax of SVG, as <see cref="Parse"/> does, but without an exception.</summary>
    /// <param name="text">The text. An empty one gives an empty path.</param>
    /// <param name="path">
    /// The path. If there is an error, it is everything before it: SVG draws that, so a program that shows files does not have to look at the
    /// result.
    /// </param>
    /// <returns><c>false</c> if there is an error.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out GeometryPath path) => TryParse(text, out path, out _);

    /// <summary>Reads a path in the syntax of SVG, as <see cref="Parse"/> does, and says where the first error is.</summary>
    /// <param name="text">The text. An empty one gives an empty path.</param>
    /// <param name="path">The path. If there is an error, it is everything before it, which is what SVG draws.</param>
    /// <param name="errorPosition">
    /// The index in the text of the first character that cannot be there, or of the number that is too large. It is the length of the text if
    /// something is missing at its end, and -1 without an error.
    /// </param>
    /// <returns><c>false</c> if there is an error.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out GeometryPath path, out int errorPosition)
    {
        var builder = new PathBuilder();
        var reader = new SvgPathReader(text, builder);
        var isValid = reader.TryRead();
        path = builder.Build();
        errorPosition = isValid ? -1 : reader.Position;
        return isValid;
    }

    /// <summary>
    /// Gets a comparer for paths with the same verbs and exactly the same points. It is for a dictionary or a cache that finds a path that was
    /// made again.
    /// </summary>
    public static IEqualityComparer<GeometryPath> ContentComparer { get; } = new Comparer();

    /// <summary>Gets what the path does, step by step. Each step takes its number of <see cref="Points"/>.</summary>
    public ReadOnlySpan<PathVerb> Verbs => _verbs;

    /// <summary>Gets the points of all <see cref="Verbs"/>, in their order.</summary>
    public ReadOnlySpan<PointF64> Points => _points;

    /// <summary>Gets whether there is no contour.</summary>
    public bool IsEmpty => _verbs.Length == 0;

    /// <summary>
    /// Gets whether all points are finite: neither infinite nor <c>NaN</c>. If one is not, nothing is drawn: the path has no lines, contains
    /// no point, and its bounds are empty.
    /// </summary>
    public bool IsFinite { get; }

    /// <summary>
    /// Gets the smallest rectangle around the lines and the curves, up to rounding errors. The control points of a curve can be outside.
    /// </summary>
    /// <remarks>
    /// Its right and its bottom edge go through the last points, so it is without a width or a height for a vertical or a horizontal line.
    /// A stroke needs more space.
    /// </remarks>
    public RectF64 Bounds { get; }

    /// <summary>Gets how much there is to draw. The path keeps it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PathSize GetSize()
    {
        if (_edgeCount == 0)
        {
            FindSize();
        }
        return new(_edgeCount - 1, _contourCount, _length);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FindSize()
    {
        var size = PathData.GetSize(_verbs, _points);
        (_contourCount, _length) = (size.ContourCount, size.Length);
        _edgeCount = size.EdgeCount + 1;
    }

    internal double MaxContourLength => PathData.GetMaxContourLength(_controlBounds, _points.Length);

    /// <summary>Gets the simple shape that this path has, also if it was made by lines, or by a transform that keeps the shape.</summary>
    /// <remarks>
    /// The points must be where <see cref="PathBuilder"/> puts them for such a shape, up to a billionth of its size. They can start at
    /// another corner and go in the other direction.
    /// </remarks>
    public PathShape Shape
    {
        get
        {
            if (_shape == 0)
            {
                _shape = (int)(IsFinite ? PathShapeFinder.Find(_verbs, _points, Bounds, out _) : PathShape.General) + 1;
            }
            return (PathShape)(_shape - 1);
        }
    }

    /// <summary>
    /// Gets whether this is one contour without a dent, whose area is convex. The control points decide, so a curve with crossed control
    /// points can be convex although this is <c>false</c>.
    /// </summary>
    public bool IsConvex
    {
        get
        {
            if (_convexity == 0)
            {
                _convexity = PathShapeFinder.IsConvex(this) ? 1 : -1;
            }
            return _convexity > 0;
        }
    }

    /// <summary>Gets the two ends if this path is a <see cref="PathShape.Line"/>.</summary>
    public bool TryGetLine(out PointF64 start, out PointF64 end)
    {
        var isLine = Shape == PathShape.Line;
        (start, end) = isLine ? (_points[0], _points[1]) : default;
        return isLine;
    }

    /// <summary>Gets the rectangle if this path is a <see cref="PathShape.Rectangle"/>.</summary>
    public bool TryGetRect(out RectF64 rect)
    {
        var isRect = Shape == PathShape.Rectangle;
        rect = isRect ? Bounds : default;
        return isRect;
    }

    /// <summary>
    /// Gets the rectangle and its corners if this path is a <see cref="PathShape.RoundedRectangle"/>, a <see cref="PathShape.Rectangle"/> or
    /// an <see cref="PathShape.Ellipse"/>, which are special cases of it.
    /// </summary>
    public bool TryGetRoundedRect(out RoundedRectF64 roundedRect)
    {
        if (Shape is PathShape.General or PathShape.Line)
        {
            roundedRect = default;
            return false;
        }
        PathShapeFinder.Find(_verbs, _points, Bounds, out roundedRect);
        return true;
    }

    /// <summary>Gets the rectangle around the ellipse if this path is an <see cref="PathShape.Ellipse"/>.</summary>
    public bool TryGetEllipse(out RectF64 bounds)
    {
        var isEllipse = Shape == PathShape.Ellipse;
        bounds = isEllipse ? Bounds : default;
        return isEllipse;
    }

    /// <summary>Returns whether a point is inside of the path, filled with <see cref="FillRule.NonZero"/>.</summary>
    /// <inheritdoc cref="Contains(PointF64, FillRule)" path="/remarks" />
    /// <param name="point">The point, in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.</param>
    public bool Contains(PointF64 point) => Contains(point, FillRule.NonZero);

    /// <summary>Returns whether a point is inside of the filled path.</summary>
    /// <param name="point">The point, in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.</param>
    /// <param name="fillRule">What is inside where contours cross or contain each other.</param>
    /// <remarks>
    /// The curves themselves decide, not lines that are near them. Edges belong to a path as they do to a <see cref="RectF64"/>: the left and
    /// the top ones do, the right and the bottom ones do not. So a point is never in two shapes side by side, and never between them.
    /// </remarks>
    public bool Contains(PointF64 point, FillRule fillRule)
    {
        // Not Bounds: where a curve turns back, they can round to the other side of an edge that two shapes share.
        if (!_controlBounds.Contains(point))
        {
            return false;
        }
        var winding = PathWinding.GetWinding(_verbs, _points, point);
        return fillRule == FillRule.EvenOdd ? (winding & 1) != 0 : winding != 0;
    }

    /// <summary>Returns whether a point is inside of the path, filled with <see cref="FillRule.NonZero"/>, or on its outline.</summary>
    /// <inheritdoc cref="Touches(PointF64, FillRule)" path="/remarks" />
    /// <param name="point">The point, in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.</param>
    public bool Touches(PointF64 point) => Touches(point, FillRule.NonZero);

    /// <summary>Returns whether a point is inside of the filled path or on its outline. This is <c>isPointInPath</c> of a canvas.</summary>
    /// <param name="point">The point, in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.</param>
    /// <param name="fillRule">What is inside where contours cross or contain each other.</param>
    /// <remarks>
    /// All edges belong to the path, also the line that closes an open contour. A computed point is rarely exactly on an edge, so one also counts if it is
    /// closer to the outline than a millionth of the longer side of the <see cref="Bounds"/>. If the points of the path are farther apart than
    /// <see cref="double.MaxValue"/>, only its inside counts. With <see cref="Contains(PointF64, FillRule)"/>, a point is never in two shapes side by side.
    /// </remarks>
    public bool Touches(PointF64 point, FillRule fillRule)
        => Contains(point, fillRule) || (IsFinite && !IsEmpty && PathDistance.IsOnOutline(_verbs, _points, Bounds, _controlBounds, point, 1e-6));

    /// <summary>Returns whether a point is on the line of a stroke, with its joins, its caps and its dashes.</summary>
    /// <param name="point">The point, in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.</param>
    /// <param name="stroke">What the line looks like. To find a thin line near a pointer, use a wider one, without dashes.</param>
    /// <remarks>
    /// This is what <see cref="PathStroker"/> draws, with a tolerance of 1/4096 of the width. Only the part of the outline that is near the
    /// point is made, so this is fast for a long path too.
    /// </remarks>
    public bool StrokeContains(PointF64 point, in Stroke stroke)
    {
        if (!point.IsFinite || !(stroke.Width > 0 && double.IsFinite(stroke.Width)))
        {
            return false;
        }
        var counter = new WindingCounter(point);
        StrokeAt(point, stroke, ref counter);
        return counter.Winding != 0;
    }

    /// <summary>Returns whether a point is on the line of a stroke or on the edge of this line. This is <c>isPointInStroke</c> of a canvas.</summary>
    /// <param name="point">The point, in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <remarks>
    /// As <see cref="StrokeContains"/>, but all edges of the line belong to it. A point also counts if it is closer to an edge than a thousandth of the width.
    /// </remarks>
    public bool StrokeTouches(PointF64 point, in Stroke stroke)
    {
        if (!point.IsFinite || !(stroke.Width > 0 && double.IsFinite(stroke.Width)))
        {
            return false;
        }
        var distance = stroke.Width / 1000;
        var finder = new TouchFinder(point, distance);
        // The chord of a round cap can be inside the circle by the tolerance of the stroker.
        var tolerance = stroke.Width / (stroke.Cap == LineCap.Round || stroke.Join == LineJoin.Round ? 32768 : 4096);
        var complete = PathStroker.Stroke(_verbs, _points, stroke, Matrix3x2F64.Identity, Math.Max(tolerance, double.Epsilon),
            new RectF64(point, point).Inflate(distance), ref finder);
        if (!complete)
        {
            // The wider view or finer round caps can put a contour over the dash limit. A solid line fills gaps and can lose caps.
            // Test the outline of StrokeContains again with the same view and tolerance it uses.
            finder = new(point, distance);
            StrokeAt(point, stroke, ref finder);
        }
        return finder.HasTouched;
    }

    private void StrokeAt<TSink>(PointF64 point, in Stroke stroke, ref TSink sink) where TSink : ILineSink
        => PathStroker.Stroke(this, stroke, Matrix3x2F64.Identity, Math.Max(stroke.Width / 4096, double.Epsilon), new RectF64(point, point), ref sink);

    /// <summary>Makes a path with transformed points.</summary>
    /// <param name="transform">What to do with the points.</param>
    /// <returns>A new path, or this one if the matrix changes nothing.</returns>
    public GeometryPath Transform(in Matrix3x2F64 transform)
    {
        if (IsEmpty || transform.IsIdentity)
        {
            return this;
        }
        var points = new PointF64[_points.Length];
        transform.Transform(_points, points);
        return new(_verbs, points);
    }

    /// <summary>Writes the path in the syntax of SVG, for the attribute <c>d</c>, such as <c>M0 50Q50 0 100 50Z</c>.</summary>
    /// <returns>
    /// The text, the same in every culture. <see cref="Parse"/> makes a path with exactly the same verbs and points of it. A path that is not
    /// finite draws nothing, so its text is empty.
    /// </returns>
    public string ToSvgString() => SvgPathWriter.Write(this);

    private sealed class Comparer : IEqualityComparer<GeometryPath>
    {
        public bool Equals(GeometryPath? x, GeometryPath? y)
            => ReferenceEquals(x, y) || (x is not null && y is not null && MemoryMarshal.AsBytes(x.Verbs).SequenceEqual(MemoryMarshal.AsBytes(y.Verbs)) && MemoryMarshal.AsBytes(x.Points).SequenceEqual(MemoryMarshal.AsBytes(y.Points)));

        public int GetHashCode([DisallowNull] GeometryPath obj)
        {
            ArgumentNullException.ThrowIfNull(obj);
            if (obj._contentHash == 0)
            {
                var hash = new HashCode();
                hash.AddBytes(MemoryMarshal.AsBytes(obj.Verbs));
                hash.AddBytes(MemoryMarshal.AsBytes(obj.Points));
                var value = hash.ToHashCode();
                obj._contentHash = value == 0 ? 1 : value;
            }
            return obj._contentHash;
        }
    }
}
