using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Three screens of a phone, with what an interface is made of: buttons, switches, sliders, rings, a calendar, lists and charts.</summary>
internal sealed class InterfacePage : Page
{
    private const double PhoneWidth = 206;
    private const double PhoneHeight = 432;

    private static readonly Color s_ink = Palette.Ink;
    private static readonly Color s_muted = Color.Parse("#7a82a0");
    private static readonly Color s_soft = Color.Parse("#f1f3fa");

    // Icons of 24 × 24 units
    private static readonly GeometryPath s_home = GeometryPath.Parse("M3 11.5 12 4l9 7.5V20a1 1 0 0 1-1 1h-5.5v-6h-5v6H4a1 1 0 0 1-1-1z");
    private static readonly GeometryPath s_chart = GeometryPath.Parse("M4 20V11h4v9zM10 20V4h4v16zM16 20v-6h4v6z");
    private static readonly GeometryPath s_bell = GeometryPath.Parse("M12 2.5a6 6 0 0 0-6 6V14l-2 3.5h16L18 14V8.5a6 6 0 0 0-6-6zM9.5 19a2.5 2.5 0 0 0 5 0z");
    private static readonly GeometryPath s_person = GeometryPath.Parse("M12 12a4.5 4.5 0 1 0 0-9 4.5 4.5 0 0 0 0 9zM3.5 21c0-4.5 4-6.5 8.5-6.5s8.5 2 8.5 6.5z");
    private static readonly GeometryPath s_lamp = GeometryPath.Parse("M12 2a7 7 0 0 0-4 12.7V17h8v-2.3A7 7 0 0 0 12 2zM8.5 18.5h7V20h-7zM10 21h4v1h-4z");
    private static readonly GeometryPath s_note = GeometryPath.Parse("M8 5.5v11a3.2 3.2 0 1 0 2 3V9l9-2v7.5a3.2 3.2 0 1 0 2 3V3z");
    private static readonly GeometryPath s_drop = GeometryPath.Parse("M12 2C8 8 5.5 11.5 5.5 15a6.5 6.5 0 0 0 13 0C18.5 11.5 16 8 12 2z");
    private static readonly GeometryPath s_lock = GeometryPath.Parse("M6 10V8a6 6 0 0 1 12 0v2h1a1 1 0 0 1 1 1v9a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1v-9a1 1 0 0 1 1-1zM8.5 10h7V8a3.5 3.5 0 0 0-7 0z");

    private readonly PictureRecorder _recorder = new();
    private readonly TextPen _pen;
    private readonly Picture _picture;

    public InterfacePage()
    {
        _pen = new TextPen(_recorder);
        _recorder.FillRect(new RectF64(0, 0, Width, Height), new LinearGradient(new(0, 0), new(Width, Height), [new(0, Color.Parse("#c9c4ff")), new(0.5, Color.Parse("#ffd3e4")), new(1, Color.Parse("#ffe3b8"))]));
        foreach (var (x, y, radius, color) in (ReadOnlySpan<(double, double, double, string)>)[(120, 420, 260, "#8f8bff"), (430, 60, 240, "#ff9dc0"), (760, 380, 260, "#ffb86b")])
        {
            _recorder.FillEllipse(GetCircle(new(x, y), radius), Scenery.CreateGlow(new(x, y), radius, Color.Parse(color).WithAlpha(0.8)));
        }

        DrawHome(CreatePhone(52, 34, "20:15", Palette.Night, Colors.White));
        DrawTraining(CreatePhone(297, 34, "18:02", Colors.White, s_ink));
        DrawCalendar(CreatePhone(542, 34, "8:47", Colors.White, s_ink));
        _picture = _recorder.Finish();
        _pen.Dispose();
    }

