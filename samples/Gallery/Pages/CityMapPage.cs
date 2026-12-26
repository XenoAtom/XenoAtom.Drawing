using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>The map of a city that does not exist: roads in several widths with borders, names along the streets, water, parks and a route.</summary>
internal sealed class CityMapPage : Page
{
    private const double RingWidth = 32;
    private const int RingCount = 19;
    private const int Boulevard = 4;
    private const int Motorway = 9;

    private static readonly Color s_land = Color.Parse("#f1f1ee");
    private static readonly Color s_water = Color.Parse("#a5d5f5");
    private static readonly Color s_park = Color.Parse("#c9e9bd");
    private static readonly Color s_building = Color.Parse("#d9dbe4");
    private static readonly Color s_streetBorder = Color.Parse("#d3d6df");
    private static readonly PointF64 s_center = new(452, 214);

    private readonly GeometryPath _river = GeometryPath.Parse("M-40 330C70 268 150 372 262 356S430 262 520 318S640 470 850 400");
    private readonly TextLayoutBuilder _builder = new(Fonts.Fallback);
    private readonly Picture _picture;

    public CityMapPage()
    {
        var recorder = new PictureRecorder();
        DrawBuildings(recorder);
        DrawParks(recorder);
        DrawRoads(recorder);
        DrawNames(recorder);
        DrawPlaces(recorder);
        DrawRoute(recorder);
        DrawControls(recorder);
        _picture = recorder.Finish();
        _builder.Dispose();
    }

    public override Color Background => s_land;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    // The city has rings around its center, and streets from there to the outside. This place says for a ring and a part of the whole turn where it
    // is on the map. The waves in it make the city look as if it had grown.
    private static PointF64 At(double ring, double turn)
    {
        var angle = turn * Math.Tau;
        var radius = (ring * RingWidth + 14) * (1 + 0.05 * Math.Sin(3 * angle + 1) + 0.03 * Math.Sin(5 * angle + ring * 0.2));
        angle += 0.09 * Math.Sin(ring * 0.55);
        return new(s_center.X + radius * Math.Cos(angle), s_center.Y + radius * Math.Sin(angle) * 0.94);
    }

    // The blocks of an outer ring are as wide as those of an inner one, because there are more of them
    private static int GetBlockCount(int ring) => ring switch { < 2 => 12, < 6 => 24, < 12 => 48, _ => 96 };

    private static GeometryPath CreateRing(double ring, double from = 0, double to = 1)
    {
        var steps = (int)Math.Ceiling((ring + 1) * 40 * Math.Abs(to - from));
        var path = new PathBuilder().MoveTo(At(ring, from));
        for (var i = 1; i <= steps; i++)
        {
            path.LineTo(At(ring, double.Lerp(from, to, (double)i / steps)));
        }
        return (to - from == 1 ? path.Close() : path).Build();
    }

    private static GeometryPath CreateSpoke(double turn, double from, double to)
    {
        const int StepsOfRing = 6;
        var steps = (int)Math.Ceiling(Math.Abs(to - from) * StepsOfRing);
        var path = new PathBuilder().MoveTo(At(from, turn));
        for (var i = 1; i <= steps; i++)
        {
            path.LineTo(At(double.Lerp(from, to, (double)i / steps), turn));
        }
        return path.Build();
    }

    private static void DrawBuildings(PictureRecorder recorder)
    {
        var random = new Random(8);
        for (var ring = 0; ring < RingCount; ring++)
        {
            var blocks = GetBlockCount(ring);
            for (var block = 0; block < blocks; block++)
            {
                // Two rows of houses with a yard between them
                for (var row = 0; row < 2; row++)
                {
                    var houses = random.Next(2, 5);
                    for (var i = 0; i < houses; i++)
                    {
                        if (random.NextDouble() < 0.12)
                        {
                            continue;
                        }
                        double inner = ring + (row == 0 ? 0.17 : 0.56 + 0.06 * random.NextDouble()), outer = ring + (row == 0 ? 0.4 + 0.06 * random.NextDouble() : 0.83);
                        var margin = 5 / (Math.Tau * (ring * RingWidth + 30));
                        var width = (1.0 / blocks - 2 * margin) / houses;
                        double left = (double)block / blocks + margin + i * width, right = left + width * 0.94;
                        var house = new PathBuilder().AddPolygon(At(inner, left), At(outer, left), At(outer, right), At(inner, right)).Build();
                        if (house.Bounds.IntersectsWith(new RectF64(0, 0, Width, Height)))
                        {
                            recorder.Fill(house, Color.Lerp(s_building, Colors.White, 0.35 * random.NextDouble()));
                        }
                    }
                }
            }
        }
    }

