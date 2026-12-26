using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>The dashboard of a small power grid, on a dark ground: stacked areas, a gauge, a heat map, bars and a wind rose.</summary>
internal sealed class DashboardPage : Page
{
    private static readonly Color s_ground = Color.Parse("#0c1130");
    private static readonly Color s_card = Color.Parse("#151b3d");
    private static readonly Color s_grid = Color.Parse("#262d56");
    private static readonly Color s_text = Color.Parse("#eef0ff");
    private static readonly Color s_muted = Color.Parse("#98a0c8");

    // These four can be told apart by everybody, also on a dark ground
    private static readonly Color s_water = Color.Parse("#6f74f2");
    private static readonly Color s_wind = Color.Parse("#17a39f");
    private static readonly Color s_solar = Color.Parse("#c98a1a");
    private static readonly Color s_alert = Color.Parse("#e0607f");

    private readonly TextLayoutBuilder _builder = new(Fonts.Fallback);
    private readonly PictureRecorder _recorder = new();
    private readonly Picture _picture;

    public DashboardPage()
    {
        _recorder.FillRect(new RectF64(0, 0, Width, Height), new RadialGradient(new(620, -60), 620, [new(0, Color.Parse("#2a2f7a")), new(0.5, Color.Parse("#151a48")), new(1, s_ground)]));
        DrawHeader();
        DrawSources(CreateCard(20, 68, 524, 288));
        DrawBattery(CreateCard(536, 68, 780, 288));
        DrawLoad(CreateCard(20, 300, 282, 480));
        DrawDistricts(CreateCard(294, 300, 524, 480));
        DrawWind(CreateCard(536, 300, 780, 480));
        _picture = _recorder.Finish();
        _builder.Dispose();
    }

