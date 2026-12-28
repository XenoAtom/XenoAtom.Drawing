using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The pictures of site/docs/drawing.md, paths.md and images.md.</summary>
internal static class ShapePictures
{
    /// <summary>Draws them all.</summary>
    /// <param name="write">Writes a picture with a name, a width and a height. The last number says how many times larger its pixels are in the file.</param>
    public static void Write(Action<string, int, int, Action<PictureRecorder>, int> write)
    {
        write("card.png", 240, 140, DrawCard, 1);
        write("fill-rules.png", 480, 130, DrawFillRules, 1);
        write("strokes.png", 600, 210, DrawStrokes, 1);
        write("nine-parts.png", 420, 120, DrawNineParts, 1);
        write("tiles.png", 480, 140, DrawTiles, 1);
    }

    // The first program of site/docs/drawing.md
    private static void DrawCard(PictureRecorder recorder)
    {
        recorder.FillRect(new(0, 0, 240, 140), Colors.White);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(20, 20, 220, 120), 12), Colors.SteelBlue);
        recorder.StrokeLine(new(40, 70), new(200, 70), new Stroke(4) { Cap = LineCap.Round }, Colors.White);
        recorder.FillEllipse(new RectF64(150, 50, 190, 90), Colors.Gold);
    }

    // A star that crosses itself, and two circles with the same direction
    private static void DrawFillRules(PictureRecorder recorder)
    {
        recorder.FillRect(new(0, 0, 480, 130), Colors.White);
        var star = GeometryPath.Parse("M50 5 79 95 2 39H98L21 95Z");
        var rings = new PathBuilder().AddEllipse(new(5, 5, 95, 95)).AddEllipse(new(28, 28, 72, 72)).Build();
        for (var i = 0; i < 4; i++)
        {
            var rule = i % 2 == 0 ? FillRule.NonZero : FillRule.EvenOdd;
            var place = Matrix3x2F64.CreateTranslation(10 + i * 120, 5);
            recorder.Fill(i < 2 ? star : rings, rule, Colors.Teal, place);
            recorder.Stroke(i < 2 ? star : rings, new Stroke(1.5) { Join = LineJoin.Round }, Colors.MidnightBlue, place);
            DrawCaption(recorder, rule.ToString(), 120 * i, 108, 120);
        }
    }

    // Joins and caps with the path in them, and three lines with dashes
    private static void DrawStrokes(PictureRecorder recorder)
    {
        recorder.FillRect(new(0, 0, 600, 210), Colors.White);
        var corner = new PathBuilder().MoveTo(new(22, 82)).LineTo(new(50, 26)).LineTo(new(78, 82)).Build();
        foreach (var join in Enum.GetValues<LineJoin>())
        {
            var left = (int)join * 100;
            DrawPath(corner, new Stroke(18) { Join = join }, left);
            DrawCaption(recorder, join.ToString(), left, 100, 100);
        }

        var line = new PathBuilder().MoveTo(new(28, 60)).LineTo(new(72, 60)).Build();
        foreach (var cap in Enum.GetValues<LineCap>())
        {
            var left = 300 + (int)cap * 100;
            DrawPath(line, new Stroke(26) { Cap = cap }, left);
            DrawCaption(recorder, cap.ToString(), left, 100, 100);
        }

        ReadOnlySpan<Stroke> strokes = [new(5) { Dashes = [16, 10] }, new(5) { Dashes = [16, 10], Cap = LineCap.Round }, new(6) { Dashes = [0, 12], Cap = LineCap.Round }];
        ReadOnlySpan<string> captions = ["Dashes = [16, 10]", "The same with round caps", "Dashes = [0, 12], round caps"];
        for (var i = 0; i < strokes.Length; i++)
        {
            recorder.StrokeLine(new(i * 200 + 20, 150), new(i * 200 + 180, 150), strokes[i], Colors.SteelBlue);
            DrawCaption(recorder, captions[i], i * 200, 172, 200);
        }

        void DrawPath(GeometryPath path, Stroke stroke, double left)
        {
            var place = Matrix3x2F64.CreateTranslation(left, 0);
            recorder.Stroke(path, stroke, Colors.SteelBlue, place);
            recorder.Stroke(path, new Stroke(1.5), Colors.White, place);
            foreach (var point in path.Points)
            {
                recorder.FillEllipse(RectF64.FromSize(point.X - 2.5, point.Y - 2.5, 5, 5), Colors.White, place);
            }
        }
    }

    // A button of 32 x 32 pixels, and what nine parts of it give
    private static void DrawNineParts(PictureRecorder recorder)
    {
        var small = new PictureRecorder();
        small.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 32, 32), 12), Colors.MidnightBlue);
        small.FillRoundedRect(new RoundedRectF64(new RectF64(2, 2, 30, 30), 10), new LinearGradient(new(0, 2), new(0, 30), Colors.LightSkyBlue, Colors.SteelBlue));
        var button = small.ToBitmap(new(32, 32));

        recorder.FillRect(new(0, 0, 420, 120), Colors.White);
        recorder.DrawImage(button, RectF64.FromSize(20, 44, 32, 32));
        var options = new ImageOptions { NineSliceCenter = new RectF64(12, 12, 20, 20) };
        recorder.DrawImage(button, RectF64.FromSize(90, 40, 180, 40), options);
        recorder.DrawImage(button, RectF64.FromSize(310, 10, 90, 100), options);
    }

    // A small image in a larger square, with each of the modes
    private static void DrawTiles(PictureRecorder recorder)
    {
        var small = new PictureRecorder();
        small.FillRect(new(0, 0, 32, 32), Colors.Gold);
        small.FillRect(new(0, 0, 32, 10), Colors.Teal);
        small.Fill(new PathBuilder().AddPolygon(new(8, 14), new(26, 21), new(8, 28)).Build(), Colors.Crimson);
        var image = small.ToBitmap(new(32, 32));

        recorder.FillRect(new(0, 0, 480, 140), Colors.White);
        foreach (var tile in Enum.GetValues<ImageTile>())
        {
            var left = (int)tile * 120;
            var square = RectF64.FromSize(left + 12, 12, 96, 96);
            recorder.FillRect(square, new ImagePattern(image) { TileX = tile, TileY = tile, Transform = Matrix3x2F64.CreateTranslation(left + 44, 44) });
            recorder.StrokeRect(square.Inflate(0.5), new Stroke(1), Colors.LightGray);
            DrawCaption(recorder, tile.ToString(), left, 118, 120);
        }
    }

    private static void DrawCaption(PictureRecorder recorder, string text, double left, double top, double width)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        builder.Append(text, new TextStyle(new Font(SceneText.Regular.Face, 12), Colors.Black)).Build(new() { MaxWidth = width, MaxLines = 1, Alignment = TextAlignment.Center }).Draw(recorder, new PointF64(left, top));
    }
}