    private static void DrawParks(PictureRecorder recorder)
    {
        var random = new Random(4);
        DrawPark(6.08, 7.92, 32, 38);
        DrawPark(2.1, 3.9, 13, 14);
        DrawPark(10.1, 12.9, 3, 5);
        DrawPark(9.15, 11.9, 20, 24);

        // A lake in the largest park
        recorder.FillEllipse(RectF64.FromSize(206, 78, 54, 24), s_water, Matrix3x2F64.CreateRotation(-0.75, new PointF64(233, 90)));

        void DrawPark(double inner, double outer, int first, int last)
        {
            var (from, to) = (first / 48.0 + 0.002, last / 48.0 - 0.002);
            var edge = new PathBuilder();
            const int Steps = 40;
            for (var i = 0; i <= Steps; i++)
            {
                _ = i == 0 ? edge.MoveTo(At(inner, from)) : edge.LineTo(At(inner, double.Lerp(from, to, (double)i / Steps)));
            }
            for (var i = Steps; i >= 0; i--)
            {
                edge.LineTo(At(outer, double.Lerp(from, to, (double)i / Steps)));
            }
            recorder.Fill(edge.Close().Build(), s_park);

            var trees = (int)((outer - inner) * (last - first) * 9);
            for (var i = 0; i < trees; i++)
            {
                var place = At(double.Lerp(inner + 0.12, outer - 0.12, random.NextDouble()), double.Lerp(from + 0.002, to - 0.002, random.NextDouble()));
                recorder.FillEllipse(GetCircle(place, 1.2 + 1.6 * random.NextDouble()), Color.Parse("#a4d397"));
            }
        }
    }

    private void DrawRoads(PictureRecorder recorder)
    {
        List<GeometryPath> streets = [], main = [], motorway = [CreateRing(Motorway)];
        for (var ring = 0; ring < RingCount; ring++)
        {
            if (ring is 1 or Boulevard or 13)
            {
                main.Add(CreateRing(ring));
            }
            else if (ring != Motorway)
            {
                streets.Add(CreateRing(ring));
            }
            for (var i = 0; i < GetBlockCount(ring); i++)
            {
                streets.Add(CreateSpoke((double)i / GetBlockCount(ring), ring, ring + 1));
            }
        }
        for (var i = 0; i < 6; i++)
        {
            main.Add(CreateSpoke(i / 6.0 + 1 / 24.0, 1, RingCount));
        }
        motorway.Add(CreateSpoke(23 / 24.0, Motorway, RingCount));
        motorway.Add(CreateSpoke(11 / 24.0, Motorway, RingCount));

        // First the borders of all roads of a kind and then their middles, so that crossings are open. The river hides the small streets, and the
        // others go over it on bridges
        DrawLines(recorder, streets, 4.6, s_streetBorder, 3.4, Colors.White);
        var round = new Stroke(1) { Cap = LineCap.Round, Join = LineJoin.Round };
        recorder.Stroke(_river, round with { Width = 40 }, Color.Parse("#8cc3e8"));
        recorder.Stroke(_river, round with { Width = 38 }, s_water);
        DrawLines(recorder, main, 8.4, Color.Parse("#e6b754"), 6.4, Color.Parse("#ffe39f"));
        DrawLines(recorder, motorway, 11.4, Color.Parse("#e08a3c"), 9, Color.Parse("#ffbe73"));
        DrawLines(recorder, motorway, 0.8, Color.Parse("#e08a3c"), 0, default);

        // A railway: a dark line, with bright dashes on it
        var railway = CreateSpoke(0.62, 0.3, RingCount);
        recorder.Stroke(railway, new Stroke(3.4), Color.Parse("#7d8399"));
        recorder.Stroke(railway, new Stroke(2) { Dashes = [7, 7] }, Colors.White);
    }

