using System.Runtime.CompilerServices;
using SkiaSharp;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

internal readonly partial struct SceneColor
{
    /// <summary>Gets the same four bytes in the order of Skia, which takes nothing next to a call of Skia.</summary>
    public SKColor Skia => new(Srgb.R, Srgb.G, Srgb.B, Srgb.A);
}

/// <summary>
/// Draws a scene with Skia. The paths, texts, images and gradients are converted once, and then belong to Skia too. All that this makes is freed by
/// <see cref="FreeLastLoad"/> or <see cref="Dispose"/>, on the thread that draws and before the end of the context of Skia. The garbage collector
/// would do it on another thread, while Skia draws or after its context.
/// </summary>
/// <param name="createImage">Brings an opaque or premultiplied image to where Skia draws, or null to draw it from the memory of the processor.</param>
internal sealed class SkiaCanvas(Func<SKImage, SKImage>? createImage = null) : SceneCanvas, ITextTarget, IDisposable
{
    private static readonly SKSamplingOptions s_smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private static readonly SKSamplingOptions s_sharp = new(SKFilterMode.Nearest);
    private static readonly SKSamplingOptions s_cubic = new(SKCubicResampler.CatmullRom);

    private readonly ConditionalWeakTable<GeometryPath, SKPath> _paths = [];
    private readonly ConditionalWeakTable<GlyphRun, SKTextBlob> _texts = [];
    private readonly ConditionalWeakTable<GlyphSource, SKTypeface> _typefaces = [];
    private readonly ConditionalWeakTable<Bitmap, SKImage> _images = [];

    // A page that is loaded again has new bitmaps with the same pixels, and gets the same image.
    private readonly List<(Bitmap Bitmap, SKImage Image)> _sources = [];
    private readonly ConditionalWeakTable<PaintSource, SKPaint> _paints = [];
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPaint _stroke = new() { IsAntialias = true, IsStroke = true };
    private readonly SKPaint _roundStroke = new() { IsAntialias = true, IsStroke = true, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
    private readonly SKPaint _image = new() { IsAntialias = true };
    private readonly SKPaint _layer = new();
    private readonly Dictionary<double, SKPaint> _blurs = [];
    private readonly Dictionary<(double Deviation, SKColor? Color, double Saturation), (SKPaint Paint, SKImageFilter Filter)> _filters = [];
    private readonly List<IDisposable> _objects = []; // What stays until Dispose, besides the five paints that every canvas has
    private readonly List<IDisposable> _loaded = []; // Paths, texts, paints and pictures since the last load
    private bool _isLoadedAgain;
    private SKMatrix _root = SKMatrix.Identity;
    private TextLayout? _layout;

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

    public override void FillRoundedRect(RectF64 rect, double radius, Gradient gradient, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawRoundRect(ToSkia(rect), (float)radius, (float)radius, GetPaint(gradient));
    }

    public override void FillTiles(RectF64 rect, ImagePattern tiles, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawRect(ToSkia(rect), GetPaint(tiles));
    }

    public override void DrawShadow(RectF64 rect, double radius, double deviation, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        if (!_blurs.TryGetValue(deviation, out var blur))
        {
            using var filter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)deviation);
            blur = Keep(new SKPaint { IsAntialias = true, MaskFilter = filter });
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

    public override void Fill(GeometryPath path, Gradient gradient, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawPath(GetPath(path), GetPaint(gradient));
    }

    public override void Stroke(GeometryPath path, double width, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        _roundStroke.Color = color.Skia;
        _roundStroke.StrokeWidth = (float)width;
        Canvas.DrawPath(GetPath(path), _roundStroke);
    }

    public override void Stroke(GeometryPath path, in Stroke stroke, in SceneColor color, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        using var dashes = stroke.Dashes.IsEmpty ? null : SKPathEffect.CreateDash([.. stroke.Dashes.ToArray().Select(length => (float)length)], (float)stroke.DashOffset);
        using var paint = new SKPaint
        {
            IsAntialias = true, IsStroke = true, Color = color.Skia, StrokeWidth = (float)stroke.Width, PathEffect = dashes,
            StrokeCap = stroke.Cap switch { LineCap.Butt => SKStrokeCap.Butt, LineCap.Round => SKStrokeCap.Round, _ => SKStrokeCap.Square },
            StrokeJoin = stroke.Join switch { LineJoin.Miter => SKStrokeJoin.Miter, LineJoin.Round => SKStrokeJoin.Round, _ => SKStrokeJoin.Bevel },
        };
        Canvas.DrawPath(GetPath(path), paint);
    }

    public override void DrawText(TextLayout layout, in Matrix3x2F64 matrix)
    {
        _layout = layout;
        layout.Draw(this, matrix);
    }

    public override void DrawText(TextLayout layout, Gradient gradient, in Matrix3x2F64 matrix)
    {
        _layout = layout;
        SetMatrix(matrix);
        foreach (ref readonly var run in layout.Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                Canvas.DrawText(GetText(glyphs), 0, 0, GetPaint(gradient));
            }
        }
    }

