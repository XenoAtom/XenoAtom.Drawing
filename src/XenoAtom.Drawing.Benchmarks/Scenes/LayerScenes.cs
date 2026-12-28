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
        var first = (int)(frame.Scroll / RowHeight);
        for (var i = first; i < first + 32; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(40, i * RowHeight - frame.Scroll);
            canvas.BeginLayer(new(0, 0, Width - 80, RowHeight - 2), 0.3f + i % 8 * 0.08f, BlendMode.SourceOver, place);
            canvas.Draw(_rows[i], place);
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
            canvas.BeginLayer(new(-1, -1, 131, 171), 0.4f, BlendMode.SourceOver, place);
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

/// <summary>24 cards, each with a tint, a group that reads what is below it, and a group that a mask cuts.</summary>
internal sealed class BlendedCardsScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(245, 246, 250);
    private static readonly SceneColor s_mask = new ColorRgba8(0, 0, 0);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(90, 140, 250), new ColorRgba8(240, 130, 80), new ColorRgba8(70, 190, 150), new ColorRgba8(190, 120, 235)];

    private GeometryPath[] _icons = [];

    public override string Name => "Blended cards";

    public override void Load(SceneCanvas canvas) => _icons = SceneIcons.Create(40);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < 24; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(20 + i % 6 * 500, 20 + i / 6 * 500 - frame.Scroll % 100);
            canvas.FillRoundedRect(new(0, 0, 460, 460), 24, s_colors[i % 4], place);

            canvas.BeginLayer(new(20, 20, 440, 140), 1, BlendMode.Multiply, place);
            canvas.FillRoundedRect(new(20, 20, 440, 140), 16, s_colors[(i + 1) % 4], place);
            canvas.EndLayer();

            canvas.BeginLayer(new(40, 60, 240, 260), 0.9f, BlendMode.Overlay, place);
            canvas.FillEllipse(new(40, 60, 240, 260), s_colors[(i + 2) % 4], place);
            canvas.Fill(_icons[i], s_background, Matrix3x2F64.CreateScale(4) * Matrix3x2F64.CreateTranslation(100, 120) * place);
            canvas.EndLayer();

            canvas.BeginLayer(new(220, 220, 440, 440), 0.9f, BlendMode.SourceOver, place);
            for (var j = 0; j < 8; j++)
            {
                canvas.FillRect(new(220, 220 + j * 28, 440, 240 + j * 28), s_colors[(i + j) % 4], place);
            }
            canvas.BeginLayer(new(220, 220, 440, 440), 1, BlendMode.DestinationIn, place);
            canvas.FillEllipse(new(220, 220, 440, 440), s_mask, place);
            canvas.EndLayer();
            canvas.EndLayer();
        }
    }
}

/// <summary>200 icons, each with a soft shadow of its shape.</summary>
internal sealed class SoftIconsScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(245, 246, 250);
    private static readonly SceneColor s_shadow = new ColorRgba8(0, 0, 0, 90);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(90, 140, 250), new ColorRgba8(240, 130, 80), new ColorRgba8(70, 190, 150), new ColorRgba8(190, 120, 235)];

    private GeometryPath[] _icons = [];

    public override string Name => "Soft icons";

    public override void Load(SceneCanvas canvas) => _icons = SceneIcons.Create(40);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < 200; i++)
        {
            var place = Matrix3x2F64.CreateScale(3) * Matrix3x2F64.CreateTranslation(60 + i % 20 * 150, 60 + i / 20 * 200 - frame.Scroll % 200);
            var icon = _icons[i % _icons.Length];
            var below = place * Matrix3x2F64.CreateTranslation(0, 8);
            canvas.BeginBlurredLayer(icon.Bounds, 6, s_shadow, below);
            canvas.Fill(icon, s_background, below);
            canvas.EndLayer();
            canvas.Fill(icon, s_colors[i % 4], place);
        }
    }
}

/// <summary>The dashboard behind a dialog, with a wide blur.</summary>
internal sealed class BlurredWindowScene : Scene
{
    private static readonly SceneColor s_card = new ColorRgba8(255, 255, 255);

    private readonly DashboardScene _dashboard = new();

    public override string Name => "Blurred window";

    public override void Load(SceneCanvas canvas) => _dashboard.Load(canvas);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.BeginBlurredLayer(24);
        _dashboard.Draw(canvas, frame);
        canvas.EndLayer();
        canvas.FillRoundedRect(new(800, 500, 2272, 1550), 32, s_card, Matrix3x2F64.Identity);
    }
}

/// <summary>The dashboard with a blur that is long along a slanted line and narrow across it. No other blur has so many taps for each pixel.</summary>
internal sealed class SlantedBlurScene : Scene
{
    // Just before the picture would be halved, and just as narrow as such a blur can be.
    private static readonly Matrix3x2F64 s_ellipse = Matrix3x2F64.CreateScale(14, 2.25) * Matrix3x2F64.CreateRotation(Math.PI / 4);

    private readonly DashboardScene _dashboard = new();

    public override string Name => "Slanted blur";

    public override void Load(SceneCanvas canvas) => _dashboard.Load(canvas);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        s_ellipse.TryInvert(out var toLayer);
        var dashboard = canvas.CreatePicture(canvas => _dashboard.Draw(canvas, frame));
        var blurred = canvas.CreatePicture(canvas =>
        {
            canvas.BeginBlurredLayer(1);
            canvas.Draw(dashboard, toLayer);
            canvas.EndLayer();
        });
        canvas.Draw(blurred, s_ellipse);
    }
}

/// <summary>The dashboard behind 6 cards of frosted glass.</summary>
internal sealed class GlassCardsScene : Scene
{
    private static readonly SceneColor s_glass = new ColorRgba8(255, 255, 255, 140);

    private readonly DashboardScene _dashboard = new();

    public override string Name => "Glass cards";

    public override void Load(SceneCanvas canvas) => _dashboard.Load(canvas);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        _dashboard.Draw(canvas, frame);
        for (var i = 0; i < 6; i++)
        {
            var card = RectF64.FromSize(120 + i % 3 * 980, 150 + i / 3 * 950, 800, 700);
            canvas.DrawBackdrop(card, 32, 20);
            canvas.FillRoundedRect(card, 32, s_glass, Matrix3x2F64.Identity);
        }
    }
}

/// <summary>The map, without seams between shapes that touch.</summary>
internal sealed class SeamlessMapScene : Scene
{
    private readonly MapScene _map = new();

    public override string Name => "Seamless map";

    public override string MissingInSkia => "Skia draws this with seams";

    public override void Load(SceneCanvas canvas) => _map.Load(canvas);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.BeginSeamlessLayer();
        _map.Draw(canvas, frame);
        canvas.EndLayer();
    }
}
