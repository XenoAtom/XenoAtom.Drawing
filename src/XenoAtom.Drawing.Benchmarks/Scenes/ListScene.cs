namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>A list with 2,000 rows that scrolls behind a rounded clip. Each row is a picture.</summary>
internal sealed class ListScene : Scene
{
    private const int RowHeight = 64;

    private static readonly SceneColor s_background = new ColorRgba8(30, 32, 40);
    private static readonly SceneColor[] s_rows = [new ColorRgba8(44, 47, 58), new ColorRgba8(50, 54, 66)];
    private static readonly SceneColor s_line = new ColorRgba8(66, 70, 84);
    private static readonly SceneColor s_text = new ColorRgba8(190, 195, 210);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(90, 140, 250), new ColorRgba8(240, 130, 80), new ColorRgba8(70, 190, 150), new ColorRgba8(190, 120, 235)];

    private object[] _rows = [];

    public override string Name => "List";

    public override void Load(SceneCanvas canvas)
    {
        var icons = SceneIcons.Create(40);
        _rows = new object[2000];
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = i;
            _rows[i] = canvas.CreatePicture(canvas => DrawRow(canvas, icons, row));
        }
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        canvas.BeginClip(new(40, 40, Width - 40, Height - 40), 24);

        // As a program does it that knows which rows are visible.
        var first = (int)(frame.Scroll / RowHeight);
        for (var i = first; i < first + 32; i++)
        {
            canvas.Draw(_rows[i], Matrix3x2F64.CreateTranslation(40, 40 + i * RowHeight - frame.Scroll));
        }
        canvas.EndClip();
    }

    private static void DrawRow(SceneCanvas canvas, GeometryPath[] icons, int row)
    {
        var none = Matrix3x2F64.Identity;
        canvas.FillRect(new(0, 0, Width - 80, RowHeight), s_rows[row % 2], none);
        canvas.StrokeLine(new(0, RowHeight - 0.5), new(Width - 80, RowHeight - 0.5), 1, s_line, none);
        canvas.FillEllipse(new(20, 12, 60, 52), s_colors[row % 4], none);
        canvas.Fill(icons[row % icons.Length], s_rows[0], Matrix3x2F64.CreateTranslation(28, 20));

        // Where text will be.
        canvas.FillRoundedRect(new(90, 24, 300 + row * 37 % 200, 40), 4, s_text, none);
        for (var i = 0; i < 6; i++)
        {
            canvas.Fill(icons[(row * 7 + i) % icons.Length], s_text, Matrix3x2F64.CreateTranslation(2600 + i * 60, 20));
            canvas.StrokeRoundedRect(new(800 + i * 280, 14, 1050 + i * 280, 50), 8, 1.5, s_colors[(row + i) % 4], none);
            canvas.FillRoundedRect(new(820 + i * 280, 28, 820 + i * 280 + row * (i + 3) * 13 % 200 + 10, 36), 4, s_colors[(row + i) % 4], none);
        }
    }
}
