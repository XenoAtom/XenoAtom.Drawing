// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes the outline of a stroke, as closed contours of lines.</summary>
/// <remarks>
/// <para>
/// Fill the outline with <see cref="FillRule.NonZero"/>. It can cover a place several times, but always with the same direction.
/// </para>
/// </remarks>
public static class PathStroker
{
    /// <summary>Gives the outline of a stroke to a sink.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="path">The path.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="matrix">What to do with the outline.</param>
    /// <param name="tolerance">
    /// The largest distance between the outline and the exact one, after the matrix. For a matrix that gives pixels, see
    /// <see cref="PathFlattener.DefaultTolerance"/>.
    /// </param>
    /// <param name="sink">What takes the lines. All contours are closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Stroke<TSink>(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(path);
        Stroke(path.Verbs, path.Points, stroke, matrix, tolerance, ref sink);
    }

    /// <summary>Gives the outline of the stroke of a path that is still in its builder to a sink.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="builder">The builder of the path. It does not change.</param>
    /// <param name="stroke">What the line looks like, in the space of the path.</param>
    /// <param name="matrix">What to do with the outline.</param>
    /// <param name="tolerance">The largest distance between the outline and the exact one, after the matrix.</param>
    /// <param name="sink">What takes the lines. All contours are closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Stroke<TSink>(PathBuilder builder, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(builder);
        Stroke(builder.Verbs, builder.Points, stroke, matrix, tolerance, ref sink);
    }

    private static void Stroke<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        PathFlattener.CheckTolerance(tolerance);
        if (!StrokeSpace.TryCreate(points, stroke, matrix, tolerance, out var space))
        {
            return;
        }

        var outline = new StrokeOutline(space, stroke);
        var hasDashes = DashWalker.TryCreate(stroke, space, out var walker);
        var pointIndex = 0;
        for (var i = 0; i < verbs.Length;)
        {
            // The contour: a move, the segments, and perhaps its end.
            int first = i++, firstPoint = pointIndex++;
            var isClosed = false;
            while (!isClosed && i < verbs.Length && verbs[i] != PathVerb.Move)
            {
                isClosed = verbs[i] == PathVerb.Close;
                pointIndex += verbs[i++] switch { PathVerb.Line => 1, PathVerb.Quadratic => 2, PathVerb.Cubic => 3, _ => 0 };
            }

            // A move alone draws nothing.
            var contour = verbs[first..i];
            var contourPoints = points[firstPoint..pointIndex];
            if (contour.Length == 1 || (hasDashes && walker.TryAddContour(contour, contourPoints, ref outline, ref sink)))
            {
                continue;
            }

            var segments = new StrokeSegments(contour, contourPoints, space.Before, outline.Shortest2);
            outline.Begin(segments.Current.Start);
            while (segments.MoveNext())
            {
                if (segments.Current.IsCurve)
                {
                    outline.AddCurve(segments.Current.Curve);
                }
                else
                {
                    outline.AddLine(segments.Current.End);
                }
            }
            if (isClosed)
            {
                outline.EndClosed(space.Across);
            }
            else
            {
                outline.EndOpen(space.Across);
            }
            outline.Write(space, ref sink);
        }
        outline.Free();
    }
}
