// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Records the painting of a glyph as a picture. One painter can record many glyphs, one after the other.</summary>
/// <remarks>
/// It has what the layers and the bitmaps of a font need: colors in an outline or a rectangle, and bitmaps. It has no gradients, no groups, and no
/// outline that cuts another one or a bitmap.
/// </remarks>
internal sealed class GlyphPainter : IGlyphPainter
{
    // The bitmaps of fonts are small. A larger one is an attack.
    private static readonly BitmapDecodeOptions s_options = new() { MaxWidth = 2048, MaxHeight = 2048, MaxMemory = 64 << 20, IgnoreUnsupportedProfile = true };

    private readonly PictureRecorder _recorder = new();
    private UnsafeList<Matrix3x2F64> _transforms = new();
    private UnsafeList<PaintingClip> _clips = new();
    private RectF64 _bounds;
    private Color _textColor;
    private bool _isComplete;

    // The clip with the only outline that is open, or -1.
    private int _outline;

    /// <summary>Gets whether something in the last glyph has the color of the text.</summary>
    public bool HasTextColor { get; private set; }

    /// <summary>Gets about how many bytes the picture of the last glyph has.</summary>
    public long Size { get; private set; }

    private ref readonly Matrix3x2F64 Transform => ref _transforms.UnsafeGetRefAt(_transforms.Count - 1);

    /// <summary>Records a glyph.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">Its number.</param>
    /// <param name="textColor">The color of the text. The alpha of all other colors is multiplied with its alpha.</param>
    /// <param name="picture">The picture, in the space of the glyph.</param>
    /// <returns><c>false</c> if the glyph is not a painting, or if it needs something that this painter does not have.</returns>
    public bool TryRecord(GlyphSource source, uint glyph, Color textColor, [NotNullWhen(true)] out Picture? picture)
    {
        // The last one can have ended with an exception.
        _recorder.Clear();
        _transforms.Clear();
        _clips.Clear();
        _transforms.Add(Matrix3x2F64.Identity);
        (_bounds, _textColor, _isComplete, _outline, HasTextColor, Size) = (source.GetBounds(glyph), textColor, true, -1, false, 256);
        picture = source.TryPaint(glyph, this) && _isComplete ? _recorder.Finish() : null;
        return picture is not null;
    }

    /// <inheritdoc />
    public void PushTransform(in Matrix3x2F64 matrix) => _transforms.Add(matrix * Transform);

    /// <inheritdoc />
    public void PopTransform() => _transforms.Pop();

    /// <inheritdoc />
    public void PushClip(GeometryPath outline)
    {
        // Two outlines need more than one shape.
        _isComplete &= _outline < 0;
        _outline = _clips.Count;
        _clips.Add(new(outline, Transform, default));
    }

    /// <inheritdoc />
    public void PushClip(RectF64 rect) => _clips.Add(new(null, default, _recorder.Clip(rect, Transform)));

    /// <inheritdoc />
    public void PopClip()
    {
        var clip = _clips.Pop();
        clip.Scope.Dispose();
        if (_outline == _clips.Count)
        {
            _outline = -1;
        }
    }

    /// <inheritdoc />
    public void PushGroup() => _isComplete = false;

    /// <inheritdoc />
    public void PopGroup(BlendMode mode)
    {
    }

    /// <inheritdoc />
    public void Fill(GlyphColor color)
    {
        if (!_isComplete)
        {
            return;
        }

        HasTextColor |= color.IsTextColor;
        var value = color.Resolve(_textColor);
        var paint = new Paint(color.IsTextColor ? value : value.WithAlpha(value.A * _textColor.A));
        if (_outline < 0)
        {
            // The clips say where. An edge of this rectangle would cut the same pixels again, so it is farther outside.
            _recorder.FillRect(_bounds.Inflate(1), paint);
            return;
        }
        ref readonly var clip = ref _clips.UnsafeGetRefAt(_outline);
        _recorder.Fill(clip.Outline!, paint, clip.Matrix);
        Size += 128 + clip.Outline!.Points.Length * 16L;
    }

    /// <inheritdoc />
    public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors) => _isComplete = false;

    /// <inheritdoc />
    public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors) => _isComplete = false;

    /// <inheritdoc />
    public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors) => _isComplete = false;

    /// <inheritdoc />
    public void DrawBitmap(in GlyphBitmap bitmap)
    {
        _isComplete &= _outline < 0;
        if (!_isComplete)
        {
            return;
        }

        Bitmap image;
        if (bitmap.Format == GlyphBitmapFormat.File)
        {
            try
            {
                image = Bitmap.Decode(bitmap.Data, s_options);
            }
            catch (BitmapDecodeException)
            {
                // As if the font did not have it
                _isComplete = false;
                return;
            }
        }
        else
        {
            image = new(bitmap.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Premultiplied, bitmap.Data);
        }
        _recorder.DrawImage(image, bitmap.Bounds, new() { Opacity = _textColor.A }, Transform);
        Size += image.Pixels.Length;
    }

    private readonly struct PaintingClip(GeometryPath? outline, in Matrix3x2F64 matrix, RecordingScope scope)
    {
        public readonly GeometryPath? Outline = outline;
        public readonly Matrix3x2F64 Matrix = matrix;
        public readonly RecordingScope Scope = scope;
    }
}
