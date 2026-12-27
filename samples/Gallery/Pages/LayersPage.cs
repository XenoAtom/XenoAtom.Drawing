using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Several shapes that are drawn as one: with an opacity, without seams, and in each other.</summary>
internal sealed class LayersPage : Page
{
    private static readonly Color s_night = Color.Parse("#0d1230");

    private readonly GeometryPath _wing = GeometryPath.Parse("M0 4C14-34 44-62 66-54C84-46 70-10 44 2C62 6 62 34 44 44C24 52 6 28 0 4Z");
    private readonly GeometryPath _lowerWing = GeometryPath.Parse("M0 6C22 0 54 12 52 34C50 56 24 58 12 38C6 28 2 16 0 6Z");
    private readonly (GeometryPath Path, Color Color)[] _facets = CreateGem();
    private readonly ImagePattern[] _lenses;
    private readonly Picture _van = Scenery.CreateVan();
    private readonly Picture _window = CreateWindow();
    private readonly Picture _dialog = CreateDialog();
    private readonly LayerOptions _disabled = new() { Opacity = 0.55, ColorMatrix = ColorMatrix.CreateSaturation(0.2) };

    private readonly Picture _captions = Captions.Create("Layers", "What is drawn in a `Layer` becomes one picture first, and then goes to the page",
        ("each shape with half of its opacity", 149, 246), ("`Layer(0.5)`: all of them together", 400, 246), ("one van with an `Opacity` from 0.1 to 1", 651, 246),
        ("neighbors have a seam between them", 149, 446), ("`IsSeamless`: no seam", 400, 446), ("a window that waits, in a layer", 651, 446));

