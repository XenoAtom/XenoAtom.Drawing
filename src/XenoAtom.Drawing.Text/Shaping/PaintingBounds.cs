// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Finds a rectangle around everything that a painting draws.</summary>
internal sealed class PaintingBounds : IGlyphPainter
{
    private UnsafeList<Matrix3x2F64> _transforms = new();
    private UnsafeList<RectF64> _clips = new();
    private RectF64 _bounds;
    private bool _isEndless;

    /// <summary>Gets the rectangle. It is empty when nothing is drawn, and when a fill has no clip, because a painter cannot draw that.</summary>
    public RectF64 Bounds => _isEndless || !_bounds.IsFinite ? default : _bounds;

    public void PushTransform(in Matrix3x2F64 matrix) => _transforms.Add(_transforms.Count > 0 ? matrix * _transforms.Peek() : matrix);

    public void PopTransform() => _transforms.Pop();

    public void PushClip(GeometryPath outline) => PushClip(outline.Bounds);

    public void PushClip(RectF64 rect)
    {
        rect = Transform(rect);
        _clips.Add(_clips.Count > 0 ? RectF64.Intersect(_clips.Peek(), rect) : rect);
    }

    public void PopClip() => _clips.Pop();

    // A group cannot draw outside of its clips, whatever its mode is.
    public void PushGroup()
    {
    }

    public void PopGroup(BlendMode mode)
    {
    }

    public void Fill(GlyphColor color) => Add();

    public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors) => Add();

    public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors) => Add();

    public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors) => Add();

    public void DrawBitmap(in GlyphBitmap bitmap)
    {
        PushClip(bitmap.Bounds);
        Add();
        PopClip();
    }

    private RectF64 Transform(RectF64 rect) => _transforms.Count > 0 && !rect.IsEmpty ? _transforms.Peek().TransformBounds(rect) : rect;

    private void Add()
    {
        if (_clips.Count == 0)
        {
            _isEndless = true;
        }
        else
        {
            _bounds = RectF64.Union(_bounds, _clips.Peek());
        }
    }
}
