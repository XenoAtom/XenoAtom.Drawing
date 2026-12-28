using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>Draws a scene into a <see cref="PictureRecorder"/>.</summary>
internal sealed class RecorderCanvas : SceneCanvas
{
    private readonly Stack<RecordingScope> _scopes = [];

    public PictureRecorder Recorder { get; private set; } = new();

    public override void FillRect(RectF64 rect, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.FillRect(rect, color.Color, matrix);

    public override void FillRoundedRect(RectF64 rect, double radius, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.FillRoundedRect(new(rect, radius), color.Color, matrix);

    public override void FillRoundedRect(RectF64 rect, double radius, Gradient gradient, in Matrix3x2F64 matrix) => Recorder.FillRoundedRect(new(rect, radius), gradient, matrix);

    public override void FillTiles(RectF64 rect, ImagePattern tiles, in Matrix3x2F64 matrix) => Recorder.FillRect(rect, tiles, matrix);

    public override void DrawShadow(RectF64 rect, double radius, double deviation, in SceneColor color, in Matrix3x2F64 matrix)
        => Recorder.DrawShadow(new(rect, radius), new Shadow { Color = color.Color, Blur = 2 * deviation }, matrix);

    public override void StrokeRoundedRect(RectF64 rect, double radius, double width, in SceneColor color, in Matrix3x2F64 matrix)
        => Recorder.StrokeRoundedRect(new(rect, radius), new Stroke(width), color.Color, matrix);

    public override void FillEllipse(RectF64 bounds, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.FillEllipse(bounds, color.Color, matrix);

    public override void StrokeLine(PointF64 from, PointF64 to, double width, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.StrokeLine(from, to, new Stroke(width), color.Color, matrix);

    public override void Fill(GeometryPath path, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.Fill(path, color.Color, matrix);

    public override void Fill(GeometryPath path, Gradient gradient, in Matrix3x2F64 matrix) => Recorder.Fill(path, gradient, matrix);

    public override void Stroke(GeometryPath path, double width, in SceneColor color, in Matrix3x2F64 matrix)
        => Recorder.Stroke(path, new Stroke(width) { Join = LineJoin.Round, Cap = LineCap.Round }, color.Color, matrix);

    public override void Stroke(GeometryPath path, in Stroke stroke, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.Stroke(path, stroke, color.Color, matrix);

    public override void DrawText(TextLayout layout, in Matrix3x2F64 matrix) => layout.Draw(Recorder, matrix);

    public override void DrawText(TextLayout layout, Gradient gradient, in Matrix3x2F64 matrix)
    {
        foreach (ref readonly var run in layout.Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                Recorder.DrawGlyphs(glyphs, gradient, matrix);
            }
        }
    }

    public override void DrawImage(Bitmap image, RectF64 destination, in Matrix3x2F64 matrix) => Recorder.DrawImage(image, destination, matrix);

    public override void DrawSprite(Bitmap image, RectF64 source, RectF64 destination, in Matrix3x2F64 matrix)
        => Recorder.DrawImage(image, destination, new ImageOptions { Source = source, Filter = ImageFilter.Nearest }, matrix);

    public override void Draw(object picture, in Matrix3x2F64 matrix) => Recorder.Draw((Picture)picture, matrix);

    public override void BeginClip(RectF64 rect, double radius) => _scopes.Push(Recorder.Clip(new RoundedRectF64(rect, radius)));

    public override void BeginClip(RectF64 rect, double radius, in Matrix3x2F64 matrix) => _scopes.Push(Recorder.Clip(new RoundedRectF64(rect, radius), matrix));

    public override void BeginClipOut(RectF64 rect, double radius, in Matrix3x2F64 matrix) => _scopes.Push(Recorder.ClipOut(new RoundedRectF64(rect, radius), matrix));

    public override void BeginClip(GeometryPath path, in Matrix3x2F64 matrix) => _scopes.Push(Recorder.Clip(path, matrix));

    public override void EndClip() => _scopes.Pop().Dispose();

    public override void BeginLayer(float opacity, BlendMode mode) => _scopes.Push(Recorder.Layer(new LayerOptions { Opacity = opacity, BlendMode = mode }));

    public override void BeginLayer(RectF64 bounds, float opacity, BlendMode mode, in Matrix3x2F64 matrix) => BeginLayer(opacity, mode);

    public override void BeginSaturatedLayer(RectF64 bounds, double saturation, in Matrix3x2F64 matrix) => _scopes.Push(Recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(saturation) }));

    public override void DrawBackdrop(RectF64 rect, double radius, double deviation, double saturation)
        => Recorder.DrawBackdrop(new(rect, radius), new Backdrop { Blur = 2 * deviation, ColorMatrix = ColorMatrix.CreateSaturation(saturation) });

    public override void DrawBackdrop(RectF64 rect, double radius, double deviation) => Recorder.DrawBackdrop(new(rect, radius), new Backdrop { Blur = 2 * deviation });

    public override void BeginBlurredLayer(double deviation, SceneColor? color) => _scopes.Push(Recorder.Layer(new LayerOptions { Blur = 2 * deviation, TintColor = color?.Color }));

    public override void BeginBlurredLayer(RectF64 bounds, double deviation, SceneColor? color, in Matrix3x2F64 matrix) => BeginBlurredLayer(deviation, color);

    public override void BeginSeamlessLayer() => _scopes.Push(Recorder.Layer(new LayerOptions { IsSeamless = true }));

    public override void EndLayer() => _scopes.Pop().Dispose();

    public override object CreatePicture(Action<SceneCanvas> draw)
    {
        var recorder = Recorder;
        Recorder = new();
        draw(this);
        var picture = Recorder.Finish();
        Recorder = recorder;
        return picture;
    }
}
