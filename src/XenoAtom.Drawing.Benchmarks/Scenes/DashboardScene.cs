using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>Twelve cards with charts, as a program for business has them. A scroll moves all cards below a fixed bar.</summary>
internal sealed class DashboardScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(243, 244, 248);
    private static readonly SceneColor s_card = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_border = new ColorRgba8(214, 218, 227);
    private static readonly SceneColor s_grid = new ColorRgba8(232, 235, 241);
    private static readonly SceneColor s_dark = new ColorRgba8(38, 44, 60);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(59, 110, 230), new ColorRgba8(235, 112, 62), new ColorRgba8(40, 160, 120), new ColorRgba8(160, 90, 210), new ColorRgba8(225, 170, 40)];
    private static readonly SceneColor[] s_areas = [new ColorRgba8(59, 110, 230, 50), new ColorRgba8(235, 112, 62, 50), new ColorRgba8(40, 160, 120, 50)];

    private object _cards = null!;
    private GeometryPath[] _icons = [];

    public override string Name => "Dashboard";

    public override void Load(SceneCanvas canvas)
    {
        _icons = SceneIcons.Create(24);
        _cards = canvas.CreatePicture(DrawCards);
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        canvas.Draw(_cards, Matrix3x2F64.CreateTranslation(0, 100 - frame.Scroll));
        canvas.FillRect(new(0, 0, Width, 90), s_dark, Matrix3x2F64.Identity);
        for (var i = 0; i < 12; i++)
        {
            canvas.Fill(_icons[i], s_card, Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(30 + i * 80, 21));
        }
    }

    private void DrawCards(SceneCanvas canvas)
    {
        var random = new RandomNumbers(7);
        for (var i = 0; i < 12; i++)
        {
            double x = 24 + i % 4 * 758, y = 24 + i / 4 * 640;
            var card = new RectF64(x, y, x + 734, y + 616);
            var place = Matrix3x2F64.CreateTranslation(x + 40, y + 110);
            canvas.FillRoundedRect(card, 16, s_card, Matrix3x2F64.Identity);
            canvas.StrokeRoundedRect(card, 16, 2, s_border, Matrix3x2F64.Identity);
            canvas.Fill(_icons[12 + i], s_colors[i % 5], Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(x + 40, y + 40));
            for (var line = 0; line < 6; line++)
            {
                canvas.StrokeLine(new(0, line * 90 + 0.5), new(654, line * 90 + 0.5), 1, s_grid, place);
            }
            switch (i % 4)
            {
                case 0:
                case 3:
                    DrawLines(canvas, random, place, i % 4 == 0 ? 60 : 400);
                    break;
                case 1:
                    for (var bar = 0; bar < 24; bar++)
                    {
                        canvas.FillRoundedRect(new(bar * 27 + 3, 450 - random.Next(30, 440), bar * 27 + 23, 450), 4, s_colors[bar / 8], place);
                    }
                    break;
                default:
                    DrawRing(canvas, random, place);
                    break;
            }
        }
    }

    private static void DrawLines(SceneCanvas canvas, RandomNumbers random, in Matrix3x2F64 place, int count)
    {
        for (var series = 0; series < 3; series++)
        {
            var points = new PointF64[count];
            var value = random.Next(100, 350);
            for (var i = 0; i < count; i++)
            {
                value = Math.Clamp(value + random.Next(-300, 300) / Math.Sqrt(count), 10, 440);
                points[i] = new(i * 654.0 / (count - 1), value);
            }
            var line = new PathBuilder().MoveTo(points[0]).LinesTo(points.AsSpan(1));
            canvas.Stroke(line.Build(), 3, s_colors[series], place);
            canvas.Fill(new PathBuilder().MoveTo(new(0, 450)).LinesTo(points).LineTo(new(654, 450)).Close().Build(), s_areas[series], place);
            if (count <= 60)
            {
                foreach (var point in points)
                {
                    canvas.FillEllipse(new(point.X - 5, point.Y - 5, point.X + 5, point.Y + 5), s_colors[series], place);
                }
            }
        }
    }

    private static void DrawRing(SceneCanvas canvas, RandomNumbers random, in Matrix3x2F64 place)
    {
        var angle = 0.0;
        var center = new PointF64(327, 225);
        for (var part = 0; part < 5; part++)
        {
            var sweep = part == 4 ? Math.Tau - angle : random.Next(0.6, 1.5);
            canvas.Fill(new PathBuilder().ArcAround(center, 210, angle, sweep - 0.02).ArcAround(center, 130, angle + sweep - 0.02, -(sweep - 0.02)).Close().Build(), s_colors[part], place);
            angle += sweep;
        }
    }
}
