using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>What an application looks like: panels, a chart, a list and buttons. Its size is fixed here, because a layout is not a part of this library.</summary>
internal sealed class InterfacePage : Page
{
    private static readonly Color s_ink = Color.Parse("#1f2937");
    private static readonly Color s_muted = Color.Parse("#6b7280");
    private static readonly Color s_accent = Color.Parse("#5b5fef");
    private static readonly Color s_line = Color.Parse("#e5e7f0");
    private static readonly Shadow s_shadow = new() { Color = Color.Parse("#1f2a4d").WithAlpha(0.12f), Offset = new SizeF64(0, 3), Blur = 14 };

    // Icons of 24 × 24 units
    private static readonly GeometryPath[] s_icons =
    [
        GeometryPath.Parse("M4 11.5 12 4l8 7.5V20h-5.5v-5h-5v5H4z"),
        GeometryPath.Parse("M4 20V11h4v9zM10 20V4h4v16zM16 20v-6h4v6z"),
        GeometryPath.Parse("M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 20c0-4 3.6-6 8-6s8 2 8 6z"),
        GeometryPath.Parse("M4 5h16v11H9l-5 4z"),
    ];

    private readonly GeometryPath _curve;
    private readonly GeometryPath _area;
    private readonly PointF64 _last;
    private readonly LinearGradient _areaPaint = new(new(0, 208), new(0, 330), s_accent.WithAlpha(0.35f), s_accent.WithAlpha(0));
    private readonly LinearGradient _logo = new(new(20, 20), new(48, 48), Colors.MediumSlateBlue, Colors.DeepPink);
    private readonly ImagePattern _portrait = new(SampleImages.Landscape) { Transform = Matrix3x2F64.CreateScale(32 / 480.0) * Matrix3x2F64.CreateTranslation(728, 18) };
    private readonly Picture _texts;

    public InterfacePage()
    {
        // The chart: a smooth curve through the values of twelve months
        ReadOnlySpan<double> values = [32, 41, 38, 52, 49, 61, 58, 70, 66, 82, 78, 94];
        Span<PointF64> points = stackalloc PointF64[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            points[i] = new(222 + i * 27.5, 338 - values[i] * 1.35);
        }
        var path = new PathBuilder().MoveTo(points[0]);
        for (var i = 1; i < points.Length; i++)
        {
            var middle = (points[i - 1].X + points[i].X) / 2;
            path.CubicTo(new(middle, points[i - 1].Y), new(middle, points[i].Y), points[i]);
        }
        _curve = path.Build();
        _area = path.LineTo(new(points[^1].X, 338)).LineTo(new(points[0].X, 338)).Close().Build();
        _last = points[^1];
        _texts = CreateTexts();
    }

