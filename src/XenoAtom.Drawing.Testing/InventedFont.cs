namespace XenoAtom.Drawing.Testing;

/// <summary>
/// A font without a file, whose glyphs are outlines, bitmaps and graphs as version 1 of the table <c>COLR</c> has them. It calls a painter as
/// a library for fonts does. Its units are those of a font: its square has 1000, and y points up.
/// </summary>
/// <param name="palette">The colors that the graphs refer to.</param>
public sealed class InventedFont(params Color[] palette) : GlyphSource
{
    /// <summary>The number of the color of the text, in the place of one of the palette.</summary>
    public const int TextColor = 0xFFFF;

    private const double UnitsPerEm = 1000;
    private const int LargestDepth = 32;
    private const int LargestCount = 1000;

    // The largest that a painting can be.
    private static readonly RectF64 s_box = new(-200, -400, 1200, 1200);
    private static readonly Matrix3x2F64 s_toGlyph = Matrix3x2F64.CreateScale(1 / UnitsPerEm, -1 / UnitsPerEm);

    private readonly Dictionary<uint, GeometryPath> _outlines = [];
    private readonly Dictionary<uint, Paint> _paints = [];
    private readonly Dictionary<uint, (byte[] Pixels, Size32 Size, RectF64 Bounds)> _bitmaps = [];

    /// <summary>Gets the heights of x and H in the units of the font. By default, it does not know them.</summary>
    public (double X, double H) Heights { get; init; }

    /// <inheritdoc />
    public override double XHeightEm => Heights.X / UnitsPerEm;

    /// <inheritdoc />
    public override double CapHeightEm => Heights.H / UnitsPerEm;

    /// <summary>Gets how many paintings were asked for so far.</summary>
    public int PaintingCount { get; private set; }

    /// <summary>Gets how many outlines were asked for so far.</summary>
    public int OutlineCount { get; private set; }

    /// <summary>Adds a glyph with an outline in the units of the font.</summary>
    public InventedFont Add(uint glyph, GeometryPath outline)
    {
        _outlines.Add(glyph, outline);
        return this;
    }

    /// <summary>Adds a glyph with a graph.</summary>
    public InventedFont Add(uint glyph, Paint paint)
    {
        _paints.Add(glyph, paint);
        return this;
    }

    /// <summary>Adds a glyph with a bitmap. Its place is in the units of the font.</summary>
    public InventedFont Add(uint glyph, byte[] pixels, Size32 size, RectF64 bounds)
    {
        _bitmaps.Add(glyph, (pixels, size, bounds));
        return this;
    }

    /// <inheritdoc />
    public override GlyphKind GetKind(uint glyph)
        => _paints.ContainsKey(glyph) || _bitmaps.ContainsKey(glyph) ? GlyphKind.Painting : _outlines.ContainsKey(glyph) ? GlyphKind.Outline : GlyphKind.Empty;

    /// <inheritdoc />
    public override RectF64 GetBounds(uint glyph)
    {
        if (_paints.ContainsKey(glyph))
        {
            return s_toGlyph.TransformBounds(s_box);
        }
        return s_toGlyph.TransformBounds(_bitmaps.TryGetValue(glyph, out var bitmap) ? bitmap.Bounds : _outlines.TryGetValue(glyph, out var outline) ? outline.Bounds : default);
    }