    public override Color Background => s_ground;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private RectF64 CreateCard(double left, double top, double right, double bottom)
    {
        var bounds = new RectF64(left, top, right, bottom);
        var card = new RoundedRectF64(bounds, 14);
        _recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.35), Offset = new SizeF64(0, 6), Blur = 18 });
        _recorder.FillRoundedRect(card, s_card);
        _recorder.StrokeRoundedRect(card.Deflate(0.5), new Stroke(1), new LinearGradient(bounds.TopLeft, bounds.BottomLeft, Colors.White.WithAlpha(0.1), Colors.White.WithAlpha(0.02)));
        return bounds;
    }

    private void DrawHeader()
    {
        // The sign: a flash in a circle
        _recorder.FillEllipse(RectF64.FromSize(20, 18, 34, 34), new LinearGradient(new(20, 18), new(54, 52), s_water, Palette.Pink));
        _recorder.Fill(GeometryPath.Parse("M13 2 5 14h6l-1 8 9-13h-6z"), Colors.White, Matrix3x2F64.CreateScale(0.95) * Matrix3x2F64.CreateTranslation(25.5, 23.5));
        Write("Lumen Grid", Fonts.GetDisplay(19, 650), s_text, 64, 15);
        Write("Thursday, 14 May", Fonts.GetSans(10.5), s_muted, 64, 37);

        // One of three is chosen
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(560, 22, 730, 48), 13), s_card);
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(562, 24, 618, 46), 11), s_water);
        Write("Day", Fonts.GetSans(11, 650), Colors.White, 590, 27.5, 0.5);
        Write("Week", Fonts.GetSans(11), s_muted, 646, 27.5, 0.5);
        Write("Month", Fonts.GetSans(11), s_muted, 701, 27.5, 0.5);
        _recorder.StrokeEllipse(RectF64.FromSize(747, 19, 32, 32), new Stroke(1.5), Palette.Amber);
        _recorder.FillEllipse(RectF64.FromSize(750, 22, 26, 26), new LinearGradient(new(750, 22), new(776, 48), Palette.Amber, Palette.Coral));
        Write("G", Fonts.GetDisplay(13, 650), Colors.White, 763, 26.5, 0.5);
    }

    /// <summary>Draws how much power each source gives over a day, one above the other.</summary>
    private void DrawSources(RectF64 card)
    {
        const int Count = 49;
        var plot = new RectF64(card.Left + 44, card.Top + 74, card.Right - 26, card.Bottom - 28);
        Write("Power by source", Fonts.GetSans(12.5, 650), s_text, card.Left + 18, card.Top + 13);

        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Bottom - i * plot.Height / 4;
            _recorder.FillRect(RectF64.FromSize(plot.Left, y, plot.Width, 1), s_grid);
            Write((i * 30).ToString(CultureInfo.InvariantCulture), Fonts.GetSans(9.5), s_muted, plot.Left - 8, y - 7, 1);
        }
        for (var hour = 0; hour <= 24; hour += 4)
        {
            Write($"{hour:00}:00", Fonts.GetSans(9.5), s_muted, plot.Left + plot.Width * hour / 24, plot.Bottom + 7, 0.5);
        }

        (string Name, Color Color, Func<double, double> Value)[] sources =
        [
            ("Water", s_water, static hour => 21 + 2.5 * Math.Sin(hour * 0.35)),
            ("Wind", s_wind, static hour => 27 + 9 * Math.Sin(hour * 0.42 + 2.6) + 3 * Math.Sin(hour * 1.3)),
            ("Solar", s_solar, static hour => 55 * Math.Exp(-Math.Pow((hour - 13) / 3.6, 2)) * (1 + 0.05 * Math.Sin(hour * 3.1))),
        ];
        const double Now = 13.5;
        Write(sources.Sum(source => source.Value(Now)).ToString("0.0 MW", CultureInfo.InvariantCulture), Fonts.GetSans(25, 650), s_text, card.Left + 18, card.Top + 30);
        Write("+8 % since yesterday", Fonts.GetSans(10.5), s_muted, card.Left + 148, card.Top + 45);

        var lower = new PointF64[Count];
        var upper = new PointF64[Count];
        var sums = new double[Count];
        for (var i = 0; i < Count; i++)
        {
            upper[i] = new(plot.Left + plot.Width * i / (Count - 1), plot.Bottom);
        }
        for (var source = 0; source < sources.Length; source++)
        {
            var (name, color, value) = sources[source];
            (lower, upper) = (upper, lower);
            for (var i = 0; i < Count; i++)
            {
                sums[i] += value(i / 2.0);
                upper[i] = new(lower[i].X, plot.Bottom - sums[i] / 120 * plot.Height);
            }

            // Over the values of this source, and back over the ones below it
            var area = new PathBuilder().MoveTo(upper[0]);
            AddCurve(area, upper);
            area.LineTo(lower[^1]);
            Array.Reverse(lower);
            AddCurve(area, lower);
            Array.Reverse(lower);
            _recorder.Fill(area.Close().Build(), new LinearGradient(new(0, plot.Top), new(0, plot.Bottom), color, color.WithAlpha(0.45)));

            // The gap between two areas has the color of the card, and the line below it the one of the source
            var line = new PathBuilder().MoveTo(upper[0]);
            AddCurve(line, upper);
            var edge = line.Build();
            _recorder.Stroke(edge, new Stroke(3.5), s_card);
            _recorder.Stroke(edge, new Stroke(1.5), Color.Lerp(color, Colors.White, 0.25), Matrix3x2F64.CreateTranslation(0, 1.6));

            var left = card.Right - 172 + source * 56;
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(left, card.Top + 19, 8, 8), 2.5), color);
            Write(name, Fonts.GetSans(10.5), s_muted, left + 12, card.Top + 15);
        }

        // What the mouse shows at 13:30
        var now = upper[(int)(Now * 2)];
        _recorder.StrokeLine(new(now.X, plot.Top), new(now.X, plot.Bottom), new Stroke(1) { Dashes = [3, 3] }, Colors.White.WithAlpha(0.6));
        var tip = new RoundedRectF64(RectF64.FromSize(now.X + 12, plot.Top - 2, 108, 68), 9);
        _recorder.DrawBackdrop(tip, new Backdrop { Blur = 14 });
        _recorder.FillRoundedRect(tip, Color.Parse("#0a0e2a").WithAlpha(0.72));
        _recorder.StrokeRoundedRect(tip.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.14));
        Write("13:30", Fonts.GetSans(10, 650), s_text, tip.Rect.Left + 10, tip.Rect.Top + 6);
        for (var source = 0; source < sources.Length; source++)
        {
            var y = tip.Rect.Top + 21 + (sources.Length - 1 - source) * 14;
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(tip.Rect.Left + 10, y + 4, 7, 7), 2), sources[source].Color);
            Write(sources[source].Name, Fonts.GetSans(10), s_muted, tip.Rect.Left + 22, y);
            Write(sources[source].Value(Now).ToString("0.0", CultureInfo.InvariantCulture), Fonts.GetSans(10, 600), s_text, tip.Rect.Right - 10, y, 1);
        }
        _recorder.FillEllipse(GetCircle(now, 6), s_card);
        _recorder.FillEllipse(GetCircle(now, 4), Colors.White);
    }

    private void DrawBattery(RectF64 card)
    {
        Write("Battery", Fonts.GetSans(12.5, 650), s_text, card.Left + 18, card.Top + 13);
        Write("Full at 15:10", Fonts.GetSans(10.5), s_muted, card.Right - 18, card.Top + 15, 1);

        // Three quarters of a turn, of which 78 % are full
        const double Start = 0.75 * Math.PI, Turn = 1.5 * Math.PI, Share = 0.78;
        PointF64 center = new(card.Center.X, card.Top + 114);
        var line = new Stroke(13) { Cap = LineCap.Round };
        var full = new PathBuilder().ArcAround(center, 62, Start, Turn * Share).Build();
        
        // The gradient begins a bit before the line, because its round end is there
        var paint = new SweepGradient(center, Start - 0.2, Start + Turn * Share, [new(0, Color.Parse("#0d6f7e")), new(1, Color.Parse("#2fe0c0"))]);
        _recorder.Stroke(new PathBuilder().ArcAround(center, 62, Start, Turn).Build(), line, s_grid);
        using (_recorder.Layer(new LayerOptions { Blur = 18, Opacity = 0.7 }))
        {
            _recorder.Stroke(full, line, paint);
        }
        _recorder.Stroke(full, line, paint);
        for (var i = 0; i <= 30; i++)
        {
            var (sin, cos) = Math.SinCos(Start + Turn * i / 30);
            var length = i % 5 == 0 ? 6 : 3;
            _recorder.StrokeLine(new(center.X + cos * 48, center.Y + sin * 48), new(center.X + cos * (48 - length), center.Y + sin * (48 - length)), new Stroke(1), s_muted.WithAlpha(0.7));
        }
        Write("78 %", Fonts.GetSans(25, 650), s_text, center.X, center.Y - 21, 0.5);
        Write("312 MWh", Fonts.GetSans(10.5), s_muted, center.X, center.Y + 12, 0.5);

        Write("Charging", Fonts.GetSans(10), s_muted, card.Left + 18, card.Bottom - 38);
        Write("+12.4 MW", Fonts.GetSans(12.5, 650), s_text, card.Left + 18, card.Bottom - 26);
        Write("Temperature", Fonts.GetSans(10), s_muted, card.Right - 18, card.Bottom - 38, 1);
        Write("24.8 °C", Fonts.GetSans(12.5, 650), s_text, card.Right - 18, card.Bottom - 26, 1);
    }

    /// <summary>Draws the load of each hour of a week: the brighter, the more.</summary>
    private void DrawLoad(RectF64 card)
    {
        Write("Load of the week", Fonts.GetSans(12.5, 650), s_text, card.Left + 18, card.Top + 13);
        string[] days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
        double left = card.Left + 46, top = card.Top + 40, width = (card.Right - 18 - left) / 24;
        for (var day = 0; day < days.Length; day++)
        {
            Write(days[day], Fonts.GetSans(9.5), s_muted, card.Left + 18, top + day * 15 - 0.5);
            for (var hour = 0; hour < 24; hour++)
            {
                var (morning, evening) = (Math.Exp(-Math.Pow((hour - 8.5) / 2.6, 2)), Math.Exp(-Math.Pow((hour - 19) / 3.2, 2)));
                var load = 0.08 + (day < 5 ? 0.62 * morning + 0.35 * Math.Exp(-Math.Pow((hour - 13) / 5, 2)) : 0.3 * Math.Exp(-Math.Pow((hour - 11) / 4, 2))) + 0.5 * evening + 0.06 * Math.Sin(day * 5 + hour * 2.3);
                var color = Color.Lerp(Color.Parse("#20285a"), Color.Parse("#b9bcff"), Math.Clamp(load, 0, 1), ColorInterpolation.Oklab);
                _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(left + hour * width, top + day * 15, width - 1.5, 13.5), 2), color);
            }
        }
        for (var hour = 0; hour < 24; hour += 6)
        {
            Write($"{hour:00}", Fonts.GetSans(9.5), s_muted, left + hour * width, top + 107);
        }

        // What the colors mean
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(card.Right - 92, card.Top + 18, card.Right - 42, card.Top + 25), 3.5),
            new LinearGradient(new(card.Right - 92, 0), new(card.Right - 42, 0), Color.Parse("#20285a"), Color.Parse("#b9bcff")));
        Write("low", Fonts.GetSans(9.5), s_muted, card.Right - 97, card.Top + 14.5, 1);
        Write("high", Fonts.GetSans(9.5), s_muted, card.Right - 18, card.Top + 14.5, 1);
    }

    private void DrawDistricts(RectF64 card)
    {
        Write("Use by district", Fonts.GetSans(12.5, 650), s_text, card.Left + 18, card.Top + 13);
        Write("MWh", Fonts.GetSans(10.5), s_muted, card.Right - 18, card.Top + 15, 1);
        (string Name, int Value)[] districts = [("Harbour", 412), ("Old Town", 356), ("University", 248), ("North Mill", 187), ("Gardens", 94)];
        for (var i = 0; i < districts.Length; i++)
        {
            var (name, value) = districts[i];
            var top = card.Top + 43 + i * 26;
            Write(name, Fonts.GetSans(10.5), s_muted, card.Left + 18, top - 1);

            // The beginning is square, because all bars start at the same line
            var bar = RectF64.FromSize(card.Left + 78, top, value * 0.25, 13);
            _recorder.FillRoundedRect(new RoundedRectF64(bar, topLeft: 0, topRight: 4, bottomRight: 4, bottomLeft: 0), s_water);
            Write(value.ToString(CultureInfo.InvariantCulture), Fonts.GetSans(10.5, 600), s_text, bar.Right + 6, top - 1);
        }
        _recorder.FillRect(RectF64.FromSize(card.Left + 77, card.Top + 38, 1, 128), s_grid);
    }

    /// <summary>Draws from where the wind blows, and how strong it is.</summary>
    private void DrawWind(RectF64 card)
    {
        const int Count = 16;
        Write("Wind", Fonts.GetSans(12.5, 650), s_text, card.Left + 18, card.Top + 13);
        PointF64 center = new(card.Left + 161, card.Top + 94);
        for (var i = 1; i <= 3; i++)
        {
            _recorder.StrokeEllipse(GetCircle(center, i * 21), new Stroke(1), s_grid);
        }
        Color[] colors = [Color.Parse("#0f5f6b"), s_wind, Color.Parse("#7fe6d3")];
        for (var i = 0; i < Count; i++)
        {
            var strength = 11 + 41 * Math.Pow(0.5 + 0.5 * Math.Cos((i - 11.5) * Math.Tau / Count), 2.2) + 6 * Math.Sin(i * 2.7);
            double inner = 5;
            for (var part = 0; part < colors.Length; part++)
            {
                var outer = inner + strength * (0.45 - part * 0.12);
                var angle = i * Math.Tau / Count - Math.PI / 2;
                const double Half = Math.PI / Count * 0.78;
                var sector = new PathBuilder().ArcAround(center, outer, angle - Half, 2 * Half).ArcAround(center, inner, angle + Half, -2 * Half).Close().Build();
                _recorder.Fill(sector, colors[part]);
                inner = outer + 1;
            }
        }
        Write("N", Fonts.GetSans(9.5, 650), s_text, center.X, center.Y - 78, 0.5);
        Write("E", Fonts.GetSans(9.5), s_muted, center.X + 74, center.Y - 7, 0.5);
        Write("S", Fonts.GetSans(9.5), s_muted, center.X, center.Y + 65, 0.5);
        Write("W", Fonts.GetSans(9.5), s_muted, center.X - 74, center.Y - 7, 0.5);

        string[] speeds = ["0–5 m/s", "5–10", "over 10"];
        for (var i = 0; i < speeds.Length; i++)
        {
            var top = card.Top + 46 + i * 17;
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(card.Left + 18, top + 3, 8, 8), 2.5), colors[i]);
            Write(speeds[i], Fonts.GetSans(10), s_muted, card.Left + 31, top);
        }

        // A warning has a sign and words, not only a color
        _recorder.Fill(GeometryPath.Parse("M6 0 12 11H0z"), s_alert, Matrix3x2F64.CreateTranslation(card.Left + 18, card.Bottom - 40));
        Write("Gusts", Fonts.GetSans(10.5, 650), s_text, card.Left + 34, card.Bottom - 42);
        Write("after 18:00", Fonts.GetSans(10), s_muted, card.Left + 18, card.Bottom - 27);
    }

    /// <summary>Adds a curve through points whose x changes evenly. The first one is where the path is already.</summary>
    private static void AddCurve(PathBuilder path, ReadOnlySpan<PointF64> points)
    {
        if (path.CurrentPoint != points[0])
        {
            path.LineTo(points[0]);
        }
        for (var i = 1; i < points.Length; i++)
        {
            var before = points[i - 1] - points[Math.Max(i - 2, 0)];
            var after = points[Math.Min(i + 1, points.Length - 1)] - points[i];
            var step = points[i] - points[i - 1];
            path.CubicTo(points[i - 1] + (before + step) * (1 / 6.0), points[i] - (step + after) * (1 / 6.0), points[i]);
        }
    }

    // The text begins at x, ends there with an alignment of 1, and has its middle there with 0.5
    private void Write(string text, Font font, Color color, double x, double top, double alignment = 0)
    {
        var layout = _builder.Clear().Append(text, new TextStyle(font, color)).Build();
        layout.Draw(_recorder, new PointF64(x - layout.Width * alignment, top));
    }
}
