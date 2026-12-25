// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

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
    ///     recorder.FillRoundedRect(shadow, Colors.Black.WithAlpha(0.2f));
    /// }
    /// recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.8f));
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

    internal void EndClip(long recording, int clip)
    {
        if (recording != _recording)
        {
            return;
        }

        // Only if the clip is still open. The ones in it end with it.
        for (var open = _clip; open != 0; open = _clips[open - 1].Parent)
        {
            if (open == clip)
            {
                _clip = _clips[open - 1].Parent;
                return;
            }
        }
    }

    private RecordingScope AddClip(GeometryPath path, FillRule fillRule, in Matrix3x2F64 transform, bool isOut)
        => AddClip(PictureCommandKind.Path, path.Bounds.IsEmpty ? 0 : AddObject(path), fillRule, path.Bounds, transform, isOut);

    private RecordingScope AddClip(PictureCommandKind kind, int shape, FillRule fillRule, RectF64 rect, in Matrix3x2F64 transform, bool isOut)
    {
        var bounds = rect.IsEmpty ? default : transform.TransformBounds(rect);
        var isNothing = bounds.IsEmpty || !bounds.IsFinite;
        var outer = _clip == 0 ? s_everything : _clips[_clip - 1].Bounds;
        bounds = isOut ? outer : isNothing ? default : RectF64.Intersect(bounds, outer);
        _clips.Add(isNothing && isOut
            ? new(PictureClipKind.None, default, 0, FillRule.NonZero, 0, _clip, bounds)
            : new(isOut ? PictureClipKind.Outside : PictureClipKind.Inside, kind, shape, fillRule, bounds.IsEmpty ? 0 : AddTransform(transform), _clip, bounds));
        _clip = _clips.Count;
        return new(this, _recording, _clip);
    }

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