    void ITextTarget.FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform) => FillRect(rect, (ColorRgba8)color, transform);

    void ITextTarget.DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform)
    {
        SetMatrix(transform);
        _fill.Color = new SceneColor((ColorRgba8)color).Skia;
        Canvas.DrawText(GetText(glyphs), 0, 0, _fill);
    }

    public override void DrawImage(Bitmap image, RectF64 destination, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawImage(GetImage(image), ToSkia(destination), s_smooth, _image);
    }

    public override void DrawSprite(Bitmap image, RectF64 source, RectF64 destination, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawImage(GetImage(image), ToSkia(source), ToSkia(destination), s_sharp, _image);
    }

    public override void Draw(object picture, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.DrawPicture((SKPicture)picture);
    }

    public override void BeginClip(RectF64 rect, double radius) => BeginClip(rect, radius, SKClipOperation.Intersect, Matrix3x2F64.Identity);

    public override void BeginClip(RectF64 rect, double radius, in Matrix3x2F64 matrix) => BeginClip(rect, radius, SKClipOperation.Intersect, matrix);

    public override void BeginClipOut(RectF64 rect, double radius, in Matrix3x2F64 matrix) => BeginClip(rect, radius, SKClipOperation.Difference, matrix);

    public override void BeginClip(GeometryPath path, in Matrix3x2F64 matrix)
    {
        Canvas.Save();
        SetMatrix(matrix);
        Canvas.ClipPath(GetPath(path), SKClipOperation.Intersect, true);
    }

    public override void EndClip() => Canvas.Restore();

    public override void BeginLayer(float opacity, BlendMode mode)
    {
        SetLayer(opacity, mode);
        Canvas.SaveLayer(_layer);
    }

    public override void BeginLayer(RectF64 bounds, float opacity, BlendMode mode, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        SetLayer(opacity, mode);
        Canvas.SaveLayer(ToSkia(bounds), _layer);
    }

    public override void BeginSaturatedLayer(RectF64 bounds, double saturation, in Matrix3x2F64 matrix)
    {
        SetMatrix(matrix);
        Canvas.SaveLayer(ToSkia(bounds), GetFilter(0, null, saturation).Paint);
    }

    public override void BeginBlurredLayer(double deviation, SceneColor? color)
    {
        // Skia scales the blur with the matrix of the canvas.
        SetMatrix(Matrix3x2F64.Identity);
        Canvas.SaveLayer(GetFilter(deviation, color?.Skia, 1).Paint);
    }

    public override void BeginBlurredLayer(RectF64 bounds, double deviation, SceneColor? color, in Matrix3x2F64 matrix)
    {
        SetMatrix(Matrix3x2F64.Identity);
        Canvas.SaveLayer(ToSkia(matrix.TransformBounds(bounds)), GetFilter(deviation, color?.Skia, 1).Paint);
    }

    public override void DrawBackdrop(RectF64 rect, double radius, double deviation) => DrawBackdrop(rect, radius, deviation, 1);

    public override void DrawBackdrop(RectF64 rect, double radius, double deviation, double saturation)
    {
        // Skia scales the blur with the matrix of the canvas.
        BeginClip(rect, radius);
        Canvas.SaveLayer(new SKCanvasSaveLayerRec { Bounds = ToSkia(rect), Backdrop = GetFilter(deviation, null, saturation).Filter });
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
        return KeepForLoad(recorder.EndRecording());
    }

    /// <summary>Keeps an object of Skia until this canvas is disposed.</summary>
    /// <returns>The object.</returns>
    public T Keep<T>(T value) where T : IDisposable
    {
        _objects.Add(value);
        return value;
    }

    // A picture and a frame of Skia hold what they draw themselves, so these can go before the GPU has drawn them.
    public override void FreeLastLoad()
    {
        if (_isLoadedAgain)
        {
            Free(_loaded);
            _paths.Clear();
            _texts.Clear();
            _paints.Clear();
        }
        else
        {
            _objects.AddRange(_loaded);
            _loaded.Clear();
            _isLoadedAgain = true;
        }
    }

    /// <summary>Frees all objects of Skia that this canvas has made. Skia must be done with all frames.</summary>
    public void Dispose()
    {
        Free(_loaded);
        Free(_objects);
        foreach (var paint in (SKPaint[])[_fill, _stroke, _roundStroke, _image, _layer])
        {
            paint.Dispose();
        }
    }

    // The last one first
    private static void Free(List<IDisposable> objects)
    {
        for (var i = objects.Count - 1; i >= 0; i--)
        {
            objects[i].Dispose();
        }
        objects.Clear();
    }

    private T KeepForLoad<T>(T value) where T : IDisposable
    {
        _loaded.Add(value);
        return value;
    }

    private void SetMatrix(in Matrix3x2F64 matrix) => Canvas.SetMatrix(SKMatrix.Concat(_root, ToSkia(matrix)));

    private void BeginClip(RectF64 rect, double radius, SKClipOperation operation, in Matrix3x2F64 matrix)
    {
        Canvas.Save();
        SetMatrix(matrix);
        using var roundRect = new SKRoundRect(ToSkia(rect), (float)radius);
        Canvas.ClipRoundRect(roundRect, operation, true);
    }

    private void SetLayer(float opacity, BlendMode mode)
    {
        _layer.Color = SKColors.Black.WithAlpha((byte)Math.Round(opacity * 255));
        _layer.BlendMode = mode switch
        {
            BlendMode.SourceOver => SKBlendMode.SrcOver,
            BlendMode.DestinationIn => SKBlendMode.DstIn,
            BlendMode.Plus => SKBlendMode.Plus,
            BlendMode.Multiply => SKBlendMode.Multiply,
            BlendMode.Overlay => SKBlendMode.Overlay,
            _ => throw new NotSupportedException($"No scene has used {mode} yet"),
        };
    }

    private (SKPaint Paint, SKImageFilter Filter) GetFilter(double deviation, SKColor? color, double saturation)
    {
        if (!_filters.TryGetValue((deviation, color, saturation), out var filter))
        {
            var length = (float)deviation;
            var image = color is { } value ? Keep(SKImageFilter.CreateDropShadowOnly(0, 0, length, length, value)) : length > 0 ? Keep(SKImageFilter.CreateBlur(length, length)) : null;
            if (saturation != 1)
            {
                // The numbers of the functions of CSS, https://drafts.csswg.org/filter-effects-1/#saturateEquivalent
                var (more, less) = ((float)saturation, 1 - (float)saturation);
                var (red, green, blue) = (0.213f * less, 0.715f * less, 0.072f * less);
                using var colors = SKColorFilter.CreateColorMatrix([red + more, green, blue, 0, 0, red, green + more, blue, 0, 0, red, green, blue + more, 0, 0, 0, 0, 0, 1, 0]);
                image = Keep(SKImageFilter.CreateColorFilter(colors, image));
            }
            _filters.Add((deviation, color, saturation), filter = (Keep(new SKPaint { ImageFilter = image }), image!));
        }
        return filter;
    }

    private SKTextBlob GetText(GlyphRun glyphs)
    {
        if (!_texts.TryGetValue(glyphs, out var text))
        {
            using var skiaFont = new SKFont(GetTypeface(glyphs), (float)glyphs.Size) { Subpixel = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias, LinearMetrics = true, BaselineSnap = false };
            using var builder = new SKTextBlobBuilder();
            var buffer = builder.AllocatePositionedRun(skiaFont, glyphs.Count);
            for (var i = 0; i < glyphs.Count; i++)
            {
                buffer.Glyphs[i] = (ushort)glyphs.Glyphs[i];
                buffer.Positions[i] = ToSkia(glyphs.Positions[i]);
            }
            text = KeepForLoad(builder.Build()!);
            _texts.Add(glyphs, text);
        }
        return text;
    }

    // The file and the axes of the font are in the run of the layout that is drawn.
    private SKTypeface GetTypeface(GlyphRun glyphs)
    {
        if (!_typefaces.TryGetValue(glyphs.Source, out var typeface))
        {
            Font? font = null;
            foreach (ref readonly var run in _layout!.Runs)
            {
                font = run.Glyphs == glyphs ? run.Font : font;
            }
            typeface = SKTypeface.FromFile(SceneFont.GetFile(font!.Face));
            if (!font.Options.Variations.IsEmpty)
            {
                using var normal = typeface;
                typeface = normal.Clone(font.Options.Variations.ToArray().Select(axis => new SKFontVariationPositionCoordinate { Axis = SKFourByteTag.Parse(axis.Tag.ToString()), Value = (float)axis.Value }).ToArray());
            }
            _typefaces.Add(glyphs.Source, Keep(typeface));
        }
        return typeface;
    }

    /// <summary>Gets the image of Skia for a bitmap. It belongs to this canvas.</summary>
    public SKImage GetImage(Bitmap bitmap) => _images.GetValue(bitmap, bitmap =>
    {
        foreach (var source in _sources)
        {
            if (source.Bitmap.Size == bitmap.Size && source.Bitmap.Alpha == bitmap.Alpha && source.Bitmap.Pixels.SequenceEqual(bitmap.Pixels))
            {
                return source.Image;
            }
        }
        var image = Keep(CreateImage(bitmap));
        _sources.Add((bitmap, image));
        return image;
    });

    private SKImage CreateImage(Bitmap bitmap)
    {
        // Skia mixes the numbers of sRGB, so they are multiplied by the alpha as they are.
        var pixels = bitmap.Pixels.ToArray();
        var isOpaque = bitmap.Alpha == BitmapAlpha.Opaque;
        for (var i = 0; i < pixels.Length && !isOpaque; i += 4)
        {
            var alpha = pixels[i + 3];
            (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)((pixels[i] * alpha + 127) / 255), (byte)((pixels[i + 1] * alpha + 127) / 255), (byte)((pixels[i + 2] * alpha + 127) / 255));
        }
        var image = SKImage.FromPixelCopy(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, isOpaque ? SKAlphaType.Opaque : SKAlphaType.Premul, SKColorSpace.CreateSrgb()), pixels, bitmap.Stride);
        if (createImage is null)
        {
            return image;
        }
        using (image)
        {
            return createImage(image);
        }
    }

    private SKPaint GetPaint(PaintSource source) => _paints.GetValue(source, source =>
    {
        using var shader = CreateShader(source);
        return KeepForLoad(new SKPaint { IsAntialias = true, Shader = shader });
    });

    private SKShader CreateShader(PaintSource source)
    {
        if (source is ImagePattern tiles)
        {
            return GetImage((Bitmap)tiles.Image).ToShader(GetMode(tiles.TileX), GetMode(tiles.TileY), tiles.Filter == ImageFilter.Cubic ? s_cubic : s_smooth, ToSkia(tiles.Transform));
        }
        var gradient = (Gradient)source;
        var stops = gradient.Stops.ToArray();
        SKColor[] colors = [.. stops.Select(stop => new SceneColor((ColorRgba8)stop.Color).Skia)];
        float[] offsets = [.. stops.Select(stop => (float)stop.Offset)];
        var (matrix, mode) = (ToSkia(gradient.Transform), gradient.Spread switch { GradientSpread.Repeat => SKShaderTileMode.Repeat, GradientSpread.Reflect => SKShaderTileMode.Mirror, _ => SKShaderTileMode.Clamp });
        return gradient switch
        {
            LinearGradient linear => SKShader.CreateLinearGradient(ToSkia(linear.Start), ToSkia(linear.End), colors, offsets, mode, matrix),
            RadialGradient radial => SKShader.CreateTwoPointConicalGradient(ToSkia(radial.StartCenter), (float)radial.StartRadius, ToSkia(radial.EndCenter), (float)radial.EndRadius, colors, offsets, mode, matrix),
            SweepGradient sweep => SKShader.CreateSweepGradient(ToSkia(sweep.Center), colors, offsets, mode, 0, (float)((sweep.EndAngle - sweep.StartAngle) * 180 / Math.PI),
                matrix.PreConcat(SKMatrix.CreateRotation((float)sweep.StartAngle, (float)sweep.Center.X, (float)sweep.Center.Y))), // Its angles start at 0
            _ => throw new NotSupportedException($"No scene has used {source.GetType()} yet"),
        };

        static SKShaderTileMode GetMode(ImageTile tile) => tile switch { ImageTile.Repeat => SKShaderTileMode.Repeat, ImageTile.Mirror => SKShaderTileMode.Mirror, ImageTile.None => SKShaderTileMode.Decal, _ => SKShaderTileMode.Clamp };
    }

    private SKPath GetPath(GeometryPath path) => _paths.GetValue(path, path =>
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
        return KeepForLoad(builder.Detach());
    });

    private static SKPoint ToSkia(PointF64 point) => new((float)point.X, (float)point.Y);

    private static SKRect ToSkia(RectF64 rect) => new((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);

    private static SKMatrix ToSkia(in Matrix3x2F64 matrix)
        => new((float)matrix.M11, (float)matrix.M21, (float)matrix.M31, (float)matrix.M12, (float)matrix.M22, (float)matrix.M32, 0, 0, 1);
}
