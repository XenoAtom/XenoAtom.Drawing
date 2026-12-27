// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes the outline of a stroke, as closed contours of lines.</summary>
/// <remarks>
/// <para>
/// Fill the outline with <see cref="FillRule.NonZero"/>. It covers some places several times, always with the same direction, so
/// <see cref="FillRule.EvenOdd"/> would leave holes.
/// </para>
/// <para>
/// The stroke is made in the space of the path, and the matrix transforms the result: with an uneven scale, a line is wider in one
/// direction than in the other. The tolerance is a promise about what the matrix gives: no edge of the outline is farther from the exact one.
/// Where two edges cross, the corner between them can be farther, because both can be wrong. A line that is thinner than the tolerance keeps
/// its width.
/// </para>
/// <para>
/// A contour without a length, such as a line from a point to itself, is a dot with <see cref="LineCap.Round"/>, a square with
/// <see cref="LineCap.Square"/>, and nothing with <see cref="LineCap.Butt"/>. A contour that is only a move draws nothing. Where a curve
/// turns back on the spot, the line turns there as with a round join. A line shorter than 1/512 of the tolerance makes no corner, because
/// its direction can be a rounding error.
/// </para>
/// <para>
/// With a view, only what somebody can see is made, which is much faster for a drawing that is larger than its window. An edge that reaches
/// into the view has the same two ends as without one, so a stroke that is drawn in parts has the same pixels as the whole one. Outside of
/// the view, the outline is closed in any way.
/// </para>
/// <para>
/// Some limits keep the time and the memory small. A curve has enough lines for the tolerance up to a size, or a width, of about a hundred
/// million times the tolerance. A contour that would have more than 262,144 dashes and gaps is solid. Round caps can lower that limit.
/// With a view, only the patterns near it count, up to 10¹² patterns in the whole contour. There is no outline if a point, the width or the
/// matrix is not finite. In the space of the stroke, the largest absolute coordinate plus the radius must not exceed 10⁷⁰ and the width
/// must be above 10⁻⁶⁰. For an uneven scale, the larger scale counts in both directions.
/// </para>
/// </remarks>
public static class PathStroker
{
    /// <summary>Gives the outline of a stroke to a sink.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="path">The path.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="transform">What to do with the outline.</param>
    /// <param name="tolerance">
    /// The largest distance between the outline and the exact one, after the matrix. For a matrix that gives pixels, see
    /// <see cref="PathFlattener.DefaultTolerance"/>.
    /// </param>
    /// <param name="sink">What takes the lines. All contours are closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Stroke<TSink>(GeometryPath path, in Stroke stroke, in Matrix3x2F64 transform, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
        => Stroke(path, stroke, transform, tolerance, PathFlattener.Everything, ref sink);

