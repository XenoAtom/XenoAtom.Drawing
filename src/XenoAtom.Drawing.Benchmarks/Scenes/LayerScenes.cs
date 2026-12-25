namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>The list, while its rows fade in: each visible row is a layer.</summary>
internal sealed class FadingRowsScene : Scene
{
    private const int RowHeight = 64;

    private static readonly SceneColor s_background = new ColorRgba8(30, 32, 40);
    private static readonly SceneColor s_row = new ColorRgba8(44, 47, 58);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(90, 140, 250), new ColorRgba8(240, 130, 80), new ColorRgba8(70, 190, 150), new ColorRgba8(190, 120, 235)];

    private object[] _rows = [];

    public override string Name => "Fading rows";

    public override void Load(SceneCanvas canvas)
    {
        var icons = SceneIcons.Create(40);
        _rows = [.. Enumerable.Range(0, 2000).Select(row => canvas.CreatePicture(canvas =>
        {
            canvas.FillRect(new(0, 0, Width - 80, RowHeight - 2), s_row, Matrix3x2F64.Identity);
            for (var i = 0; i < 12; i++)
            {
                canvas.FillRoundedRect(new(i * 240 + 10, 8, i * 240 + 100 + (row + i) * 37 % 130, 54), 8, s_colors[(row + i) % 4], Matrix3x2F64.Identity);
                canvas.Fill(icons[(row * 7 + i) % icons.Length], s_background, Matrix3x2F64.CreateTranslation(i * 240 + 20, 20));
            }
        }))];
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        var first = frame.Scroll / RowHeight;
        for (var i = first; i < first + 32; i++)
        {
            canvas.BeginLayer(0.3f + i % 8 * 0.08f);
            canvas.Draw(_rows[i], Matrix3x2F64.CreateTranslation(40, i * RowHeight - frame.Scroll));
            canvas.EndLayer();
        }
    }
}

/// <summary>200 small groups, such as buttons that are disabled.</summary>
internal sealed class SmallGroupsScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(245, 246, 250);
    private static readonly SceneColor s_card = new ColorRgba8(210, 218, 235);
    private static readonly SceneColor s_accent = new ColorRgba8(60, 100, 220);

    private GeometryPath[] _icons = [];

    public override string Name => "Small groups";

    public override void Load(SceneCanvas canvas) => _icons = SceneIcons.Create(40);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < 200; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(40 + i % 20 * 150, 40 + i / 20 * 200 - frame.Scroll % 200);
            canvas.BeginLayer(0.4f);
            canvas.FillRoundedRect(new(0, 0, 130, 170), 12, s_card, place);
            canvas.StrokeRoundedRect(new(0, 0, 130, 170), 12, 2, s_accent, place);
            canvas.FillEllipse(new(25, 20, 105, 100), s_accent, place);
            canvas.Fill(_icons[i % _icons.Length], s_background, Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(41, 36) * place);
            canvas.EndLayer();
        }
    }
}

/// <summary>Four layers in each other, each as large as the target. This is the worst that a program should do.</summary>
internal sealed class NestedLayersScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(245, 246, 250);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(90, 140, 250), new ColorRgba8(240, 130, 80), new ColorRgba8(70, 190, 150), new ColorRgba8(190, 120, 235)];

    public override string Name => "Nested layers";

    public override void Load(SceneCanvas canvas)
    {
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < 4; i++)
        {
            canvas.BeginLayer(0.8f);
            canvas.FillRoundedRect(new(i * 100, i * 100, Width, Height - i * 20), 60, s_colors[i], Matrix3x2F64.Identity);
            canvas.FillEllipse(new(400 + i * 500, 300 - frame.Scroll % 100, 1000 + i * 500, 1500), s_colors[(i + 1) % 4], Matrix3x2F64.Identity);
        }
        for (var i = 0; i < 4; i++)
        {
            canvas.EndLayer();
        }
    }
}

/// <summary>The map, without lines of the background between shapes that touch.</summary>
internal sealed class JoinedMapScene : Scene
{
    private readonly MapScene _map = new();

    public override string Name => "Joined map";

    public override void Load(SceneCanvas canvas) => _map.Load(canvas);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.BeginLayerWithJoinedEdges();
        _map.Draw(canvas, frame);
        canvas.EndLayer();
    }
}