    private static void DrawLines(PictureRecorder recorder, List<GeometryPath> roads, double border, Color borderColor, double width, Color color)
    {
        foreach (var road in roads)
        {
            recorder.Stroke(road, new Stroke(border) { Join = LineJoin.Round }, borderColor);
        }
        foreach (var road in roads)
        {
            recorder.Stroke(road, new Stroke(width) { Join = LineJoin.Round, Cap = LineCap.Round }, color);
        }
    }

    private void DrawNames(PictureRecorder recorder)
    {
        var street = new TextStyle(Fonts.GetSans(7.5, 550), Color.Parse("#6a5a34"));
        DrawName("Linden Boulevard", street, CreateRing(Boulevard, 0.47, 0.2), 34);
        DrawName("Ring Road", street, CreateRing(Motorway, 0.53, 0.72), 40);
        DrawName("Ring Road", street, CreateRing(Motorway, 0.27, 0.1), 70);
        DrawName("Observatory Road", street, CreateSpoke(1 / 6.0 * 5 + 1 / 24.0, 3, RingCount), 40);
        DrawName("Mill Road", street, CreateSpoke(1 / 6.0 * 3 + 1 / 24.0, 10, 1), 20);

        var small = new TextStyle(Fonts.GetSans(6, 500), Palette.Muted);
        DrawName("Kepler Street", small, CreateRing(6, 0.75, 0.95), 30);
        DrawName("Lantern Lane", small, CreateRing(2, 0.6, 0.98), 20);
        DrawName("Weaver Street", small, CreateRing(7, 0.86, 1), 14);
        DrawName("Baker Street", small, CreateRing(6, 0.47, 0.3), 32);
        DrawName("Lighthouse Lane", small, CreateRing(11, 0.24, 0.12), 30);

        var river = new TextStyle(new Font(Fonts.SerifItalic, 16, new FontOptions { Variations = [new FontVariation("wght", 500)] }), Color.Parse("#3578a8")) { LetterSpacing = 2 };
        DrawName("River Aster", river, _river, 104, isOnLine: true);
        DrawName("River Aster", river, _river, 612, isOnLine: true);

        var district = new TextStyle(Fonts.GetDisplay(12, 600), Color.Parse("#515a7c")) { LetterSpacing = 1.6 };
        foreach (var (name, x, y) in ((string, double, double)[])[("OLD TOWN", 453, 198), ("NORTH MILL", 330, 34), ("UNIVERSITY", 640, 170), ("HARBOUR", 592, 412), ("SOUTH BANK", 330, 440), ("GARDENS", 127, 238)])
        {
            var text = _builder.Clear().Append(name, district).Build();
            var place = Matrix3x2F64.CreateTranslation(x - text.Width / 2, y);
            foreach (var run in text.Runs)
            {
                recorder.Stroke(new PathBuilder().AddGlyphs(run.Glyphs!).Build(), new Stroke(4) { Join = LineJoin.Round }, Colors.White.WithAlpha(0.85), place);
            }
            text.Draw(recorder, place);
        }

        void DrawName(string name, TextStyle style, GeometryPath path, double start, bool isOnLine = false)
        {
            // The middle of the small letters is on the line of the street, so the baseline is a bit below it
            var text = new CurvedText(_builder.Clear().Append(name, style).Build(), new PathMeasure(CreateParallel(path, style.Font.Metrics.XHeight / 2)), start);
            if (!isOnLine)
            {
                recorder.Stroke(text.Outline, new Stroke(1.6) { Join = LineJoin.Round }, Colors.White.WithAlpha(0.8));
            }
            text.Draw(recorder, style.Color);
        }
    }

    /// <summary>Creates a line that runs beside a path, at its right side.</summary>
    private static GeometryPath CreateParallel(GeometryPath path, double distance)
    {
        var measure = new PathMeasure(path);
        var parallel = new PathBuilder();
        for (double at = 0; measure.TryGetPoint(at, out var point, out var direction) && at < measure.Length; at += 3)
        {
            var beside = point + new SizeF64(-direction.Height, direction.Width) * distance;
            _ = parallel.IsEmpty ? parallel.MoveTo(beside) : parallel.LineTo(beside);
        }
        return parallel.Build();
    }