    /// <summary>Gives the outline of a stroke to a sink, without most of what is outside of a view.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="path">The path.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="transform">What to do with the outline.</param>
    /// <param name="tolerance">
    /// The largest distance between the outline and the exact one, after the matrix. For a matrix that gives pixels, see
    /// <see cref="PathFlattener.DefaultTolerance"/>.
    /// </param>
    /// <param name="view">
    /// The part that somebody sees, after the matrix. In there, the outline is the same as without a view. Dashes, lines and parts of curves
    /// that do not reach it are left out, and the outline is closed where they were.
    /// </param>
    /// <param name="sink">What takes the lines. All contours are closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Stroke<TSink>(GeometryPath path, in Stroke stroke, in Matrix3x2F64 transform, double tolerance, RectF64 view, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(path);
        Stroke(path.Verbs, path.Points, stroke, transform, tolerance, view, ref sink);
    }

    /// <summary>Gives the outline of the stroke of a path that is still in its builder to a sink.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="builder">The builder of the path. It does not change.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="transform">What to do with the outline.</param>
    /// <param name="tolerance">The largest distance between the outline and the exact one, after the matrix.</param>
    /// <param name="sink">What takes the lines. All contours are closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Stroke<TSink>(PathBuilder builder, in Stroke stroke, in Matrix3x2F64 transform, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
        => Stroke(builder, stroke, transform, tolerance, PathFlattener.Everything, ref sink);

    /// <summary>Gives the outline of the stroke of a path that is still in its builder to a sink, without most of what is outside of a view.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="builder">The builder of the path. It does not change.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="transform">What to do with the outline.</param>
    /// <param name="tolerance">The largest distance between the outline and the exact one, after the matrix.</param>
    /// <param name="view">The part that somebody sees, after the matrix. In there, the outline is the same as without a view.</param>
    /// <param name="sink">What takes the lines. All contours are closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Stroke<TSink>(PathBuilder builder, in Stroke stroke, in Matrix3x2F64 transform, double tolerance, RectF64 view, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(builder);
        Stroke(builder.Verbs, builder.Points, stroke, transform, tolerance, view, ref sink);
    }

    /// <summary>Makes a path of the outline of a stroke.</summary>
    /// <param name="path">The path.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="transform">What to do with the outline.</param>
    /// <param name="tolerance">The largest distance between the outline and the exact one, after the matrix.</param>
    /// <returns>A path of closed contours of lines. It is empty if the stroke draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static GeometryPath Stroke(GeometryPath path, in Stroke stroke, in Matrix3x2F64 transform, double tolerance)
    {
        var outline = new PathBuilder();
        Stroke(path, stroke, transform, tolerance, ref outline);
        return outline.Build();
    }

    /// <summary>Gives the outline of a stroke to a sink, without most of what is outside of a view.</summary>
    /// <returns><c>false</c> if a contour is solid because it has too many dashes.</returns>
    internal static bool Stroke<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Stroke stroke, in Matrix3x2F64 transform, double tolerance,
        RectF64 view, ref TSink sink, in RectF64 dashView = default, SizeF64 offset = default, Action? check = null) where TSink : ILineSink, allows ref struct
    {
        PathFlattener.CheckTolerance(tolerance);
        if (!StrokeSpace.TryCreate(points, stroke, transform, tolerance, out var space, out var bounds))
        {
            return true;
        }

        var lists = StrokeLists.Rent();
        try
        {
            lists.Check = check;
            ref var whole = ref lists.View;
            if (!dashView.IsEmpty)
            {
                // Count in the same place for every redraw. Only the finished outlines move to the tiles.
                whole = ref lists.DashView;
                if (!whole.TrySet(dashView, bounds, space, stroke))
                {
                    return true;
                }
                lists.View.TrySet(view, bounds, space, stroke);
            }
            else if (!lists.View.TrySet(view, bounds, space, stroke))
            {
                return true;
            }
            if (offset != default)
            {
                // A stretch must round at the same place before and after a redraw.
                if (space.HasAfter)
                {
                    space.Offset = offset;
                }
                else
                {
                    space.After = Matrix3x2F64.CreateTranslation(offset);
                    space.HasAfter = true;
                }
            }
            lists.HasTooManyDashes = false;
            var outline = new StrokeOutline(space, stroke, lists);
            var hasDashes = stroke.DashArray is not null && DashWalker.TryCreate(stroke, space, lists);
            var pointIndex = 0;
            for (var i = 0; i < verbs.Length;)
            {
                if ((i & 4095) == 4095)
                {
                    check?.Invoke();
                }
                // The contour: a move, the segments, and perhaps its end.
                int first = i++, firstPoint = pointIndex++;
                var isClosed = false;
                while (!isClosed && i < verbs.Length && verbs[i] != PathVerb.Move)
                {
                    if ((i & 4095) == 4095)
                    {
                        check?.Invoke();
                    }
                    isClosed = verbs[i] == PathVerb.Close;
                    pointIndex += verbs[i++] switch { PathVerb.Line => 1, PathVerb.Quadratic => 2, PathVerb.Cubic => 3, _ => 0 };
                }

                // A move alone draws nothing.
                var contour = verbs[first..i];
                var contourPoints = points[firstPoint..pointIndex];
                if (contour.Length == 1 || (whole.IsLimited && whole.IsHidden(space.Before.TransformBounds(RectF64.FromPoints(contourPoints))))
                    || (hasDashes && lists.Dashes.TryAddContour(contour, contourPoints, space, whole, ref outline, ref sink)))
                {
                    continue;
                }

                outline.Begin(space.Before.Transform(contourPoints[0]), isClosed);
                AddSegments(contour, contourPoints, space, ref outline, check);
                if (!isClosed)
                {
                    outline.EndOpen(space.Across);
                }
                else if (!outline.EndClosed(space.Across))
                {
                    AddSegments(contour, contourPoints, space, ref outline, check);
                }
                outline.Write(space, ref sink);
            }
            return !lists.HasTooManyDashes;
        }
        finally
        {
            lists.Return();
        }
    }

    private static void AddSegments(ReadOnlySpan<PathVerb> contour, ReadOnlySpan<PointF64> points, in StrokeSpace space, ref StrokeOutline outline, Action? check)
    {
        var segments = new StrokeSegments(contour, points, space.Before, outline.Shortest2);
        var count = 0;
        while (!outline.IsDone && segments.MoveNext())
        {
            if ((++count & 4095) == 0)
            {
                check?.Invoke();
            }
            if (segments.Current.IsCurve)
            {
                outline.AddCurve(segments.Current.Curve);
            }
            else
            {
                outline.AddLine(segments.Current.End, false);
            }
        }
    }
}
