using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>Draws a scene into a <see cref="PictureRecorder"/>.</summary>
internal sealed class RecorderCanvas : SceneCanvas
{
    private readonly Stack<RecordingScope> _scopes = [];

    public PictureRecorder Recorder { get; private set; } = new();

    public override void FillRect(RectF64 rect, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.FillRect(rect, color.Color, matrix);

    public override void FillRoundedRect(RectF64 rect, double radius, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.FillRoundedRect(new(rect, radius), color.Color, matrix);

    public override void DrawShadow(RectF64 rect, double radius, double deviation, in SceneColor color, in Matrix3x2F64 matrix)
        => Recorder.DrawShadow(new(rect, radius), new Shadow { Color = color.Color, Blur = 2 * deviation }, matrix);

    public override void StrokeRoundedRect(RectF64 rect, double radius, double width, in SceneColor color, in Matrix3x2F64 matrix)
        => Recorder.StrokeRoundedRect(new(rect, radius), new Stroke(width), color.Color, matrix);

    public override void FillEllipse(RectF64 bounds, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.FillEllipse(bounds, color.Color, matrix);

    public override void StrokeLine(PointF64 from, PointF64 to, double width, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.StrokeLine(from, to, new Stroke(width), color.Color, matrix);

    public override void Fill(GeometryPath path, in SceneColor color, in Matrix3x2F64 matrix) => Recorder.Fill(path, color.Color, matrix);

    public override void Stroke(GeometryPath path, double width, in SceneColor color, in Matrix3x2F64 matrix)
        => Recorder.Stroke(path, new Stroke(width) { Join = LineJoin.Round, Cap = LineCap.Round }, color.Color, matrix);

    public override void DrawText(TextLayout layout, SceneFont font, in Matrix3x2F64 matrix) => layout.Draw(Recorder, matrix);

    public override void Draw(object picture, in Matrix3x2F64 matrix) => Recorder.Draw((Picture)picture, matrix);

    public override void BeginClip(RectF64 rect, double radius) => _scopes.Push(Recorder.Clip(new RoundedRectF64(rect, radius)));

    public override void BeginClip(GeometryPath path, in Matrix3x2F64 matrix) => _scopes.Push(Recorder.Clip(path, matrix));

    public override void EndClip() => _scopes.Pop().Dispose();

    public override void BeginLayer(float opacity, BlendMode mode) => _scopes.Push(Recorder.Layer(new LayerOptions { Opacity = opacity, BlendMode = mode }));

    public override void DrawBackdrop(RectF64 rect, double radius, double deviation) => Recorder.DrawBackdrop(new(rect, radius), new Backdrop { Blur = 2 * deviation });

    public override void BeginBlurredLayer(double deviation, SceneColor? color) => _scopes.Push(Recorder.Layer(new LayerOptions { Blur = 2 * deviation, TintColor = color?.Color }));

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