    public LayersPage() => _lenses = [CreateLens(149, isSeamless: false), CreateLens(400, isSeamless: true)];

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 6; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 3 * 251, 84 + i / 3 * 200, 234, 186));
        }
        recorder.Draw(_captions);

        DrawButterfly(recorder, 149, 0.5);
        using (recorder.Layer(0.5))
        {
            DrawButterfly(recorder, 400, 1);
        }

        for (var i = 0; i < 7; i++)
        {
            using (recorder.Layer(0.1 + 0.9 * Math.Pow(i / 6.0, 1.6)))
            {
                recorder.Draw(_van, Matrix3x2F64.CreateScale(0.95) * Matrix3x2F64.CreateRotation(-0.32) * Matrix3x2F64.CreateTranslation(588 + i * 21, 204 - i * 11));
            }
        }

        // The same facets with common edges. A pixel at an edge is in two of them, and in no one completely
        for (var i = 0; i < 2; i++)
        {
            var center = 149 + i * 251;
            recorder.FillEllipse(GetCircle(new(center, 364), 68), s_night);
            using (recorder.Layer(new LayerOptions { IsSeamless = i == 1 }))
            {
                DrawGem(recorder, new(center, 366));
            }

            // Where the facets meet, with pixels that are eight times as large
            var lens = GetCircle(new(center + 62, 400), 30);
            recorder.StrokeEllipse(GetCircle(new(center, 358), 5), new Stroke(1.5), Colors.White);
            recorder.StrokeLine(new(center + 4.5, 361), new(center + 37, 383), new Stroke(1.5), Colors.White);
            recorder.FillEllipse(lens, _lenses[i]);
            recorder.StrokeEllipse(lens, new Stroke(2.5), Colors.White);
            recorder.StrokeEllipse(lens.Inflate(1.75), new Stroke(1), Palette.Line);
        }

        // A layer can have layers in it, and other options than its opacity
        using (recorder.Layer(_disabled))
        {
            recorder.Draw(_window, Matrix3x2F64.CreateTranslation(551, 298));
        }
        recorder.Draw(_dialog, Matrix3x2F64.CreateTranslation(591, 330));
    }

    private void DrawButterfly(PictureRecorder recorder, double center, double opacity)
    {
        foreach (var side in (ReadOnlySpan<double>)[-1, 1])
        {
            var place = Matrix3x2F64.CreateScale(side, 1) * Matrix3x2F64.CreateTranslation(center, 164);
            recorder.Fill(_lowerWing, Palette.Pink.WithAlpha(opacity), place);
            recorder.Fill(_wing, Palette.Indigo.WithAlpha(opacity), place);
            recorder.FillEllipse(GetCircle(new(50, -32), 15), Palette.Sky.WithAlpha(opacity), place);
            recorder.FillEllipse(GetCircle(new(50, -32), 7), Palette.Amber.WithAlpha(opacity), place);
            recorder.FillEllipse(GetCircle(new(36, 26), 9), Palette.Amber.WithAlpha(opacity), place);
        }
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(center - 5, 140, 10, 62), 5), Palette.Ink.WithAlpha(opacity));
        recorder.FillEllipse(GetCircle(new(center, 138), 8), Palette.Ink.WithAlpha(opacity));
    }

    private void DrawGem(PictureRecorder recorder, PointF64 center)
    {
        foreach (var (path, color) in _facets)
        {
            recorder.Fill(path, color, Matrix3x2F64.CreateTranslation(center.X, center.Y));
        }
    }

    /// <summary>Draws the middle of the gem with two pixels for a unit, and makes a paint of the pixels.</summary>
    private ImagePattern CreateLens(double center, bool isSeamless)
    {
        const int Size = 16;
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { IsSeamless = isSeamless }))
        {
            DrawGem(recorder, new(0, 8));
        }
        var image = recorder.ToBitmap(new(Size, Size), new RenderOptions { Background = s_night, Transform = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(Size / 2 + 0.5, Size / 2 + 0.5) });
        return new ImagePattern(image) { Filter = ImageFilter.Nearest, Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, Size, Size), GetCircle(new(center + 62, 400), 32)) };
    }

    private static (GeometryPath, Color)[] CreateGem()
    {
        PointF64[] top = [new(-28, -34), new(0, -34), new(28, -34)];
        PointF64[] middle = [new(-52, -8), new(-26, -8), new(0, -8), new(26, -8), new(52, -8)];
        PointF64 bottom = new(0, 46);
        PointF64[][] facets =
        [
            [top[0], middle[0], middle[1]], [top[0], middle[1], top[1]], [top[1], middle[1], middle[2]], [top[1], middle[2], middle[3]], [top[1], middle[3], top[2]], [top[2], middle[3], middle[4]],
            [middle[0], middle[1], bottom], [middle[1], middle[2], bottom], [middle[2], middle[3], bottom], [middle[3], middle[4], bottom],
        ];
        string[] colors = ["#a6f0e6", "#e3fffa", "#8be4dd", "#c2f7ef", "#74d5d6", "#9debe3", "#4fc1cb", "#86e0dd", "#5fcbd0", "#36a3b8"];
        return [.. facets.Select((facet, i) => (new PathBuilder().AddPolygon(facet).Build(), Color.Parse(colors[i])))];
    }

    private static Picture CreateWindow()
    {
        var recorder = new PictureRecorder();
        using var pen = new TextPen(recorder);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 200, 132), 9), Color.Parse("#e9ebfb"));
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 200, 22), topLeft: 9, topRight: 9, bottomRight: 0, bottomLeft: 0), Palette.Indigo);
        pen.Write("Photos", Fonts.GetSans(10, 600), Colors.White, 10, 4);
        for (var i = 0; i < 8; i++)
        {
            var image = (i % 4) switch { 0 => SampleImages.Balloons, 1 => SampleImages.Beach, 2 => SampleImages.City, _ => SampleImages.Dunes };
            recorder.DrawImage(image, RectF64.FromSize(8 + i % 4 * 47, 30 + i / 4 * 50, 43, 44), new ImageOptions { Source = RectF64.FromSize(i / 4 * 200, 40, 340, 348) });
        }
        return recorder.Finish();
    }

    private static Picture CreateDialog()
    {
        var recorder = new PictureRecorder();
        using var pen = new TextPen(recorder);
        var card = new RoundedRectF64(new RectF64(0, 0, 120, 74), 9);
        recorder.DrawShadow(card, new Shadow { Color = Palette.Ink.WithAlpha(0.45), Offset = new SizeF64(0, 6), Blur = 20 });
        recorder.FillRoundedRect(card, Colors.White);
        pen.Write("Delete 8 photos?", Fonts.GetSans(11, 650), Palette.Ink, 60, 12, 0.5);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(10, 42, 57, 62), 6), Color.Parse("#eceef7"));
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(63, 42, 110, 62), 6), Palette.Coral);
        pen.Write("Keep", Fonts.GetSans(10, 600), Palette.Ink, 33.5, 45, 0.5);
        pen.Write("Delete", Fonts.GetSans(10, 600), Colors.White, 86.5, 45, 0.5);
        return recorder.Finish();
    }
}