    /// <summary>Draws what one can visit: icons of 24 × 24 units in a circle, with a name beside them.</summary>
    private void DrawPlaces(PictureRecorder recorder)
    {
        DrawPlace("Museum of Light", "M4 10 12 5l8 5v1.5H4zM6 13h2v5H6zM11 13h2v5h-2zM16 13h2v5h-2zM4 19h16v2H4z", Palette.Indigo, 454, 120);
        DrawPlace("Café Meridian", "M5 8h11v1.5h1.5a3 3 0 0 1 0 6H15.6A5 5 0 0 1 11.5 18h-2A4.5 4.5 0 0 1 5 13.5zM16 11v3h1.2a1.5 1.5 0 0 0 0-3zM5 19.5h12V21H5z", Palette.Coral, 336, 215);
        DrawPlace("Botanical Garden", "M12 3l5.5 7H15l4 5.5h-6V21h-2v-5.5H5L9 10H6.5z", Color.Parse("#3a9a4e"), 89, 277);
        DrawPlace("Aster Theatre", "M5 5h14v7a7 7 0 0 1-14 0zM8.3 8.5v1.7h2V8.5zM13.7 8.5v1.7h2V8.5zM8.5 13a3.7 3.7 0 0 0 7 0z", Palette.Pink, 396, 388, FillRule.EvenOdd);

        void DrawPlace(string name, string icon, Color color, double x, double y, FillRule fillRule = FillRule.NonZero)
        {
            recorder.DrawShadow(new RoundedRectF64(GetCircle(new(x, y), 8.5), 8.5), new Shadow { Color = Palette.Ink.WithAlpha(0.4), Offset = new SizeF64(0, 1), Blur = 4 });
            recorder.FillEllipse(GetCircle(new(x, y), 8.5), Colors.White);
            recorder.FillEllipse(GetCircle(new(x, y), 7.5), color);
            recorder.Fill(GeometryPath.Parse(icon), fillRule, Colors.White, Matrix3x2F64.CreateScale(0.42) * Matrix3x2F64.CreateTranslation(x - 5, y - 5.1));

            var text = _builder.Clear().Append(name, new TextStyle(Fonts.GetSans(7.5, 600), Color.Lerp(color, Palette.Ink, 0.35))).Build();
            var place = Matrix3x2F64.CreateTranslation(x + 11, y - text.Height / 2);
            foreach (var run in text.Runs)
            {
                recorder.Stroke(new PathBuilder().AddGlyphs(run.Glyphs!).Build(), new Stroke(2.4) { Join = LineJoin.Round }, Colors.White.WithAlpha(0.9), place);
            }
            text.Draw(recorder, place);
        }
    }

    private static void DrawRoute(PictureRecorder recorder)
    {
        // From the station to the lighthouse: along the boulevard, and then to the outside
        var path = new PathBuilder();
        Append(CreateRing(Boulevard, 0.62, 1 + 1 / 24.0));
        Append(CreateSpoke(1 / 24.0, Boulevard, 7.6));
        var route = path.Build();

        var line = new Stroke(7.5) { Cap = LineCap.Round, Join = LineJoin.Round };
        using (recorder.Layer(new LayerOptions { Blur = 5, TintColor = Palette.Ink.WithAlpha(0.45) }))
        {
            recorder.Stroke(route, line, Colors.Black, Matrix3x2F64.CreateTranslation(0, 2));
        }
        recorder.Stroke(route, line, Colors.White);
        recorder.Stroke(route, line with { Width = 5 }, Palette.Indigo);

        var (start, end) = (route.Points[0], route.Points[^1]);
        recorder.FillEllipse(GetCircle(start, 7), Colors.White);
        recorder.StrokeEllipse(GetCircle(start, 5.5), new Stroke(3), Palette.Indigo);

        // The pin stands on the end of the route
        var pin = GeometryPath.Parse("M0 0C-3-9-14-15-14-27A14 14 0 1 1 14-27C14-15 3-9 0 0Z");
        var place = Matrix3x2F64.CreateScale(1.25) * Matrix3x2F64.CreateTranslation(end.X, end.Y);
        using (recorder.Layer(new LayerOptions { Blur = 8, TintColor = Palette.Ink.WithAlpha(0.5) }))
        {
            recorder.Fill(pin, Colors.Black, Matrix3x2F64.CreateScale(1, 0.55) * Matrix3x2F64.CreateSkew(-0.6, 0) * place);
        }
        recorder.Fill(pin, new LinearGradient(new(0, -41), new(0, 0), Color.Parse("#ff8a72"), Color.Parse("#ec3f4b")), place);
        recorder.FillEllipse(GetCircle(new(0, -27), 5.5), Colors.White, place);

        void Append(GeometryPath part)
        {
            foreach (var point in part.Points)
            {
                _ = path.IsEmpty ? path.MoveTo(point) : path.LineTo(point);
            }
        }
    }

