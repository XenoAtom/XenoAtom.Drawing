// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

public sealed partial class PictureRecorder
{
    /// <summary>Starts a clip: what is drawn next can only be seen in a rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope Clip(RectF64 rect) => Clip(rect, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen in a rectangle.</summary>
    /// <param name="rect">The rectangle. A clip in another one shows what is in both.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope Clip(RectF64 rect, in Matrix3x2F64 transform)
        => AddClip(PictureCommandKind.Rect, rect.IsEmpty ? 0 : AddNumbers(rect), FillRule.NonZero, rect, transform, isOut: false);

    /// <summary>Starts a clip: what is drawn next can only be seen in a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope Clip(in RoundedRectF64 rect) => Clip(rect, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen in a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners. A clip in another one shows what is in both.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope Clip(in RoundedRectF64 rect, in Matrix3x2F64 transform)
    {
        if (rect.IsEmpty)
        {
            return Clip(default(RectF64), transform);
        }
        var kind = AddRoundedRect(rect, out var shape);
        return AddClip(kind, shape, FillRule.NonZero, rect.Rect, transform, isOut: false);
    }

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope Clip(GeometryPath path) => Clip(path, FillRule.NonZero, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope Clip(GeometryPath path, in Matrix3x2F64 transform) => Clip(path, FillRule.NonZero, transform);

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope Clip(GeometryPath path, FillRule fillRule) => Clip(path, fillRule, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen inside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed. A clip in another one shows what is in both.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope Clip(GeometryPath path, FillRule fillRule, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        return TryGetSimpleShape(path, out var rect) ? Clip(rect, transform) : AddClip(path, fillRule, transform, isOut: false);
    }

    /// <summary>Starts a clip: what is drawn next can only be seen where at least one of several shapes is.</summary>
    /// <inheritdoc cref="Clip(ReadOnlySpan{ClipShape}, in Matrix3x2F64)" path="/remarks" />
    /// <param name="shapes">The shapes. Without any, nothing can be seen.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentException">A shape is <c>default</c>, which has no path.</exception>
    /// <example>
    /// A <c>clipPath</c> of SVG with two paths:
    /// <code>
    /// using (recorder.Clip([new(ring) { FillRule = FillRule.EvenOdd }, new(leaf) { Transform = Matrix3x2F64.CreateRotation(0.5) }]))
    /// {
    ///     recorder.DrawImage(photo, box);
    /// }
    /// </code>
    /// </example>
    [OverloadResolutionPriority(-1)]
    public RecordingScope Clip(ReadOnlySpan<ClipShape> shapes) => Clip(shapes, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen where at least one of several shapes is.</summary>
    /// <remarks>
    /// <para>
    /// Clips in each other show what is in all of them, and this one what is in any of its shapes. Where edges meet in a pixel, 16 samples estimate their
    /// overlap. A tile with more than 255 edges keeps only the coverage of each pixel, so the estimate uses the product of the coverages.
    /// Do not nest the same joined clip in itself. The coverage of an edge can count twice, and the two renderers can differ there.
    /// </para>
    /// <para>
    /// A renderer makes the tiles of such a clip in each frame. For shapes that never change, one <see cref="GeometryPath"/> with all contours is faster, if
    /// they do not overlap or go in the same direction.
    /// </para>
    /// </remarks>
    /// <param name="shapes">The shapes. Without any, nothing can be seen. A clip in another one shows what is in both.</param>
    /// <param name="transform">
    /// The matrix from the space of the shapes, after the <see cref="ClipShape.Transform"/> of each, to the one of the picture. It does not change what is
    /// drawn.
    /// </param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentException">A shape is <c>default</c>, which has no path.</exception>
    [OverloadResolutionPriority(-1)] // So that null still means a GeometryPath
    public RecordingScope Clip(ReadOnlySpan<ClipShape> shapes, in Matrix3x2F64 transform)
    {
        foreach (ref readonly var shape in shapes)
        {
            if (shape.Path is null && shape.Builder is null)
            {
                throw new ArgumentException("A shape of the clip has no path.", nameof(shapes));
            }
        }

        var data = GetDataCounts();
        var first = AddNumbers([0]);
        var rule = FillRule.EvenOdd;
        var (count, last, bounds, outer) = (0, 0, default(RectF64), GetClipBounds());
        for (var i = 0; i < shapes.Length; i++)
        {
            ref readonly var shape = ref shapes[i];
            var matrix = shape.Transform * transform;
            RectF64 controlBounds = default;
            var rect = shape.Path?.Bounds ?? GetBounds(shape.Builder!, out controlBounds);
            var visible = rect.IsEmpty || !matrix.TryInvert(out _) ? default : matrix.TransformBounds(rect);
            visible = visible.IsFinite ? RectF64.Intersect(visible, outer) : default;
            if (visible.IsEmpty)
            {
                continue; // Nobody sees what it covers
            }
            var (kind, index) = shape.Path is { } path
                ? (PictureCommandKind.Path, AddObject(path))
                : (PictureCommandKind.PathCopy, CopiedPaths.Add(shape.Builder!.Verbs, shape.Builder.Points, rect, controlBounds));
            AddNumbers([index, (int)kind, (int)shape.FillRule, AddTransform(matrix)]);
            (count, last, bounds) = (count + 1, i, RectF64.Union(bounds, visible));
            _numbers[first] = count;
            // Keep the same edges whichever shape comes first. Tiles with another rule get their coverage.
            if (shape.FillRule != FillRule.EvenOdd)
            {
                rule = FillRule.NonZero;
            }
        }
        if (count > 1)
        {
            return AddClip(PictureClipKind.Inside, PictureCommandKind.Paths, first, rule, 0, bounds);
        }

        // A single one can be simple, and a renderer finds its tiles again.
        RemoveData(data);
        if (count == 0)
        {
            return Clip(default(RectF64));
        }
        ref readonly var single = ref shapes[last];
        return single.Path is { } singlePath ? Clip(singlePath, single.FillRule, single.Transform * transform) : Clip(single.Builder!, single.FillRule, single.Transform * transform);

        static RectF64 GetBounds(PathBuilder builder, out RectF64 controlBounds)
            => PathData.TryGetBounds(builder.Verbs, builder.Points, out var bounds, out controlBounds) ? bounds : default;
    }

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope ClipOut(RectF64 rect) => ClipOut(rect, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a rectangle.</summary>
    /// <param name="rect">The rectangle. In another clip, only what is in that one and outside of the rectangle can be seen.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope ClipOut(RectF64 rect, in Matrix3x2F64 transform) => ClipOut((RoundedRectF64)rect, transform);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <example>
    /// A shadow does not lie below the card, so the card can be transparent:
    /// <code>
    /// using (recorder.ClipOut(card))
    /// {
    ///     recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.2), Blur = 12 });
    /// }
    /// recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.8));
    /// </code>
    /// </example>
    public RecordingScope ClipOut(in RoundedRectF64 rect) => ClipOut(rect, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners. In another clip, only what is in that one and outside of the rectangle can be seen.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    public RecordingScope ClipOut(in RoundedRectF64 rect, in Matrix3x2F64 transform)
    {
        if (rect.IsEmpty)
        {
            return AddClip(PictureCommandKind.Rect, 0, FillRule.NonZero, default, transform, isOut: true);
        }
        var kind = AddRoundedRect(rect, out var shape);
        return AddClip(kind, shape, FillRule.NonZero, rect.Rect, transform, isOut: true);
    }

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope ClipOut(GeometryPath path) => ClipOut(path, FillRule.NonZero, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope ClipOut(GeometryPath path, in Matrix3x2F64 transform) => ClipOut(path, FillRule.NonZero, transform);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap, and so hides what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope ClipOut(GeometryPath path, FillRule fillRule) => ClipOut(path, fillRule, Matrix3x2F64.Identity);

    /// <summary>Starts a clip: what is drawn next can only be seen outside of a path.</summary>
    /// <param name="path">The path. Every contour counts as closed. In another clip, only what is in that one and outside of the path can be seen.</param>
    /// <param name="fillRule">What is inside where contours overlap, and so hides what is drawn.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture. It does not change what is drawn.</param>
    /// <returns>What ends the clip when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public RecordingScope ClipOut(GeometryPath path, FillRule fillRule, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        return TryGetSimpleShape(path, out var rect) ? ClipOut(rect, transform) : AddClip(path, fillRule, transform, isOut: true);
    }

    private RecordingScope AddClip(GeometryPath path, FillRule fillRule, in Matrix3x2F64 transform, bool isOut)
        => AddClip(PictureCommandKind.Path, path.Bounds.IsEmpty ? 0 : AddObject(path), fillRule, path.Bounds, transform, isOut);

    private RecordingScope AddClip(PictureCommandKind kind, int shape, FillRule fillRule, RectF64 rect, in Matrix3x2F64 transform, bool isOut)
    {
        var bounds = rect.IsEmpty ? default : transform.TransformBounds(rect);
        var isNothing = bounds.IsEmpty || !bounds.IsFinite;
        var outer = GetClipBounds();
        bounds = isOut ? outer : isNothing ? default : RectF64.Intersect(bounds, outer);
        return isNothing
            ? AddClip(isOut ? PictureClipKind.None : PictureClipKind.Inside, default, 0, FillRule.NonZero, 0, bounds)
            : AddClip(isOut ? PictureClipKind.Outside : PictureClipKind.Inside, kind, shape, fillRule, bounds.IsEmpty ? 0 : AddTransform(transform), bounds);
    }

    private RecordingScope AddClip(PictureClipKind kind, PictureCommandKind shapeKind, int shape, FillRule fillRule, int transform, RectF64 bounds)
    {
        _clips.Add(new(kind, shapeKind, shape, fillRule, transform, _clip, bounds));
        _clip = _clips.Count - _firstClip;
        return new(this, _recording, _layer, _clip);
    }

    // What can be seen in this layer, at most.
    private RectF64 GetClipBounds() => _clip == 0 ? s_everything : _clips[_firstClip + _clip - 1].Bounds;

    // A simple shape is one contour, so the rule does not matter.
    private static bool TryGetSimpleShape(GeometryPath path, out RoundedRectF64 shape)
    {
        if (path.TryGetRect(out var rect))
        {
            shape = rect;
            return true;
        }
        if (path.TryGetEllipse(out rect))
        {
            shape = new(rect, rect.Size * 0.5);
            return true;
        }
        return path.TryGetRoundedRect(out shape);
    }
}
