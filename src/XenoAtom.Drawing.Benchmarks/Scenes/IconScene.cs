namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>5,000 icons in three sizes, made from 120 paths.</summary>
internal sealed class IconScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(250, 250, 250);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(50, 60, 80), new ColorRgba8(60, 110, 220), new ColorRgba8(210, 80, 70), new ColorRgba8(50, 150, 100)];

    private object _icons = null!;

    public override string Name => "Icons";

    public override void Load(SceneCanvas canvas)
    {
        var icons = SceneIcons.Create(120);
        _icons = canvas.CreatePicture(canvas =>
        {
            var count = 0;
            foreach (var (top, bottom, size) in (ReadOnlySpan<(int, int, int)>)[(0, 680, 24), (700, 1400, 32), (1420, 2048, 48)])
            {
                var step = size + 8;
                for (var y = top; y + step <= bottom; y += step)
                {
                    for (var x = 0; x + step <= Width; x += step)
                    {
                        canvas.Fill(icons[count % icons.Length], s_colors[count / 7 % 4], Matrix3x2F64.CreateScale(size / 24.0) * Matrix3x2F64.CreateTranslation(x + 4, y + 4));
                        count++;
                    }
                }
            }
        });
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        canvas.Draw(_icons, Matrix3x2F64.CreateTranslation(0, -frame.Scroll));
    }
}
