// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Records the painting of a glyph as a picture. One painter can record many glyphs, one after the other.</summary>
/// <remarks>
/// A group is a layer. The recorder leaves out the ones that change nothing, but not one inside of an outline, whose edge has to cut the whole
/// group once. The painting itself is a group too: if the picture has effects, the renderer puts a layer around it.
/// </remarks>
internal sealed class GlyphPainter : IGlyphPainter
{
    // The bitmaps of fonts are small. A larger one is an attack.
    private static readonly BitmapDecodeOptions s_options = new() { MaxWidth = 2048, MaxHeight = 2048, MaxBytes = 64 << 20, IgnoreUnsupportedProfile = true };

    // Shown in the place of a bitmap whose pixels are not read
    private static readonly Bitmap s_empty = new(new(1, 1), BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded, [0, 0, 0, 0]);

    private readonly PictureRecorder _recorder = new();
    private UnsafeList<Matrix3x2F64> _transforms = new();
    private UnsafeList<PaintingClip> _clips = new();
    private UnsafeList<PaintingGroup> _groups = new();
    private UnsafeList<GradientStop> _stops = new();
    private RectF64 _bounds;
    private Color _textColor;
    private bool _isComplete;

    // The last clip with an outline in the current group, or -1. It is no clip of the recorder: a fill draws the outline. Only when it cuts
    // another outline or a group, it becomes one.
    private int _outline;

    /// <summary>
    /// Gets whether the pictures have the pixels of the bitmaps in the font. Without them, a picture only says what its glyph costs, together with
    /// <see cref="PixelsOfBitmaps"/>, and no file is decoded for it.
    /// </summary>
    public bool ReadsPixels { get; init; } = true;

    /// <summary>Gets how many pixels the bitmaps of the last glyph have together.</summary>
    public double PixelsOfBitmaps { get; private set; }

    /// <summary>Gets whether something in the last glyph has the color of the text.</summary>
    public bool HasTextColor { get; private set; }

    /// <summary>Gets about how many bytes the picture of the last glyph has.</summary>
    public long Size { get; private set; }

    private ref readonly Matrix3x2F64 Transform => ref _transforms.UnsafeGetRefAt(_transforms.Count - 1);

    /// <summary>Records a glyph.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">Its number.</param>
    /// <param name="textColor">The color of the text, without its alpha: a picture can be drawn with any opacity.</param>
    /// <param name="picture">The picture, in the space of the glyph.</param>
    /// <returns><c>false</c> if the glyph is not a painting, or if it needs something that this painter does not have.</returns>
    public bool TryRecord(GlyphSource source, uint glyph, Color textColor, [NotNullWhen(true)] out Picture? picture)
    {
        const int entrySize = 256;
        _transforms.Clear();
        _stops.Clear();
        _transforms.Add(Matrix3x2F64.Identity);
        (_bounds, _textColor, _isComplete, _outline, HasTextColor, Size, PixelsOfBitmaps) = (source.GetBounds(glyph), textColor.WithAlpha(1), true, -1, false, entrySize, 0);
        picture = null;
        try
        {
            if (!source.TryPaint(glyph, this) || !_isComplete)
            {
                return false;
            }
            Size += _recorder.RecordedBytes;
            picture = _recorder.Finish();
            return true;
        }
        finally
        {
            // Finish clears a successful recording. A rejected or interrupted glyph can own bitmaps too.
            if (picture is null)
            {
                _recorder.Clear();
                Size = entrySize;
            }
            _clips.Clear();
            _groups.Clear();
        }
    }

    /// <inheritdoc />
    public void PushTransform(in Matrix3x2F64 transform) => _transforms.Add(transform * Transform);

    /// <inheritdoc />
    public void PopTransform() => _transforms.Pop();

    /// <inheritdoc />
    public void PushClip(GeometryPath outline)
    {
        _clips.Add(new(outline, Transform, ClipToOutline(), _outline));
        _outline = _clips.Count - 1;
        Size += 128 + outline.Points.Length * 16L;
    }

