// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// Paths that the recorder copies: those that are still in a builder, and those whose stroke does not scale with them.
//
// The overloads with a builder have a lower priority, so that a call with null still means a GeometryPath.
public sealed partial class PictureRecorder
{
    // The points of a path with a matrix of its own, for one call.
    private UnsafeList<PointF64> _transformed = new();

    /// <summary>Fills a path that is still in its builder, with the rule <see cref="FillRule.NonZero"/>.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="paint">What fills it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Fill(PathBuilder path, Paint paint) => Fill(path, FillRule.NonZero, paint, Matrix3x2F64.Identity);

    /// <summary>Fills a path that is still in its builder, with the rule <see cref="FillRule.NonZero"/>.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Fill(PathBuilder path, Paint paint, in Matrix3x2F64 transform) => Fill(path, FillRule.NonZero, paint, transform);

    /// <summary>Fills a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <param name="paint">What fills it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Fill(PathBuilder path, FillRule fillRule, Paint paint) => Fill(path, fillRule, paint, Matrix3x2F64.Identity);

    /// <summary>Fills a path that is still in its builder.</summary>
    /// <remarks>
    /// This is for a path that is new in each frame, such as a chart that moves: nothing is allocated. The recorder copies the points, so the builder can
    /// change right after the call. A path that stays the same belongs into a <see cref="GeometryPath"/> or a <see cref="Picture"/>: a renderer keeps its
    /// tiles for the next frames, and makes the ones of a copy each time.
    /// </remarks>
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Fill(PathBuilder path, FillRule fillRule, Paint paint, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        switch (FindShape(path.Verbs, path.Points, out var bounds, out var rect, out var controlBounds))
        {
            case PathShape.Ellipse:
                FillEllipse(bounds, paint, transform);
                break;
            case PathShape.Rectangle or PathShape.RoundedRectangle:
                FillRoundedRect(rect, paint, transform);
                break;
            default:
                if (!bounds.IsEmpty && TryAddBounds(bounds, paint, transform))
                {
                    Add(PictureCommandKind.PathCopy, CopiedPaths.Add(path.Verbs, path.Points, bounds, controlBounds), 0, paint, transform, fillRule);
                }
                break;
        }
    }

