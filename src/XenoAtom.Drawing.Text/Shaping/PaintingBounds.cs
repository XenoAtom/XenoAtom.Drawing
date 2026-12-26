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
    private UnsafeList<bool> _groups = new(); // For each open group, whether what is under it has no end.
    private RectF64 _bounds;
    private bool _isEndless;

    /// <summary>
    /// Gets whether a fill has no clip. It can still have an end, when a group limits it to something else. A painter needs a clip around the
    /// glyph then.
    /// </summary>
    public bool NeedsClip { get; private set; }

    /// <summary>Gets the rectangle. It is empty when nothing is drawn, and when the painting has no end, because a painter cannot draw that.</summary>
    public RectF64 Bounds => _isEndless || !_bounds.IsFinite ? default : _bounds;

    public void PushTransform(in Matrix3x2F64 transform) => _transforms.Add(_transforms.Count > 0 ? transform * _transforms.Peek() : transform);

    public void PopTransform() => _transforms.Pop();

    public void PushClip(GeometryPath outline) => PushClip(outline.Bounds);

    public void PushClip(RectF64 rect)
    {
        rect = Transform(rect);
        _clips.Add(_clips.Count > 0 ? RectF64.Intersect(_clips.Peek(), rect) : rect);
    }

    public void PopClip() => _clips.Pop();

    public void PushGroup()
    {
        _groups.Add(_isEndless);
        _isEndless = false;
    }

    public void PopGroup(BlendMode mode)
    {
        // What the specification of COLR says for each mode. A result with an end is inside of the clips of the other fills.
        var backdrop = _groups.Pop();
        _isEndless = mode switch
        {
            BlendMode.Clear => false,
            BlendMode.Source or BlendMode.SourceOut => _isEndless,
            BlendMode.Destination or BlendMode.DestinationOut => backdrop,
            BlendMode.SourceIn or BlendMode.DestinationIn => _isEndless && backdrop,
            _ => _isEndless || backdrop,
        };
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
            NeedsClip = _isEndless = true;
        }
        else
        {
            _bounds = RectF64.Union(_bounds, _clips.Peek());
        }
    }
}