    /// <inheritdoc />
    public void PushClip(RectF64 rect) => _clips.Add(new(null, default, _recorder.Clip(rect, Transform), _outline));

    /// <inheritdoc />
    public void PopClip()
    {
        var clip = _clips.Pop();
        clip.Scope.Dispose();
        _outline = clip.OutlineBefore;
    }

    /// <inheritdoc />
    public void PushGroup()
    {
        var clip = ClipToOutline();
        _groups.Add(new(_recorder.Layer(1), clip, _outline));
        _outline = -1;
        Size += 128;
    }

    /// <inheritdoc />
    public void PopGroup(BlendMode mode)
    {
        var group = _groups.Pop();
        _recorder.ChangeLayer(mode, isCutOnce: group.OutlineBefore >= 0);
        group.Layer.Dispose();
        group.Clip.Dispose();
        _outline = group.OutlineBefore;
    }

    /// <inheritdoc />
    public void Fill(GlyphColor color) => Fill(GetColor(color), 128);

    /// <inheritdoc />
    public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors)
    {
        if (TryGetSpaceOfGradient(out var space) && TryAddStops(colors, out var first, out var last))
        {
            var way = end - start;
            Fill(new LinearGradient(start + way * first, start + way * last, GetStops(first, last)) { Interpolation = ColorSpace.Linear, Spread = colors.Spread, Transform = space });
        }
    }

    /// <inheritdoc />
    public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors)
    {
        if (!TryGetSpaceOfGradient(out var space) || !TryAddStops(colors, out var first, out var last))
        {
            return;
        }

        // The colors of a font can start or end where the radius is below 0. No point is on such a circle, but a paint does not take it.
        var (way, growth) = (endCenter - startCenter, endRadius - startRadius);
        var tip = -startRadius / growth;
        if ((growth > 0 && first < tip) || (growth < 0 && last > tip))
        {
            if (colors.Spread == GradientSpread.Pad)
            {
                // Some stops are before the start or after the end then.
                (first, last) = growth > 0 ? (tip, last > tip ? last : tip + 1) : (first < tip ? first : tip - 1, tip);
            }
            else
            {
                // The next repetitions have the same colors. If they change their direction, it is each second one.
                var length = (last - first) * (colors.Spread == GradientSpread.Reflect ? 2 : 1);
                var distance = growth > 0 ? Math.Ceiling((tip - first) / length) * length : Math.Floor((tip - last) / length) * length;
                foreach (ref var stop in _stops.AsSpan())
                {
                    stop = stop with { Offset = stop.Offset + distance };
                }
                (first, last) = (first + distance, last + distance);
            }
        }
        var (firstRadius, lastRadius) = (Math.Max(startRadius + growth * first, 0), Math.Max(startRadius + growth * last, 0));
        Fill(new RadialGradient(startCenter + way * first, firstRadius, startCenter + way * last, lastRadius, GetStops(first, last))
            { Interpolation = ColorSpace.Linear, Spread = colors.Spread, Transform = space });
    }

    /// <inheritdoc />
    public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors)
    {
        if (TryGetSpaceOfGradient(out var space) && TryAddStops(colors, out var first, out var last))
        {
            var way = endAngle - startAngle;
            Fill(new SweepGradient(center, startAngle + way * first, startAngle + way * last, GetStops(first, last))
                { Interpolation = ColorSpace.Linear, Spread = colors.Spread, Transform = space, CountsFromZero = true });
        }
    }

    /// <inheritdoc />
    public void DrawBitmap(in GlyphBitmap bitmap)
    {
        Bitmap image;
        if (!ReadsPixels)
        {
            var size = bitmap.Size;
            if (bitmap.Format == GlyphBitmapFormat.File)
            {
                size = BitmapCodecs.Find(bitmap.Data) is { } codec && codec.TryReadInfo(bitmap.Data, out var info) ? info.StoredSize : default;
                if (size.Width > s_options.MaxWidth || size.Height > s_options.MaxHeight)
                {
                    return; // Nobody decodes it
                }
            }
            PixelsOfBitmaps += WorkPrices.GetPixelCount(size);
            image = s_empty;
        }
        else if (bitmap.Format == GlyphBitmapFormat.File)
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
            image = new Bitmap(bitmap.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded, bitmap.Data);
        }
        using (ClipToOutline())
        {
            _recorder.DrawImage(image, bitmap.Bounds, Transform);
        }
        // The picture owns this bitmap. Allow for the smaller levels that a later frame can add.
        var levels = ImageLevels.GetCount(image.Size, ImageLevels.IsShared(image.Size, isLive: false));
        Size += ImageLevels.GetBytes(image.Size, levels, image.Format.NeedsFloat);
    }

    private Color GetColor(GlyphColor color)
    {
        HasTextColor |= color.IsTextColor;
        return color.Resolve(_textColor);
    }

    private RecordingScope ClipToOutline()
    {
        if (_outline < 0)
        {
            return default;
        }
        ref readonly var clip = ref _clips.UnsafeGetRefAt(_outline);
        return _recorder.Clip(clip.Outline!, clip.Matrix);
    }

    private void Fill(Gradient gradient) => Fill(gradient, 384 + gradient.Stops.Length * 48);

    private void Fill(in Paint paint, int size)
    {
        if (_outline >= 0)
        {
            ref readonly var clip = ref _clips.UnsafeGetRefAt(_outline);
            _recorder.Fill(clip.Outline!, paint, clip.Matrix);
        }
        else
        {
            // The clips say where. An edge of this rectangle would cut the same pixels again, so it is farther outside.
            _recorder.FillRect(_bounds.Inflate(1), paint);
        }
        Size += size;
    }

    // Gets the matrix from the space of a gradient to the one of the shape that Fill draws. Without an inverse, the outline has no area.
    private bool TryGetSpaceOfGradient(out Matrix3x2F64 matrix)
    {
        matrix = Transform;
        if (_outline < 0)
        {
            return true;
        }
        ref readonly var clip = ref _clips.UnsafeGetRefAt(_outline);
        if (clip.Matrix == matrix)
        {
            matrix = Matrix3x2F64.Identity;
            return true;
        }
        if (!clip.Matrix.TryInvert(out var inverse))
        {
            return false;
        }
        matrix *= inverse;
        return true;
    }

    // Starts a gradient. A paint repeats what is from 0 to 1, but a font what is from its first to its last color. So these become the start and
    // the end, and a font can have them anywhere.
    private bool TryAddStops(in GlyphColorLine colors, out double first, out double last)
    {
        _stops.Clear();
        (first, last) = (0, 0);
        if (colors.Stops.IsEmpty)
        {
            return false;
        }
        foreach (var stop in colors.Stops)
        {
            _stops.Add(new(stop.Offset, GetColor(stop.Color)));
        }
        (first, last) = (colors.Stops[0].Offset, colors.Stops[^1].Offset);
        if (last <= first)
        {
            last = first + 1; // One color ends where the other one starts, and goes on.
        }
        return true;
    }

    private ReadOnlySpan<GradientStop> GetStops(double first, double last)
    {
        foreach (ref var stop in _stops.AsSpan())
        {
            stop = stop with { Offset = (stop.Offset - first) / (last - first) };
        }
        return _stops.AsSpan();
    }

    private readonly struct PaintingClip(GeometryPath? outline, in Matrix3x2F64 matrix, RecordingScope scope, int outlineBefore)
    {
        public readonly GeometryPath? Outline = outline;
        public readonly Matrix3x2F64 Matrix = matrix;

        // What ends with this clip.
        public readonly RecordingScope Scope = scope;
        public readonly int OutlineBefore = outlineBefore;
    }

    private readonly struct PaintingGroup(RecordingScope layer, RecordingScope clip, int outlineBefore)
    {
        public readonly RecordingScope Layer = layer;

        // The outline around the group, or nothing.
        public readonly RecordingScope Clip = clip;
        public readonly int OutlineBefore = outlineBefore;
    }
}