    /// <inheritdoc />
    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        OutlineCount++;
        if (!_outlines.TryGetValue(glyph, out var outline))
        {
            return false;
        }
        builder.AddPath(outline, s_toGlyph);
        return true;
    }

    /// <inheritdoc />
    public override bool TryPaint(uint glyph, IGlyphPainter painter)
    {
        PaintingCount++;
        if (_bitmaps.TryGetValue(glyph, out var bitmap))
        {
            painter.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded(bitmap.Pixels, bitmap.Size, s_toGlyph.TransformBounds(bitmap.Bounds)));
            return true;
        }
        if (!_paints.TryGetValue(glyph, out var paint))
        {
            return false;
        }
        painter.PushTransform(s_toGlyph);
        painter.PushClip(s_box);
        var count = 0;
        Draw(paint, painter, 0, ref count);
        painter.PopClip();
        painter.PopTransform();
        return true;
    }

    private void Draw(Paint paint, IGlyphPainter painter, int depth, ref int count)
    {
        // A graph that contains itself ends here. If it does so twice, the depth alone would not help.
        if (depth == LargestDepth || count == LargestCount)
        {
            return;
        }
        count++;
        depth++;
        switch (paint)
        {
            case Layers layers:
                foreach (var layer in layers.Paints)
                {
                    Draw(layer, painter, depth, ref count);
                }
                break;

            case Solid solid:
                painter.Fill(GetColor(solid.Color, solid.Alpha));
                break;

            case Linear linear:
                // The colors do not change in the direction from the first to the third point. So only the way across it counts.
                SizeF64 way = linear.Point1 - linear.Point0, turned = linear.Point2 - linear.Point0;
                var across = new SizeF64(-turned.Height, turned.Width);
                var length = SizeF64.Dot(way, across) / across.LengthSquared;
                if (length != 0 && double.IsFinite(length))
                {
                    painter.FillLinear(linear.Point0, linear.Point0 + across * length, GetColors(linear.Stops, linear.Spread));
                }
                break;

            case Radial radial:
                painter.FillRadial(radial.Center0, radial.Radius0, radial.Center1, radial.Radius1, GetColors(radial.Stops, radial.Spread));
                break;

            case Sweep sweep:
                // The space of the font has y pointing up, so the angles turn as they do in a font.
                painter.FillSweep(sweep.Center, sweep.StartDegrees * (Math.PI / 180), sweep.EndDegrees * (Math.PI / 180), GetColors(sweep.Stops, sweep.Spread));
                break;

            case Shape shape:
                if (_outlines.TryGetValue(shape.Glyph, out var outline))
                {
                    painter.PushClip(outline);
                    Draw(shape.Paint, painter, depth, ref count);
                    painter.PopClip();
                }
                break;

            case OtherGlyph other:
                if (_paints.TryGetValue(other.Glyph, out var otherPaint))
                {
                    Draw(otherPaint, painter, depth, ref count);
                }
                break;

            case Transformed transformed:
                painter.PushTransform(transformed.Matrix);
                Draw(transformed.Paint, painter, depth, ref count);
                painter.PopTransform();
                break;

            case Composite composite:
                painter.PushGroup();
                Draw(composite.Backdrop, painter, depth, ref count);
                painter.PushGroup();
                Draw(composite.Source, painter, depth, ref count);
                painter.PopGroup(composite.Mode);
                painter.PopGroup(BlendMode.SourceOver);
                break;
        }
    }

    private GlyphColorLine GetColors((double Offset, int Color, float Alpha)[] stops, GradientSpread spread)
        => new(stops.Select(stop => new GlyphColorStop(stop.Offset, GetColor(stop.Color, stop.Alpha))).ToArray(), spread);

    private GlyphColor GetColor(int index, float alpha) => index == TextColor ? GlyphColor.FromText(alpha) : new GlyphColor(palette[index].WithAlpha(palette[index].A * alpha));

    /// <summary>A node of a graph.</summary>
    public abstract record Paint;

    /// <summary>One paint over the other.</summary>
    public sealed record Layers(params Paint[] Paints) : Paint
    {
        /// <inheritdoc/>
        public override string ToString() => $"{nameof(Layers)} {{ {string.Join<Paint>(", ", Paints)} }}";
    }

    /// <summary>One color.</summary>
    public sealed record Solid(int Color, float Alpha) : Paint;

    /// <summary>A gradient with a third point: the colors are the same in the direction from the first to the third one.</summary>
    public sealed record Linear(PointF64 Point0, PointF64 Point1, PointF64 Point2, GradientSpread Spread, params (double Offset, int Color, float Alpha)[] Stops) : Paint;

    /// <summary>A gradient between two circles.</summary>
    public sealed record Radial(PointF64 Center0, double Radius0, PointF64 Center1, double Radius1, GradientSpread Spread, params (double Offset, int Color, float Alpha)[] Stops) : Paint;

    /// <summary>A gradient around a point, with angles against the clock.</summary>
    public sealed record Sweep(PointF64 Center, double StartDegrees, double EndDegrees, GradientSpread Spread, params (double Offset, int Color, float Alpha)[] Stops) : Paint;

    /// <summary>The outline of a glyph, filled with a paint.</summary>
    public sealed record Shape(uint Glyph, Paint Paint) : Paint;

    /// <summary>The graph of another glyph.</summary>
    public sealed record OtherGlyph(uint Glyph) : Paint;

    /// <summary>A paint with a transform.</summary>
    public sealed record Transformed(Matrix3x2F64 Matrix, Paint Paint) : Paint;

    /// <summary>A paint blended with another one.</summary>
    public sealed record Composite(Paint Source, BlendMode Mode, Paint Backdrop) : Paint;
}