    /// <summary>Draws the outline of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. The ends of contours that are not closed have caps.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <param name="paint">What fills the line.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Stroke(PathBuilder path, in Stroke stroke, Paint paint) => Stroke(path, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. The ends of contours that are not closed have caps.</param>
    /// <param name="stroke">What the line looks like. Its width is in the space of the path.</param>
    /// <param name="paint">What fills the line.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Stroke(PathBuilder path, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        StrokeCopy(path.Verbs, path.Points, stroke, paint, transform);
    }

    /// <summary>Draws the outline of a path with a line that does not scale with the path.</summary>
    /// <inheritdoc cref="Stroke(GeometryPath, in Matrix3x2F64, in Stroke, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The path. The ends of contours that are not closed have caps.</param>
    /// <param name="pathTransform">The matrix from the space of the path to the one of the line. The line stays as it is.</param>
    /// <param name="stroke">What the line looks like. Its width and its dashes are in the space of the picture.</param>
    /// <param name="paint">What fills the line. A gradient is in the space of the picture too.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Stroke(GeometryPath path, in Matrix3x2F64 pathTransform, in Stroke stroke, Paint paint) => Stroke(path, pathTransform, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of a path with a line that does not scale with the path.</summary>
    /// <remarks>
    /// <para>
    /// With a matrix that has an inverse, this gives the same as <see cref="GeometryPath.Transform"/> and a stroke of the new path, but nothing is allocated. It
    /// is what SVG calls
    /// <c>non-scaling-stroke</c>, and what a canvas does with a path that was made with another matrix than its stroke.
    /// </para>
    /// <para>
    /// Nothing is drawn if <see cref="Matrix3x2F64.TryInvert"/> returns <c>false</c> for <paramref name="pathTransform"/>: it is not finite, or it makes a line
    /// or a point of everything, exactly or nearly.
    /// </para>
    /// </remarks>
    /// <param name="path">The path. The ends of contours that are not closed have caps.</param>
    /// <param name="pathTransform">The matrix from the space of the path to the one of the line. The line stays as it is.</param>
    /// <param name="stroke">What the line looks like. Its width and its dashes are in the space of the line.</param>
    /// <param name="paint">What fills the line. A gradient is in the space of the line too.</param>
    /// <param name="transform">The matrix from the space of the line to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <example>
    /// A path in a unit square becomes 300 wide and 200 high, and its line is 2 wide everywhere:
    /// <code>
    /// recorder.Stroke(leaf, Matrix3x2F64.CreateScale(300, 200), new Stroke(2), Colors.Teal);
    /// </code>
    /// </example>
    public void Stroke(GeometryPath path, in Matrix3x2F64 pathTransform, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (pathTransform.IsIdentity)
        {
            Stroke(path, stroke, paint, transform);
        }
        else
        {
            StrokeTransformed(path.Verbs, path.Points, pathTransform, stroke, paint, transform);
        }
    }

    /// <summary>Draws the outline of a path that is still in its builder, with a line that does not scale with the path.</summary>
    /// <inheritdoc cref="Stroke(GeometryPath, in Matrix3x2F64, in Stroke, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. The ends of contours that are not closed have caps.</param>
    /// <param name="pathTransform">The matrix from the space of the path to the one of the line. The line stays as it is.</param>
    /// <param name="stroke">What the line looks like. Its width and its dashes are in the space of the picture.</param>
    /// <param name="paint">What fills the line. A gradient is in the space of the picture too.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Stroke(PathBuilder path, in Matrix3x2F64 pathTransform, in Stroke stroke, Paint paint) => Stroke(path, pathTransform, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of a path that is still in its builder, with a line that does not scale with the path.</summary>
    /// <inheritdoc cref="Stroke(GeometryPath, in Matrix3x2F64, in Stroke, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. The ends of contours that are not closed have caps.</param>
    /// <param name="pathTransform">The matrix from the space of the path to the one of the line. The line stays as it is.</param>
    /// <param name="stroke">What the line looks like. Its width and its dashes are in the space of the line.</param>
    /// <param name="paint">What fills the line. A gradient is in the space of the line too.</param>
    /// <param name="transform">The matrix from the space of the line to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public void Stroke(PathBuilder path, in Matrix3x2F64 pathTransform, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (pathTransform.IsIdentity)
        {
            StrokeCopy(path.Verbs, path.Points, stroke, paint, transform); // The product with 1 and the sum with 0 would change the sign of -0
        }
        else
        {
            StrokeTransformed(path.Verbs, path.Points, pathTransform, stroke, paint, transform);
        }
    }

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope Clip(PathBuilder path) => Clip(path, FillRule.NonZero, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope Clip(PathBuilder path, in Matrix3x2F64 transform) => Clip(path, FillRule.NonZero, transform);

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope Clip(PathBuilder path, FillRule fillRule) => Clip(path, fillRule, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed. A clip in another one shows what is in both.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope Clip(PathBuilder path, FillRule fillRule, in Matrix3x2F64 transform) => AddClip(path, fillRule, transform, isOut: false);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope ClipOut(PathBuilder path) => ClipOut(path, FillRule.NonZero, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope ClipOut(PathBuilder path, in Matrix3x2F64 transform) => ClipOut(path, FillRule.NonZero, transform);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">The builder of the path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap, and so hides what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope ClipOut(PathBuilder path, FillRule fillRule) => ClipOut(path, fillRule, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path that is still in its builder.</summary>
    /// <inheritdoc cref="Fill(PathBuilder, FillRule, Paint, in Matrix3x2F64)" path="/remarks" />
    /// <param name="path">
    /// The builder of the path. Every contour counts as closed. In another clip, only what is in that one and outside of the path can be seen.
    /// </param>
    /// <param name="fillRule">What is inside where contours overlap, and so hides what is drawn.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)]
    public RecordingScope ClipOut(PathBuilder path, FillRule fillRule, in Matrix3x2F64 transform) => AddClip(path, fillRule, transform, isOut: true);

    private RecordingScope AddClip(PathBuilder path, FillRule fillRule, in Matrix3x2F64 transform, bool isOut)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (FindShape(path.Verbs, path.Points, out var bounds, out var rect, out var controlBounds) is not (PathShape.General or PathShape.Line))
        {
            return isOut ? ClipOut(rect, transform) : Clip(rect, transform);
        }
        return AddClip(PictureCommandKind.PathCopy, bounds.IsEmpty ? 0 : CopiedPaths.Add(path.Verbs, path.Points, bounds, controlBounds), fillRule, bounds, transform, isOut);
    }

    private void StrokeTransformed(
        ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Matrix3x2F64 pathTransform, in Stroke stroke, in Paint paint, in Matrix3x2F64 transform)
    {
        if (!pathTransform.TryInvert(out _))
        {
            return;
        }
        _transformed.Clear();
        _transformed.UnsafeSetCount(points.Length);
        pathTransform.Transform(points, _transformed.AsSpan());
        StrokeCopy(verbs, _transformed.AsSpan(), stroke, paint, transform);
    }

    private void StrokeCopy(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Stroke stroke, in Paint paint, in Matrix3x2F64 transform)
    {
        var shape = FindShape(verbs, points, out var bounds, out var rect, out var controlBounds);
        if (shape == PathShape.Line)
        {
            StrokeLine(points[0], points[1], stroke, paint, transform);
        }
        else if (shape != PathShape.General && stroke.Dashes.IsEmpty)
        {
            // With dashes, it matters at which corner the path starts, and in which direction it goes. An ellipse has a formula of its own.
            if (shape == PathShape.Ellipse)
            {
                StrokeEllipse(bounds, stroke, paint, transform);
            }
            else
            {
                StrokeRoundedRect(rect, stroke, paint, transform);
            }
        }
        else if (!verbs.IsEmpty && TryAddStrokeBounds(bounds, stroke.GetReach(hasCorners: true), stroke, paint, transform))
        {
            Add(PictureCommandKind.PathCopy, CopiedPaths.Add(verbs, points, bounds, controlBounds), AddStroke(stroke), paint, transform);
        }
    }

    // Finds the simple shape of a path, as GeometryPath.Shape does. One that is not finite is general, and its bounds have no size and no place.
    private static PathShape FindShape(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, out RectF64 bounds, out RoundedRectF64 rect, out RectF64 controlBounds)
    {
        if (PathData.TryGetBounds(verbs, points, out bounds, out controlBounds))
        {
            return PathShapeFinder.Find(verbs, points, bounds, out rect);
        }
        (bounds, rect) = (new(double.NaN, double.NaN, double.NaN, double.NaN), default);
        return PathShape.General;
    }
}