    private void DrawControls(PictureRecorder recorder)
    {
        // The field to search
        DrawCard(recorder, new RectF64(20, 20, 258, 60), 20);
        recorder.StrokeEllipse(new RectF64(36, 33, 47, 44), new Stroke(1.8), Palette.Muted);
        recorder.StrokeLine(new(45.6, 42.6), new(50, 47), new Stroke(1.8) { Cap = LineCap.Round }, Palette.Muted);
        Write("Port Lumen", Fonts.GetSans(13, 550), Palette.Ink, 62, 31);
        recorder.FillEllipse(new RectF64(226, 28, 250, 52), new LinearGradient(new(226, 28), new(250, 52), Palette.Pink, Palette.Amber));
        Write("A", Fonts.GetDisplay(12.5, 600), Colors.White, 234, 32);

        // The route
        DrawCard(recorder, new RectF64(20, 372, 258, 480), 16);
        Write("14 min", Fonts.GetDisplay(24, 650), Palette.Ink, 36, 382);
        Write("3.1 km along Linden Boulevard", Fonts.GetSans(10.5), Palette.Muted, 36, 412);
        recorder.StrokeLine(new(42, 444), new(42, 458), new Stroke(1.4) { Dashes = [0, 3.5], Cap = LineCap.Round }, Palette.Muted);
        recorder.StrokeEllipse(GetCircle(new(42, 439), 3), new Stroke(2), Palette.Indigo);
        recorder.FillEllipse(GetCircle(new(42, 463), 3.6), Palette.Coral);
        Write("Mill Station", Fonts.GetSans(11, 550), Palette.Ink, 54, 431);
        Write("Lighthouse Pier", Fonts.GetSans(11, 550), Palette.Ink, 54, 455);
        var button = new RoundedRectF64(new RectF64(186, 384, 244, 410), 13);
        recorder.DrawShadow(button, new Shadow { Color = Palette.Indigo.WithAlpha(0.5), Offset = new SizeF64(0, 3), Blur = 9 });
        recorder.FillRoundedRect(button, Palette.Indigo);
        Write("Start", Fonts.GetSans(12, 650), Colors.White, 200, 388);

        // Larger and smaller, and the scale
        DrawCard(recorder, new RectF64(748, 20, 780, 84), 10);
        recorder.StrokeLine(new(754, 52), new(774, 52), new Stroke(1), Palette.Line);
        var sign = new Stroke(1.8) { Cap = LineCap.Round };
        recorder.StrokeLine(new(758.5, 36), new(769.5, 36), sign, Palette.Ink);
        recorder.StrokeLine(new(764, 30.5), new(764, 41.5), sign, Palette.Ink);
        recorder.StrokeLine(new(758.5, 68), new(769.5, 68), sign, Palette.Ink);
        recorder.Stroke(GeometryPath.Parse("M700 474V480H780V474"), new Stroke(3.4) { Cap = LineCap.Round, Join = LineJoin.Round }, Colors.White.WithAlpha(0.8));
        recorder.Stroke(GeometryPath.Parse("M700 474V480H780V474"), new Stroke(1.4), Palette.Ink);
        Write("500 m", Fonts.GetSans(9.5, 550), Palette.Ink, 726, 465);

        void Write(string text, Font font, Color color, double left, double top) => _builder.Clear().Append(text, new TextStyle(font, color)).Build().Draw(recorder, new PointF64(left, top));
    }

    private static void DrawCard(PictureRecorder recorder, RectF64 bounds, double radius)
    {
        var card = new RoundedRectF64(bounds, radius);
        recorder.DrawShadow(card, new Shadow { Color = Palette.Ink.WithAlpha(0.18), Offset = new SizeF64(0, 6), Blur = 20 });
        recorder.DrawShadow(card, new Shadow { Color = Palette.Ink.WithAlpha(0.16), Offset = new SizeF64(0, 1), Blur = 3 });
        recorder.FillRoundedRect(card, Colors.White);
    }
}
