namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>120 small pictures, each in a clip by a path, and every third one with a second clip in it.</summary>
internal sealed class CutPicturesScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(245, 246, 250);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(90, 140, 250), new ColorRgba8(240, 130, 80), new ColorRgba8(70, 190, 150), new ColorRgba8(190, 120, 235)];

    private GeometryPath[] _icons = [];
    private object[] _pictures = [];

    public override string Name => "Cut pictures";

    public override void Load(SceneCanvas canvas)
    {
        _icons = SceneIcons.Create(40);
        _pictures = [.. Enumerable.Range(0, 8).Select(i => canvas.CreatePicture(canvas =>
        {
            canvas.FillRect(new(0, 0, 240, 240), s_colors[i % 4], Matrix3x2F64.Identity);
            for (var j = 0; j < 12; j++)
            {
                canvas.FillEllipse(RectF64.FromSize(j % 4 * 60 - 10, j / 4 * 80, 70 + i, 70), s_colors[(i + j) % 4], Matrix3x2F64.Identity);
                canvas.FillRect(RectF64.FromSize(j % 4 * 60, j / 4 * 80 + 30, 50, 8), s_background, Matrix3x2F64.Identity);
            }
        }))];
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < 120; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(20 + i % 12 * 254, 20 + i / 12 * 254 - frame.Scroll % 254);
            canvas.BeginClip(_icons[i % _icons.Length], Matrix3x2F64.CreateScale(10) * place);
            canvas.Draw(_pictures[i % 8], place);
            if (i % 3 == 0)
            {
                canvas.BeginClip(_icons[(i + 1) % _icons.Length], Matrix3x2F64.CreateScale(5) * Matrix3x2F64.CreateTranslation(60, 60) * place);
                canvas.Draw(_pictures[(i + 1) % 8], place);
                canvas.EndClip();
            }
            canvas.EndClip();
        }
    }
}