    public override Color Background { get; } = Color.Parse("#ffd3e4");

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    /// <summary>Draws a phone with an empty screen, and gets the place of the screen.</summary>
    private RectF64 CreatePhone(double left, double top, string time, Color ground, Color ink)
    {
        var body = new RoundedRectF64(RectF64.FromSize(left, top, PhoneWidth, PhoneHeight), 32);
        _recorder.DrawShadow(body, new Shadow { Color = Color.Parse("#4a2a6b").WithAlpha(0.45), Offset = new SizeF64(0, 22), Blur = 44, Spread = -4 });
        _recorder.DrawShadow(body, new Shadow { Color = Color.Parse("#4a2a6b").WithAlpha(0.3), Offset = new SizeF64(0, 2), Blur = 6 });
        _recorder.FillRoundedRect(body, Color.Parse("#0b0d1f"));
        _recorder.StrokeRoundedRect(body.Deflate(0.75), new Stroke(1.5), new LinearGradient(body.Rect.TopLeft, body.Rect.BottomRight, Color.Parse("#7d84a8"), Color.Parse("#2b3052")));
        var screen = body.Deflate(6);
        _recorder.FillRoundedRect(screen, ground);

        // The time, the camera, and how full the battery is
        var (x, y) = (screen.Rect.Left, screen.Rect.Top);
        _recorder.FillEllipse(GetCircle(new(screen.Rect.Center.X, y + 15), 5.5), Color.Parse("#0b0d1f"));
        _recorder.FillEllipse(GetCircle(new(screen.Rect.Center.X, y + 15), 2), Color.Parse("#2b3a78"));
        _pen.Write(time, Fonts.GetSans(10.5, 700), ink, x + 24, y + 8.5);
        _recorder.StrokeRoundedRect(new RoundedRectF64(RectF64.FromSize(x + 154, y + 11, 18, 9), 2.8), new Stroke(1), ink.WithAlpha(0.6));
        _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x + 156, y + 13, 11, 5), 1.2), ink);
        for (var i = 0; i < 4; i++)
        {
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x + 135 + i * 4, y + 17.5 - i * 2, 2.8, 2.5 + i * 2), 0.8), ink);
        }
        _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(screen.Rect.Center.X - 32, screen.Rect.Bottom - 8, 64, 3), 1.5), ink.WithAlpha(0.8));
        return screen.Rect;
    }

    /// <summary>Draws the lights and the warmth of a home.</summary>
    private void DrawHome(RectF64 screen)
    {
        var (left, top) = (screen.Left + 14, screen.Top);
        _pen.Write("Good evening", Fonts.GetSans(10.5), Colors.White.WithAlpha(0.65), left, top + 34);
        _pen.Write("Living room", Fonts.GetDisplay(19, 650), Colors.White, left, top + 47);
        _recorder.FillEllipse(GetCircle(new(screen.Right - 28, top + 54), 13), new ImagePattern(SampleImages.Balloons) { Transform = Matrix3x2F64.CreateScale(0.1) * Matrix3x2F64.CreateTranslation(screen.Right - 46, top + 32) });

        // The thermostat
        const double Start = 0.75 * Math.PI, Turn = 1.5 * Math.PI, Share = 0.62;
        PointF64 center = new(screen.Center.X, top + 148);
        var ring = new Stroke(11) { Cap = LineCap.Round };
        _recorder.FillEllipse(GetCircle(center, 74), Scenery.CreateGlow(center, 74, Palette.Coral.WithAlpha(0.55)));
        _recorder.Stroke(new PathBuilder().ArcAround(center, 58, Start, Turn).Build(), ring, Color.Parse("#252c5a"));
        _recorder.Stroke(new PathBuilder().ArcAround(center, 58, Start, Turn * Share).Build(), ring, new SweepGradient(center, Start - 0.2, Start + Turn * Share, [new(0, Palette.Sky), new(0.5, Palette.Pink), new(1, Palette.Amber)]));
        var (sin, cos) = Math.SinCos(Start + Turn * Share);
        var knob = new RoundedRectF64(GetCircle(new(center.X + cos * 58, center.Y + sin * 58), 9), 9);
        _recorder.DrawShadow(knob, new Shadow { Color = Colors.Black.WithAlpha(0.5), Offset = new SizeF64(0, 2), Blur = 6 });
        _recorder.FillRoundedRect(knob, Colors.White);
        _pen.Write("21.5°", Fonts.GetDisplay(33, 600), Colors.White, center.X + 3, center.Y - 25, 0.5);
        _pen.Write("Heating", Fonts.GetSans(10.5), Colors.White.WithAlpha(0.65), center.X, center.Y + 14, 0.5);

        // What can be turned on and off
        (string Name, string State, GeometryPath Icon, Color Color, bool IsOn)[] things = [("Lamps", "4 on", s_lamp, Palette.Amber, true), ("Music", "Kitchen", s_note, Palette.Pink, true), ("Garden", "Off", s_drop, Palette.Sky, false), ("Door", "Locked", s_lock, Palette.Teal, true)];
        for (var i = 0; i < things.Length; i++)
        {
            var (name, state, icon, color, isOn) = things[i];
            var tile = new RoundedRectF64(RectF64.FromSize(left + i % 2 * 86, top + 224 + i / 2 * 72, 80, 65), 13);
            _recorder.FillRoundedRect(tile, isOn ? Color.Parse("#262e63") : Color.Parse("#171d45"));
            _recorder.Fill(icon, isOn ? color : Color.Parse("#7f88b8"), Matrix3x2F64.CreateScale(0.78) * Matrix3x2F64.CreateTranslation(tile.Rect.Left + 8, tile.Rect.Top + 8));
            DrawSwitch(new PointF64(tile.Rect.Right - 34, tile.Rect.Top + 10), isOn, color);
            _pen.Write(name, Fonts.GetSans(11, 650), Colors.White, tile.Rect.Left + 10, tile.Rect.Top + 31);
            _pen.Write(state, Fonts.GetSans(9.5), Color.Parse("#a9b1da"), tile.Rect.Left + 10, tile.Rect.Top + 46);
        }
        DrawBar(screen, 0, Palette.Amber, Color.Parse("#7f88b8"), Color.Parse("#171d45"));
    }

    private void DrawSwitch(PointF64 place, bool isOn, Color color)
    {
        _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(place.X, place.Y, 25, 14), 7), isOn ? color : Color.Parse("#3d4680"));
        var knob = new RoundedRectF64(RectF64.FromSize(place.X + (isOn ? 12.5 : 1.5), place.Y + 1.5, 11, 11), 5.5);
        _recorder.DrawShadow(knob, new Shadow { Color = Colors.Black.WithAlpha(0.35), Offset = new SizeF64(0, 1), Blur = 3 });
        _recorder.FillRoundedRect(knob, Colors.White);
    }

    /// <summary>Draws what somebody has done on a day, and in the week.</summary>
    private void DrawTraining(RectF64 screen)
    {
        var (left, top) = (screen.Left + 14, screen.Top);
        _pen.Write("Today", Fonts.GetDisplay(23, 700), s_ink, left, top + 35);
        _pen.Write("Tuesday, 6 June", Fonts.GetSans(10.5), s_muted, left, top + 64);

        // The colors begin at the top, a bit before the ring, because its round end is there
        const double Start = -Math.PI / 2 - 0.35;
        PointF64 center = new(left + 54, top + 143);
        (string Name, string Value, double Share, Color From, Color To)[] rings = [("Move", "486 kcal", 0.82, Color.Parse("#ff4f7b"), Color.Parse("#ff9a5c")), ("Train", "38 min", 0.64, Color.Parse("#12b5a0"), Color.Parse("#8be04e")), ("Stand", "9 h", 0.75, Color.Parse("#3d7bff"), Color.Parse("#4fd6ff"))];
        for (var i = 0; i < rings.Length; i++)
        {
            var (name, value, share, from, to) = rings[i];
            var radius = 48 - i * 14.0;
            _recorder.StrokeEllipse(GetCircle(center, radius), new Stroke(11), from.WithAlpha(0.15));
            _recorder.Stroke(new PathBuilder().ArcAround(center, radius, -Math.PI / 2, share * Math.Tau).Build(), new Stroke(11) { Cap = LineCap.Round },
                new SweepGradient(center, Start, Start + Math.Tau, [new(0, from), new(share, to), new(0.96, to), new(1, from)]) { Spread = GradientSpread.Repeat });
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(left + 116, top + 104 + i * 30, 3, 23), 1.5), from);
            _pen.Write(name, Fonts.GetSans(9.5), s_muted, left + 125, top + 101 + i * 30);
            _pen.Write(value, Fonts.GetSans(11.5, 700), s_ink, left + 125, top + 112.5 + i * 30);
        }

        // The steps of a week
        var card = new RoundedRectF64(new RectF64(left, top + 212, screen.Right - 14, top + 307), 13);
        _recorder.FillRoundedRect(card, s_soft);
        _pen.Write("Steps", Fonts.GetSans(11, 650), s_ink, left + 11, top + 219);
        _pen.Write("8,214", Fonts.GetSans(11, 650), Palette.Indigo, card.Rect.Right - 11, top + 219, 1);
        ReadOnlySpan<double> steps = [0.55, 0.8, 0.42, 0.95, 0.66, 0.3, 0.74];
        for (var i = 0; i < steps.Length; i++)
        {
            var x = left + 13 + i * 21.3;
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x, top + 288 - 46 * steps[i], 13, 46 * steps[i]), 4), i == 6 ? new LinearGradient(new(0, top + 242), new(0, top + 288), Palette.Pink, Palette.Indigo) : Color.Parse("#c9cef0"));
            _pen.Write("WTFSSMT"[i].ToString(), Fonts.GetSans(9, i == 6 ? 700 : 400), i == 6 ? s_ink : s_muted, x + 6.5, top + 290, 0.5);
        }

        var button = new RoundedRectF64(new RectF64(left, top + 318, screen.Right - 14, top + 356), 13);
        _recorder.DrawShadow(button, new Shadow { Color = Palette.Indigo.WithAlpha(0.5), Offset = new SizeF64(0, 6), Blur = 16, Spread = -2 });
        _recorder.FillRoundedRect(button, new LinearGradient(button.Rect.TopLeft, button.Rect.BottomRight, Color.Parse("#7a7dff"), Palette.Indigo));
        _recorder.Fill(GeometryPath.Parse("M-4-6 7 0-4 6Z"), Colors.White, Matrix3x2F64.CreateTranslation(screen.Center.X - 45, top + 337));
        _pen.Write("Start training", Fonts.GetSans(12.5, 650), Colors.White, screen.Center.X + 8, top + 328, 0.5);
        DrawBar(screen, 1, Palette.Indigo, Color.Parse("#b6bcd4"), Colors.White);
    }

    /// <summary>Draws a month, and what happens on a day of it.</summary>
    private void DrawCalendar(RectF64 screen)
    {
        var (left, top) = (screen.Left + 14, screen.Top);
        _pen.Write("June", Fonts.GetDisplay(23, 700), s_ink, left, top + 35);
        var arrow = new Stroke(1.8) { Cap = LineCap.Round, Join = LineJoin.Round };
        _recorder.Stroke(GeometryPath.Parse("M3-5-2 0 3 5"), arrow, s_muted, Matrix3x2F64.CreateTranslation(screen.Right - 44, top + 51));
        _recorder.Stroke(GeometryPath.Parse("M-3-5 2 0-3 5"), arrow, s_ink, Matrix3x2F64.CreateTranslation(screen.Right - 22, top + 51));

        // The first day of this month is a Thursday. Three days are a journey
        const double Step = 24;
        for (var i = 0; i < 7; i++)
        {
            _pen.Write("MTWTFSS"[i].ToString(), Fonts.GetSans(9.5, 600), s_muted, left + 11 + i * Step, top + 72, 0.5);
        }
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(left + 11 + 3 * Step - 11, top + 131, left + 11 + 5 * Step + 11, top + 153), 11), Palette.Teal.WithAlpha(0.2));
        for (var day = 1; day <= 30; day++)
        {
            var (column, row) = ((day + 2) % 7, (day + 2) / 7);
            PointF64 center = new(left + 11 + column * Step, top + 98 + row * 22);
            var isToday = day == 6;
            if (isToday)
            {
                _recorder.FillEllipse(GetCircle(center, 11), Palette.Coral);
            }
            _pen.Write(day.ToString(CultureInfo.InvariantCulture), Fonts.GetSans(10.5, isToday ? 700 : 500), isToday ? Colors.White : column >= 5 ? s_muted : s_ink, center.X, center.Y - 7.5, 0.5);
            if (day is 2 or 13 or 21 or 28)
            {
                _recorder.FillEllipse(GetCircle(new(center.X, center.Y + 9), 1.6), day == 21 ? Palette.Amber : Palette.Indigo);
            }
        }

        (string Time, string Name, string Place, Color Color)[] events = [("9:30", "Breakfast with Mia", "Café Meridian", Palette.Amber), ("14:00", "Boat to the island", "Lighthouse Pier", Palette.Teal), ("19:15", "Concert", "Aster Theatre", Palette.Pink)];
        for (var i = 0; i < events.Length; i++)
        {
            var (time, name, place, color) = events[i];
            var row = new RoundedRectF64(new RectF64(left, top + 216 + i * 43, screen.Right - 14, top + 254 + i * 43), 10);
            _recorder.FillRoundedRect(row, color.WithAlpha(0.14));
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(left + 6, row.Rect.Top + 7, 3, 24), 1.5), color);
            _pen.Write(name, Fonts.GetSans(10.5, 650), s_ink, left + 16, row.Rect.Top + 4);
            _pen.Write(place, Fonts.GetSans(9.5), s_muted, left + 16, row.Rect.Top + 19);
            _pen.Write(time, Fonts.GetSans(9.5, 600), s_ink, row.Rect.Right - 8, row.Rect.Top + 5, 1);
        }
        DrawBar(screen, 2, Palette.Coral, Color.Parse("#b6bcd4"), Colors.White);

        // The button to add something lies above all
        var add = new RoundedRectF64(GetCircle(new(screen.Right - 32, top + 350), 18), 18);
        _recorder.DrawShadow(add, new Shadow { Color = Palette.Coral.WithAlpha(0.6), Offset = new SizeF64(0, 6), Blur = 16 });
        _recorder.FillRoundedRect(add, Palette.Coral);
        _recorder.Stroke(GeometryPath.Parse("M-6 0H6M0-6V6"), new Stroke(2.4) { Cap = LineCap.Round }, Colors.White, Matrix3x2F64.CreateTranslation(screen.Right - 32, top + 350));
    }

    /// <summary>Draws the icons at the bottom of a screen.</summary>
    private void DrawBar(RectF64 screen, int chosen, Color color, Color other, Color ground)
    {
        var bar = new RoundedRectF64(new RectF64(screen.Left + 10, screen.Bottom - 48, screen.Right - 10, screen.Bottom - 14), 17);
        _recorder.DrawShadow(bar, new Shadow { Color = s_ink.WithAlpha(0.16), Offset = new SizeF64(0, 3), Blur = 12 });
        _recorder.FillRoundedRect(bar, ground);
        GeometryPath[] icons = [s_home, s_chart, s_bell, s_person];
        for (var i = 0; i < icons.Length; i++)
        {
            var x = bar.Rect.Left + 26 + i * 40.7;
            _recorder.Fill(icons[i], i == chosen ? color : other, Matrix3x2F64.CreateScale(0.7) * Matrix3x2F64.CreateTranslation(x - 8.4, bar.Rect.Top + 7.5));
            if (i == chosen)
            {
                _recorder.FillEllipse(GetCircle(new(x, bar.Rect.Bottom - 5), 1.6), color);
            }
        }
    }
}
