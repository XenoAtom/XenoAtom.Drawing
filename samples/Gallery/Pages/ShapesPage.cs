using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Small pictures, each one made with a single method of a recorder: above the ones that fill a shape, and below the ones that draw its outline.</summary>
internal sealed class ShapesPage : Page
{
    private readonly GeometryPath _leaf = GeometryPath.Parse("M0 58C-52 34-54-22 0-62C54-22 52 34 0 58Z");
    private readonly GeometryPath _heart = GeometryPath.Parse("M0 46C-68 4-52-46-24-46C-10-46-3-37 0-28C3-37 10-46 24-46C52-46 68 4 0 46Z");
    private readonly Picture _captions = Captions.Create("Shapes", "Each picture needs only one method",
        ("`FillRect`", 100, 246), ("`FillRoundedRect`", 250, 246), ("a radius per corner", 400, 246), ("`FillEllipse`", 550, 246), ("`Fill`", 700, 246),
        ("`StrokeRect`", 100, 446), ("`StrokeRoundedRect`", 250, 446), ("`StrokeLine`", 400, 446), ("`StrokeEllipse`", 550, 446), ("`Stroke`", 700, 446));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 10; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 5 * 150, 84 + i / 5 * 200, 136, 186));
        }
        recorder.Draw(_captions);

        DrawHouses(recorder, new PointF64(100, 226));
        DrawKeys(recorder, new PointF64(250, 166));
        DrawPenguin(recorder, new PointF64(400, 168));
        DrawPlanet(recorder, new PointF64(550, 166));
        for (var i = 0; i < 9; i++)
        {
            // A path is drawn at the origin, and its matrix brings it to its place. From the outer leaves to the ones in the middle
            var angle = (i % 2 == 0 ? 1 : -1) * (4 - i / 2) * 0.42;
            var place = Matrix3x2F64.CreateScale(0.23, 0.47, new PointF64(0, 58)) * Matrix3x2F64.CreateRotation(angle, new PointF64(0, 58)) * Matrix3x2F64.CreateTranslation(700, 134);
            recorder.Fill(_leaf, Color.FromOklch(0.62 + 0.03 * i, 0.13, 180 - i * 6), place);
        }

        // Half of a line is on each side of the edge
        var side = 106.0;
        for (var i = 0; i < 16; i++)
        {
            // The corners of each square lie on the sides of the one around it
            const double Angle = 0.12;
            var turn = Matrix3x2F64.CreateRotation(i * Angle, new PointF64(100, 366));
            recorder.StrokeRect(RectF64.FromSize(100 - side / 2, 366 - side / 2, side, side), new Stroke(1.6), Color.Lerp(Palette.Indigo, Palette.Pink, i / 15.0), turn);
            side /= Math.Cos(Angle) + Math.Sin(Angle);
        }
        for (var i = 0; i < 6; i++)
        {
            var edge = RectF64.FromSize(250 - 52, 366 - 52, 104, 104).Deflate(i * 9);
            recorder.StrokeRoundedRect(new RoundedRectF64(edge, 34 - i * 5), new Stroke(4.5), Color.FromOklch(0.72, 0.16, 25 + i * 11));
        }
        for (var i = 0; i < 48; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / 48);
            var length = 38 + 14 * Math.Sin(i * Math.Tau / 8);
            recorder.StrokeLine(new(400 + cos * 18, 366 + sin * 18), new(400 + cos * length, 366 + sin * length), new Stroke(2.4) { Cap = LineCap.Round }, Color.FromOklch(0.74, 0.14, 200 + i * 2.6));
        }

        // An atom: the same ellipse three times
        for (var i = 0; i < 3; i++)
        {
            recorder.StrokeEllipse(new RectF64(550 - 54, 366 - 20, 550 + 54, 366 + 20), new Stroke(3), Palette.Sky, Matrix3x2F64.CreateRotation(i * Math.PI / 3, new PointF64(550, 366)));
        }

        // Its core is a line that is as wide as the ellipse
        recorder.StrokeEllipse(RectF64.FromSize(545.5, 361.5, 9, 9), new Stroke(9), Palette.Coral);

        for (var i = 0; i < 5; i++)
        {
            recorder.Stroke(_heart, new Stroke(2.6 / (1 - i * 0.2)) { Join = LineJoin.Round }, Color.Lerp(Palette.Coral, Palette.Pink, i / 4.0), Matrix3x2F64.CreateScale(1.05 * (1 - i * 0.2)) * Matrix3x2F64.CreateTranslation(700, 368));
        }
    }

    private static void DrawHouses(PictureRecorder recorder, PointF64 middle)
    {
        ReadOnlySpan<double> heights = [52, 84, 118, 70, 96];
        for (var i = 0; i < heights.Length; i++)
        {
            var house = RectF64.FromSize(middle.X - 53 + i * 22, middle.Y - heights[i], 18, heights[i]);
            recorder.FillRect(house, Color.Lerp(Palette.Indigo, Palette.Sky, i / 4.0));
            for (var window = 0; window < (int)(heights[i] - 8) / 11 * 2; window++)
            {
                recorder.FillRect(RectF64.FromSize(house.Left + 4 + window % 2 * 6, house.Top + 7 + window / 2 * 11, 4, 5), (window * 5 + i * 3) % 7 < 3 ? Palette.Amber : Colors.White.WithAlpha(0.35));
            }
        }
    }

    private static void DrawKeys(PictureRecorder recorder, PointF64 center)
    {
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(center.X - 41, center.Y - 58, 82, 116), 16), Palette.Ink);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(center.X - 32, center.Y - 49, 64, 24), 7), Color.Parse("#c9f2e4"));
        for (var i = 0; i < 12; i++)
        {
            var key = RectF64.FromSize(center.X - 32 + i % 4 * 16.8, center.Y - 16 + i / 4 * 21, 13.6, 17);
            recorder.FillRoundedRect(new RoundedRectF64(key, 4.5), i % 4 == 3 ? Palette.Amber : i == 8 ? Palette.Coral : Colors.White.WithAlpha(0.85));
        }
    }

    // Each corner has a radius of its own, which can also be wider than high
    private static void DrawPenguin(PictureRecorder recorder, PointF64 center)
    {
        foreach (var side in (ReadOnlySpan<double>)[-1, 1])
        {
            var place = Matrix3x2F64.CreateRotation(0.32) * Matrix3x2F64.CreateScale(side, 1) * Matrix3x2F64.CreateTranslation(center.X + side * 33, center.Y - 10);
            recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-9, 0, 9, 46), topLeft: 3, topRight: 18, bottomRight: 3, bottomLeft: 18), Color.Parse("#2b3566"), place);
            recorder.FillRoundedRect(Create(side * 14 - 11, 47, 22, 10, top: new(11, 8), bottom: new(5, 2)), Palette.Amber);
        }
        recorder.FillRoundedRect(Create(-34, -58, 68, 110, top: new(34, 48), bottom: new(34, 62)), Palette.Ink);
        recorder.FillRoundedRect(Create(-25, -14, 50, 62, top: new(25, 22), bottom: new(25, 40)), Color.Parse("#eef0f8"));
        foreach (var side in (ReadOnlySpan<double>)[-1, 1])
        {
            recorder.FillRoundedRect(Create(side * 10 - 11, -44, 22, 30, top: new(11, 13), bottom: new(11, 17)), Color.Parse("#eef0f8"));
            recorder.FillRoundedRect(Create(side * 9 - 2.5, -34, 5, 6, top: new(2.5, 3), bottom: new(2.5, 3)), Palette.Ink);
        }
        recorder.FillRoundedRect(Create(-8, -27, 16, 11, top: new(8, 3), bottom: new(8, 8)), Palette.Amber);

        // A scarf
        recorder.FillRoundedRect(Create(9, -6, 11, 26, top: new(2, 2), bottom: new(3, 3)), Color.Parse("#e2503f"));
        recorder.FillRoundedRect(Create(-31, -13, 62, 11, top: new(8, 4), bottom: new(18, 7)), Palette.Coral);

        RoundedRectF64 Create(double x, double y, double width, double height, SizeF64 top, SizeF64 bottom)
            => new(RectF64.FromSize(center.X + x, center.Y + y, width, height), top, top, bottom, bottom);
    }

    private static void DrawPlanet(PictureRecorder recorder, PointF64 center)
    {
        Fill(0, 0, 52, Palette.Night);
        foreach (var (x, y, radius) in (ReadOnlySpan<(double, double, double)>)[(-30, -18, 1.4), (-14, -40, 1), (26, -34, 1.5), (39, -8, 1), (-38, 12, 1), (10, 42, 1.3), (30, 32, 1)])
        {
            Fill(x, y, radius, Colors.White);
        }
        Fill(0, 2, 27, Palette.Coral);
        Fill(-9, -5, 6.5, Color.Parse("#e2503f"));
        Fill(9, 9, 9, Color.Parse("#e2503f"));
        Fill(8, -12, 3.5, Color.Parse("#e2503f"));
        Fill(35, -22, 7, Palette.Amber);

        void Fill(double x, double y, double radius, Color color) => recorder.FillEllipse(RectF64.FromSize(center.X + x - radius, center.Y + y - radius, radius * 2, radius * 2), color);
    }
}