    public override Color Background { get; } = Color.Parse("#f4f5fa");

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        // The side bar
        recorder.FillRect(new RectF64(0, 0, 168, Height), Colors.White);
        recorder.FillRect(new RectF64(167, 0, 168, Height), s_line);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(20, 20, 48, 48), 8), _logo);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(12, 122, 156, 158), 8), s_accent.WithAlpha(0.12f));
        for (var i = 0; i < s_icons.Length; i++)
        {
            recorder.Fill(s_icons[i], i == 1 ? s_accent : s_muted, Matrix3x2F64.CreateScale(0.75) * Matrix3x2F64.CreateTranslation(22, 89 + i * 42));
        }

        // The field to search, and who is signed in
        var field = new RoundedRectF64(new RectF64(192, 18, 452, 50), 16);
        recorder.FillRoundedRect(field, Colors.White);
        recorder.StrokeRoundedRect(field, new Stroke(1), s_line);
        recorder.StrokeEllipse(new RectF64(205, 27, 216, 38), new Stroke(1.6), s_muted);
        recorder.StrokeLine(new(214.5, 36.5), new(219, 41), new Stroke(1.6) { Cap = LineCap.Round }, s_muted);
        recorder.FillEllipse(new RectF64(736, 18, 768, 50), _portrait);
        recorder.FillEllipse(new RectF64(759, 41, 769, 51), Color.Parse("#f4f5fa"));
        recorder.FillEllipse(new RectF64(761, 43, 767, 49), Colors.LimeGreen);

        // Three cards with a number, and a bar that shows it
        DrawCard(recorder, new RectF64(192, 68, 372, 152), 0.72, s_accent);
        DrawCard(recorder, new RectF64(390, 68, 570, 152), 0.48, Colors.LightSeaGreen);
        DrawCard(recorder, new RectF64(588, 68, 768, 152), 0.86, Colors.Orange);

        // The chart
        var chart = new RoundedRectF64(new RectF64(192, 170, 552, 368), 12);
        recorder.DrawShadow(chart, s_shadow);
        recorder.FillRoundedRect(chart, Colors.White);
        for (var i = 0; i < 4; i++)
        {
            recorder.FillRect(RectF64.FromSize(212, 236 + i * 34, 320, 1), s_line);
        }
        recorder.Fill(_area, _areaPaint);
        recorder.Stroke(_curve, new Stroke(2.5) { Cap = LineCap.Round, Join = LineJoin.Round }, s_accent);
        recorder.FillEllipse(RectF64.FromSize(_last.X - 6, _last.Y - 6, 12, 12), Colors.White);
        recorder.StrokeEllipse(RectF64.FromSize(_last.X - 5, _last.Y - 5, 10, 10), new Stroke(2.5), s_accent);

        // The list
        var list = new RoundedRectF64(new RectF64(570, 170, 768, 368), 12);
        recorder.DrawShadow(list, s_shadow);
        recorder.FillRoundedRect(list, Colors.White);
        for (var i = 0; i < 4; i++)
        {
            recorder.FillEllipse(RectF64.FromSize(586, 212 + i * 38, 26, 26), Color.FromOklch(0.75f, 0.13f, 40 + i * 80));
        }

        // The row at the bottom: a switch, a slider and two buttons
        var row = new RoundedRectF64(new RectF64(192, 386, 768, 476), 12);
        recorder.DrawShadow(row, s_shadow);
        recorder.FillRoundedRect(row, Colors.White);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(212, 432, 248, 452), 10), s_accent);
        recorder.FillEllipse(new RectF64(230, 434, 246, 450), Colors.White);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(340, 440, 520, 444), 2), s_line);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(340, 440, 458, 444), 2), s_accent);
        var thumb = new RoundedRectF64(new RectF64(449, 433, 467, 451), 9);
        recorder.DrawShadow(thumb, new Shadow { Color = Colors.Black.WithAlpha(0.3f), Offset = new SizeF64(0, 1), Blur = 4 });
        recorder.FillRoundedRect(thumb, Colors.White);
        recorder.StrokeRoundedRect(new RoundedRectF64(new RectF64(564.5, 414.5, 649.5, 447.5), 8), new Stroke(1), Color.Parse("#cbd0e0"));
        var button = new RoundedRectF64(new RectF64(662, 414, 748, 448), 8);
        recorder.DrawShadow(button, new Shadow { Color = s_accent.WithAlpha(0.45f), Offset = new SizeF64(0, 4), Blur = 10 });
        recorder.FillRoundedRect(button, s_accent);

        recorder.Draw(_texts);
    }

    private static void DrawCard(PictureRecorder recorder, RectF64 bounds, double share, Color color)
    {
        var card = new RoundedRectF64(bounds, 12);
        recorder.DrawShadow(card, s_shadow);
        recorder.FillRoundedRect(card, Colors.White);
        var bar = RectF64.FromSize(bounds.Left + 16, bounds.Bottom - 16, bounds.Width - 32, 4);
        recorder.FillRoundedRect(new RoundedRectF64(bar, 2), s_line);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(bar.Left, bar.Top, bar.Width * share, 4), 2), color);
    }

    private static Picture CreateTexts()
    {
        var recorder = new PictureRecorder();
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        TextStyle title = new(Fonts.GetSans(14, 650), s_ink), normal = new(Fonts.GetSans(12.5), s_ink), small = new(Fonts.GetSans(11), s_muted), number = new(Fonts.GetSans(24, 700), s_ink);
        TextStyle up = small with { Font = Fonts.GetSans(11, 700), Color = Colors.SeaGreen }, down = up with { Color = Colors.Crimson };

        Write("Demo Shop", title, 58, 24);
        string[] pages = ["Home", "Reports", "Customers", "Messages"];
        for (var i = 0; i < pages.Length; i++)
        {
            Write(pages[i], i == 1 ? normal with { Font = Fonts.GetSans(12.5, 700), Color = s_accent } : normal with { Color = s_muted }, 50, 90 + i * 42);
        }
        Write("Search for a report", normal with { Color = s_muted }, 228, 25);

        (string Name, string Value, string Change, TextStyle Style)[] cards = [("Revenue", "€ 94,200", "+12 %", up), ("New customers", "1,284", "+4 %", up), ("Open orders", "316", "-7 %", down)];
        for (var i = 0; i < cards.Length; i++)
        {
            var left = 208 + i * 198;
            Write(cards[i].Name, small, left, 76);
            Write(cards[i].Value, number, left, 92);
            Write(cards[i].Change, cards[i].Style, left + 148, 104, 1);
        }

        Write("Revenue in this year", title, 212, 182);
        Write("in thousands", small, 212, 202);
        string[] months = ["Jan", "Mar", "May", "Jul", "Sep", "Nov"];
        for (var i = 0; i < months.Length; i++)
        {
            Write(months[i], small, 222 + i * 55, 346, 0.5);
        }

        Write("Last orders", title, 586, 182);
        (string Name, string Text)[] orders = [("Ada", "12 lamps"), ("Grace", "3 chairs"), ("Alan", "1 table"), ("Katherine", "8 shelves")];
        for (var i = 0; i < orders.Length; i++)
        {
            Write(orders[i].Name, normal with { Font = Fonts.GetSans(12.5, 600) }, 622, 208 + i * 38);
            Write(orders[i].Text, small, 622, 224 + i * 38);
        }

        Write("Notifications", normal, 212, 404);
        Write("Goal for the next year", normal, 340, 404);
        Write("65 %", normal with { Font = Fonts.GetSans(12.5, 700) }, 520, 404, 1);
        Write("Cancel", normal with { Font = Fonts.GetSans(12.5, 600) }, 607, 422, 0.5);
        Write("Save", normal with { Font = Fonts.GetSans(12.5, 600), Color = Colors.White }, 705, 422, 0.5);
        return recorder.Finish();

        // The text begins at the place, ends there with an alignment of 1, and has its middle there with 0.5
        void Write(string text, TextStyle style, double x, double top, double alignment = 0)
        {
            var layout = builder.Clear().Append(text, style).Build();
            layout.Draw(recorder, new PointF64(x - layout.Width * alignment, top));
        }
    }
}
