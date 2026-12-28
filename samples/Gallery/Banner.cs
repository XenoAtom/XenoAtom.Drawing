using XenoAtom.Drawing;

namespace Gallery;

/// <summary>
/// The banner of the project, for the readme and for links to the website: the logo beside a wall of details from the pages. It is not in
/// <see cref="PageList"/>, because it shows no feature of its own.
/// </summary>
internal sealed class Banner : Page
{
    // One pixel for each unit. GitHub asks for this size, in a file below 1 MB
    private static readonly RectF64 s_area = new(0, 0, 1280, 640);

    private const double ColumnWidth = 168;
    private const double Gap = 20;

    // For each column, how far it is moved up, and its tiles from the top to the bottom: a page and a part of it. The ends are cut
    private static readonly (double Up, (string Page, RectF64 Part)[] Tiles)[] s_columns =
    [
        (120,
        [
            ("surfaces", RectF64.FromSize(547, 95, 212, 318)), ("shapes", RectF64.FromSize(482, 300, 136, 136)), ("effects", RectF64.FromSize(36, 348, 228, 90)),
            ("paths", RectF64.FromSize(42, 292, 152, 152)), ("filters", RectF64.FromSize(600, 288, 164, 142)),
        ]),
        (60,
        [
            ("shapes", RectF64.FromSize(32, 300, 136, 136)), ("music-player", RectF64.FromSize(54, 50, 258, 258)), ("shapes", RectF64.FromSize(332, 100, 136, 136)),
            ("pictures", RectF64.FromSize(294, 95, 212, 318)),
        ]),
        (120,
        [
            ("filters", RectF64.FromSize(224, 288, 164, 142)), ("masks", RectF64.FromSize(542.5, 92.5, 217, 144)), ("typography", RectF64.FromSize(30, 28, 342, 342)),
            ("shapes", RectF64.FromSize(632, 300, 136, 136)), ("transforms", RectF64.FromSize(460, 94, 136, 136)),
        ]),
        (80,
        [
            ("color-fonts", RectF64.FromSize(43, 84, 214, 214)), ("pictures", RectF64.FromSize(43, 95, 212, 318)), ("transforms", RectF64.FromSize(36, 147, 232, 232)),
            ("live-images", RectF64.FromSize(372, 100, 372, 210)),
        ]),
    ];

    private readonly Picture _wall = CreateWall();

    // The wall leans to the right, and its left side is farther away
    private readonly Matrix4x4F64 _place = Matrix4x4F64.CreateRotationZ(double.DegreesToRadians(7))
        * Matrix4x4F64.CreateRotationY(double.DegreesToRadians(-24))
        * Matrix4x4F64.CreateRotationX(double.DegreesToRadians(8))
        * Matrix4x4F64.CreatePerspective(1400)
        * Matrix4x4F64.CreateTranslation(920, 320, 0);

    /// <summary>Draws the banner.</summary>
    public static Bitmap Draw(PageDrawer drawer) => drawer.Draw(static () => new Banner(), 1, s_area);

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        using (recorder.Plane(_place))
        {
            recorder.Draw(_wall);
        }

        // Paper behind the words, which ends softly
        var paper = Background;
        recorder.FillRect(s_area, new LinearGradient(new(590, 0), new(700, 0), [new(0, paper), new(1, paper.WithAlpha(0))]));

        DrawLogo(recorder, Matrix3x2F64.CreateScale(0.25) * Matrix3x2F64.CreateTranslation(57, 142));
        using var pen = new TextPen(recorder);
        var name = pen.Write("XenoAtom", Fonts.GetDisplay(58, 400), Palette.Ink, 64, 284);
        pen.Write(".Drawing", Fonts.GetDisplay(58, 700), Palette.Ink, 64 + name.Width, 284);
        pen.Write("2D vector drawing for .NET", Fonts.GetDisplay(32, 500), Palette.Indigo, 66, 364);
        pen.Write("Shapes, text, images and effects,", Fonts.GetSans(22), Palette.Muted, 66, 420);
        pen.Write("on the GPU with Vulkan or without one", Fonts.GetSans(22), Palette.Muted, 66, 452);
    }

    /// <summary>Records the tiles in columns, around the origin.</summary>
    private static Picture CreateWall()
    {
        var pages = new Dictionary<string, (Picture Content, Color Background)>();
        var recorder = new PictureRecorder();
        var left = -(s_columns.Length * (ColumnWidth + Gap) - Gap) / 2;
        foreach (var (up, tiles) in s_columns)
        {
            var top = -s_area.Height / 2 - up;
            foreach (var (name, part) in tiles)
            {
                if (!pages.TryGetValue(name, out var page))
                {
                    pages.Add(name, page = RecordPage(name));
                }
                var scale = ColumnWidth / part.Width;
                var tile = new RoundedRectF64(RectF64.FromSize(left, top, ColumnWidth, part.Height * scale), 20);
                recorder.DrawShadow(tile, new Shadow { Color = Palette.Ink.WithAlpha(0.18), Offset = new SizeF64(0, 10), Blur = 28 });
                using (recorder.Clip(tile))
                {
                    recorder.FillRoundedRect(tile, page.Background);
                    recorder.Draw(page.Content, Matrix3x2F64.CreateTranslation(-part.Left, -part.Top) * Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(left, top));
                }
                top += tile.Rect.Height + Gap;
            }
            left += ColumnWidth + Gap;
        }
        return recorder.Finish();
    }

    private static (Picture Content, Color Background) RecordPage(string name)
    {
        using var page = PageList.All.Single(item => item.Name == name).Create();
        var recorder = new PictureRecorder();
        page.Draw(recorder, PageDrawer.Seconds);
        return (recorder.Finish(), page.Background);
    }

    // The same shapes as in img/XenoAtom.Drawing.svg
    private static void DrawLogo(PictureRecorder recorder, in Matrix3x2F64 place)
    {
        var ink = new LinearGradient(new(490, 440), new(40, 420), [new(0, Color.Parse("#ffc44e")), new(0.5, Color.Parse("#ff8f25")), new(1, Color.Parse("#f04424"))]);
        recorder.Stroke(GeometryPath.Parse("M68 380C36 470 118 522 206 464C290 408 370 376 474 454"), new Stroke(44) { Cap = LineCap.Round }, ink, place);

        var nib = Matrix3x2F64.CreateRotation(double.DegreesToRadians(45)) * Matrix3x2F64.CreateTranslation(100, 350) * place;
        var lit = new LinearGradient(new(0, -408), new(0, 0), [new(0, Color.Parse("#6fe0ff")), new(0.45, Color.Parse("#34afff")), new(1, Color.Parse("#1969f1"))]);
        var shaded = new LinearGradient(new(0, -408), new(0, 0), [new(0, Color.Parse("#2f9dff")), new(0.45, Color.Parse("#1769f0")), new(1, Color.Parse("#0b2fa6"))]);
        recorder.Fill(GeometryPath.Parse("M-8 -26V-166A34 34 0 0 1 -8 -232.1V-408H-68L-116 -268C-116 -164 -44 -106 -8 -26Z"), lit, nib);
        recorder.Fill(GeometryPath.Parse("M8 -26V-166A34 34 0 0 0 8 -232.1V-408H68L116 -268C116 -164 44 -106 8 -26Z"), shaded, nib);
    }
}
