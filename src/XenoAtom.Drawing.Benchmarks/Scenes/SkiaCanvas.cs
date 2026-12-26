using System.Runtime.CompilerServices;
using SkiaSharp;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

internal readonly partial struct SceneColor
{
    /// <summary>Gets the same four bytes in the order of Skia, which takes nothing next to a call of Skia.</summary>
    public SKColor Skia => new(Srgb.R, Srgb.G, Srgb.B, Srgb.A);
}

internal sealed partial class SceneFont
{
    public readonly SKTypeface Skia = SKTypeface.FromFile(TestFonts.GetPath(name));
}

/// <summary>Draws a scene with Skia. The paths are converted once, and then belong to Skia too.</summary>
internal sealed class SkiaCanvas : SceneCanvas, ITextTarget
{
    private readonly ConditionalWeakTable<GeometryPath, SKPath> _paths = [];
    private readonly ConditionalWeakTable<GlyphRun, SKTextBlob> _texts = [];
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPaint _stroke = new() { IsAntialias = true, IsStroke = true };
    private readonly SKPaint _roundStroke = new() { IsAntialias = true, IsStroke = true, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
    private readonly SKPaint _layer = new();
    private readonly Dictionary<double, SKPaint> _blurs = [];
    private readonly Dictionary<(double Deviation, SKColor? Color), SKPaint> _filters = [];
    private SKMatrix _root = SKMatrix.Identity;
    private SceneFont? _font;

    public SKCanvas Canvas { get; private set; } = null!;

    /// <summary>Changes what the next calls draw to.</summary>
    public void Begin(SKCanvas canvas, in Matrix3x2F64 matrix)
    {
        Canvas = canvas;
        _root = ToSkia(matrix);
    }

    public override void FillRect(RectF64 rect, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _fill.Color = color.Skia;
        Canvas.DrawRect(ToSkia(rect), _fill);
    }

    public override void FillRoundedRect(RectF64 rect, double radius, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _fill.Color = color.Skia;
        Canvas.DrawRoundRect(ToSkia(rect), (float)radius, (float)radius, _fill);
    }

    public override void DrawShadow(RectF64 rect, double radius, double deviation, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        if (!_blurs.TryGetValue(deviation, out var blur))
        {
            blur = new() { IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)deviation) };
            _blurs.Add(deviation, blur);
        }
        blur.Color = color.Skia;
        Canvas.DrawRoundRect(ToSkia(rect), (float)radius, (float)radius, blur);
    }

    public override void StrokeRoundedRect(RectF64 rect, double radius, double width, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _stroke.Color = color.Skia;
        _stroke.StrokeWidth = (float)width;
        Canvas.DrawRoundRect(ToSkia(rect), (float)radius, (float)radius, _stroke);
    }

    public override void FillEllipse(RectF64 bounds, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _fill.Color = color.Skia;
        Canvas.DrawOval(ToSkia(bounds), _fill);
    }

    public override void StrokeLine(PointF64 from, PointF64 to, double width, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _stroke.Color = color.Skia;
        _stroke.StrokeWidth = (float)width;
        Canvas.DrawLine((float)from.X, (float)from.Y, (float)to.X, (float)to.Y, _stroke);
    }

    public override void Fill(GeometryPath path, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _fill.Color = color.Skia;
        Canvas.DrawPath(GetPath(path), _fill);
    }

    public override void Stroke(GeometryPath path, double width, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _roundStroke.Color = color.Skia;
        _roundStroke.StrokeWidth = (float)width;
        Canvas.DrawPath(GetPath(path), _roundStroke);
    }

    public override void DrawText(TextLayout layout, SceneFont font, in Matrix3x2F64 matrix)
    {
        _font = font;
        layout.Draw(this, matrix);
    }

    void ITextTarget.FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform) => FillRect(rect, (ColorRgba8)color, transform);

    void ITextTarget.DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform)
    {
        SetMatrix(transform);
        _fill.Color = new SceneColor((ColorRgba8)color).Skia;
        if (!_texts.TryGetValue(glyphs, out var text))
        {
            using var skiaFont = new SKFont(_font!.Skia, (float)glyphs.Size) { Subpixel = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias, LinearMetrics = true, BaselineSnap = false };
            using var builder = new SKTextBlobBuilder();
            var buffer = builder.AllocatePositionedRun(skiaFont, glyphs.Count);
            for (var i = 0; i < glyphs.Count; i++)
            {
                buffer.Glyphs[i] = (ushort)glyphs.Glyphs[i];
                buffer.Positions[i] = ToSkia(glyphs.Positions[i]);
            }
            text = builder.Build()!;
            _texts.Add(glyphs, text);
        }
        Canvas.DrawText(text, 0, 0, _fill);
    }

    public override void Draw(object picture, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawPicture((SKPicture)picture);
    }

    public override void BeginClip(RectF64 rect, double radius)
    {
        Canvas.Save();
        Canvas.SetMatrix(_root);
        using var roundRect = new SKRoundRect(ToSkia(rect), (float)radius);
        Canvas.ClipRoundRect(roundRect, SKClipOperation.Intersect, true);
    }

    public override void BeginClip(GeometryPath path, in Matrix3x2F64 matrix)
    {
        Canvas.Save();
        SetMatrix(matrix);
        Canvas.ClipPath(GetPath(path), SKClipOperation.Intersect, true);
    }

    public override void EndClip() => Canvas.Restore();

    public override void BeginLayer(float opacity, BlendMode mode)
    {
        _layer.Color = SKColors.Black.WithAlpha((byte)Math.Round(opacity * 255));
        _layer.BlendMode = mode switch
        {
            BlendMode.SourceOver => SKBlendMode.SrcOver,
            BlendMode.DestinationIn => SKBlendMode.DstIn,
            BlendMode.Multiply => SKBlendMode.Multiply,
            BlendMode.Overlay => SKBlendMode.Overlay,
            _ => throw new NotSupportedException($"No scene has used {mode} yet"),
        };
        Canvas.SaveLayer(_layer);
    }

    public override void BeginBlurredLayer(double deviation, SceneColor? color)
    {
        if (!_filters.TryGetValue((deviation, color?.Skia), out var filter))
        {
            var length = (float)deviation;
            filter = new() { ImageFilter = color is { } value ? SKImageFilter.CreateDropShadowOnly(0, 0, length, length, value.Skia) : SKImageFilter.CreateBlur(length, length) };
            _filters.Add((deviation, color?.Skia), filter);
        }

        // Skia scales the blur with the matrix of the canvas.
        SetMatrix(Matrix3x2F64.Identity);
        Canvas.SaveLayer(filter);
    }

    public override void DrawBackdrop(RectF64 rect, double radius, double deviation)
    {
        if (!_filters.TryGetValue((deviation, null), out var filter))
        {
            var length = (float)deviation;
            _filters.Add((deviation, null), filter = new() { ImageFilter = SKImageFilter.CreateBlur(length, length) });
        }

        // Skia scales the blur with the matrix of the canvas.
        BeginClip(rect, radius);
        Canvas.SaveLayer(new SKCanvasSaveLayerRec { Bounds = ToSkia(rect), Backdrop = filter.ImageFilter });
        Canvas.Restore();
        EndClip();
    }

    // There is no such layer. A target with samples has no seams at all, and another one has all of them.
    public override void BeginSeamlessLayer() => Canvas.Save();

    public override void EndLayer() => Canvas.Restore();

    public override object CreatePicture(Action<SceneCanvas> draw)
    {
        var (canvas, root) = (Canvas, _root);
        using var recorder = new SKPictureRecorder();
        Begin(recorder.BeginRecording(new SKRect(-1e6f, -1e6f, 1e6f, 1e6f)), Matrix3x2F64.Identity);
        draw(this);
        (Canvas, _root) = (canvas, root);
        return recorder.EndRecording();
    }

    private void SetMatrix(in Matrix3x2F64 matrix) => Canvas.SetMatrix(SKMatrix.Concat(_root, ToSkia(matrix)));

    private SKPath GetPath(GeometryPath path) => _paths.GetValue(path, static path =>
    {
        using var builder = new SKPathBuilder();
        var points = path.Points;
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    builder.MoveTo(ToSkia(points[0]));
                    points = points[1..];
                    break;
                case PathVerb.Line:
                    builder.LineTo(ToSkia(points[0]));
                    points = points[1..];
                    break;
                case PathVerb.Quadratic:
                    builder.QuadTo(ToSkia(points[0]), ToSkia(points[1]));
                    points = points[2..];
                    break;
                case PathVerb.Cubic:
                    builder.CubicTo(ToSkia(points[0]), ToSkia(points[1]), ToSkia(points[2]));
                    points = points[3..];
                    break;
                default:
                    builder.Close();
                    break;
            }
        }
        return builder.Detach();
    });

    private static SKPoint ToSkia(PointF64 point) => new((float)point.X, (float)point.Y);

    private static SKRect ToSkia(RectF64 rect) => new((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);

    private static SKMatrix ToSkia(in Matrix3x2F64 matrix)
        => new((float)matrix.M11, (float)matrix.M21, (float)matrix.M31, (float)matrix.M12, (float)matrix.M22, (float)matrix.M32, 0, 0, 1);
}
