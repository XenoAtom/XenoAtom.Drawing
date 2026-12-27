using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Flat pictures turned in perspective, sorted by depth and cut where they cross in a space.</summary>
internal sealed class PlanesPage : Page
{
    private static readonly PlaneOptions s_backHidden = new() { IsBackHidden = true };

    private readonly Picture _captions = Captions.Create("Planes in space", "Flat pictures in perspective, sorted by depth and cut where they cross",
        ("crossing cards and a glass ribbon in a `Space`", 252, 446),
        ("a cover carousel sorted by depth", 628, 246),
        ("`IsBackHidden`: front at 34° and back at 146°", 628, 446));

    private readonly Picture _weatherCard = CreateWeatherCard();
    private readonly Picture _chartCard = CreateChartCard();
    private readonly Picture _glassRibbon = CreateGlassRibbon();
    private readonly Picture[] _covers = CreateCovers();
    private readonly Picture _badgeFront = CreateBadgeFront();
    private readonly Picture _badgeBack = CreateBadgeBack();

    private readonly Matrix4x4F64 _weatherMatrix = Matrix4x4F64.CreateRotationY(double.DegreesToRadians(34))
        * Matrix4x4F64.CreateRotationX(double.DegreesToRadians(-6))
        * Matrix4x4F64.CreatePerspective(720)
        * Matrix4x4F64.CreateTranslation(234, 260, 0);

    private readonly Matrix4x4F64 _chartMatrix = Matrix4x4F64.CreateRotationY(double.DegreesToRadians(-34))
        * Matrix4x4F64.CreateRotationX(double.DegreesToRadians(6))
        * Matrix4x4F64.CreatePerspective(720)
        * Matrix4x4F64.CreateTranslation(270, 264, 0);

    private readonly Matrix4x4F64 _ribbonMatrix = Matrix4x4F64.CreateRotationX(double.DegreesToRadians(-22))
        * Matrix4x4F64.CreateRotationY(double.DegreesToRadians(18))
        * Matrix4x4F64.CreateRotationZ(double.DegreesToRadians(-10))
        * Matrix4x4F64.CreateTranslation(0, 8, 22)
        * Matrix4x4F64.CreatePerspective(720)
        * Matrix4x4F64.CreateTranslation(252, 264, 0);

    private readonly Matrix4x4F64[] _carouselMatrices = CreateCarouselMatrices();
    private readonly Matrix4x4F64 _frontLeft = CreateFlipMatrix(564, 34);
    private readonly Matrix4x4F64 _backLeft = CreateFlipMatrix(564, 34 + 180);
    private readonly Matrix4x4F64 _frontRight = CreateFlipMatrix(692, 146);
    private readonly Matrix4x4F64 _backRight = CreateFlipMatrix(692, 146 + 180);

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        DrawCard(recorder, new RectF64(32, 84, 472, 470));
        DrawCard(recorder, new RectF64(488, 84, 768, 270));
        DrawCard(recorder, new RectF64(488, 284, 768, 470));
        recorder.Draw(_captions);

        // 1. Left showcase: two opaque cards and a translucent glass ribbon crossing in a single 3D space.
        using (recorder.Clip(new RoundedRectF64(new RectF64(44, 96, 460, 434), 10)))
        {
            recorder.FillRect(new RectF64(44, 96, 460, 434), Color.Parse("#eef1fa"));
            using (recorder.Space())
            {
                using (recorder.Plane(_weatherMatrix))
                {
                    recorder.Draw(_weatherCard);
                }
                using (recorder.Plane(_chartMatrix))
                {
                    recorder.Draw(_chartCard);
                }
                using (recorder.Plane(_ribbonMatrix))
                {
                    recorder.Draw(_glassRibbon);
                }
            }
        }

        // 2. Top-right: five cover cards recorded in arbitrary order and sorted by depth in a Space.
        using (recorder.Clip(new RoundedRectF64(new RectF64(500, 96, 756, 238), 10)))
        {
            recorder.FillRect(new RectF64(500, 96, 756, 238), Palette.Night);
            using (recorder.Space())
            {
                for (var i = 0; i < _covers.Length; i++)
                {
                    using (recorder.Plane(_carouselMatrices[i]))
                    {
                        recorder.Draw(_covers[i]);
                    }
                }
            }
        }

        // 3. Bottom-right: two double-sided cards with IsBackHidden = true (one showing front, one flipped to back).
        using (recorder.Space())
        {
            using (recorder.Plane(_frontLeft, s_backHidden))
            {
                recorder.Draw(_badgeFront);
            }
            using (recorder.Plane(_backLeft, s_backHidden))
            {
                recorder.Draw(_badgeBack);
            }
            using (recorder.Plane(_frontRight, s_backHidden))
            {
                recorder.Draw(_badgeFront);
            }
            using (recorder.Plane(_backRight, s_backHidden))
            {
                recorder.Draw(_badgeBack);
            }
        }
    }

    private static Matrix4x4F64[] CreateCarouselMatrices()
    {
        // Recorded left-to-right (0..4) while depths peak in the middle so Space() sorts them cleanly back-to-front.
        double[] offsets = [-84, -48, 0, 48, 84];
        double[] angles = [50, 34, 0, -34, -50];
        double[] depths = [-95, -44, 20, -44, -95];
        var result = new Matrix4x4F64[offsets.Length];
        for (var i = 0; i < offsets.Length; i++)
        {
            result[i] = Matrix4x4F64.CreateRotationY(double.DegreesToRadians(angles[i]))
                * Matrix4x4F64.CreateTranslation(offsets[i], 0, depths[i])
                * Matrix4x4F64.CreatePerspective(460)
                * Matrix4x4F64.CreateTranslation(628, 168, 0);
        }
        return result;
    }

    private static Matrix4x4F64 CreateFlipMatrix(double centerX, double degreesY)
        => Matrix4x4F64.CreateRotationY(double.DegreesToRadians(degreesY))
            * Matrix4x4F64.CreateRotationX(double.DegreesToRadians(-8))
            * Matrix4x4F64.CreatePerspective(520)
            * Matrix4x4F64.CreateTranslation(centerX, 366, 0);

    private static Picture CreateWeatherCard()
    {
        var r = new PictureRecorder();
        var card = new RoundedRectF64(new RectF64(-108, -130, 108, 130), 16);
        using (r.Clip(card))
        {
            r.FillRect(card.Rect, Colors.White);
            var sky = new LinearGradient(new(-108, -130), new(108, 22),
                [new(0, Color.Parse("#3659e8")), new(0.55, Color.Parse("#6d77f5")), new(1, Color.Parse("#ffb472"))]);
            r.FillRect(new RectF64(-108, -130, 108, 24), sky);

            // Sun and alpine ridge silhouette
            r.FillEllipse(GetCircle(new(54, -84), 22), Color.Parse("#ffe699").WithAlpha(0.95));
            var backRidge = new PathBuilder()
                .MoveTo(new(-110, 26)).LineTo(new(-58, -42)).LineTo(new(-10, -8)).LineTo(new(42, -56)).LineTo(new(110, 14)).LineTo(new(110, 26)).Close().Build();
            r.Fill(backRidge, Color.Parse("#29346b").WithAlpha(0.75));
            var frontRidge = new PathBuilder()
                .MoveTo(new(-110, 26)).LineTo(new(-76, -12)).LineTo(new(-24, 12)).LineTo(new(18, -32)).LineTo(new(78, 8)).LineTo(new(110, -6)).LineTo(new(110, 26)).Close().Build();
            r.Fill(frontRidge, Color.Parse("#19214a"));

            using var pen = new TextPen(r);
            pen.Write("CHAMONIX", Fonts.GetSans(10, 650), Colors.White.WithAlpha(0.85), -90, -112);
            pen.Write("14°", Fonts.GetDisplay(38, 700), Colors.White, -90, -96);
            pen.Write("Clear ridge · 2 480 m", Fonts.GetSans(10.5, 500), Palette.Ink, -90, 42);
            pen.Write("Wind 12 km/h · UV 5", Fonts.GetSans(9.5), Palette.Muted, -90, 60);

            // Forecast chips at the bottom
            string[] days = ["FRI", "SAT", "SUN"];
            string[] temps = ["14°", "11°", "16°"];
            Color[] dots = [Palette.Amber, Palette.Sky, Palette.Coral];
            for (var i = 0; i < 3; i++)
            {
                var chip = new RoundedRectF64(RectF64.FromSize(-90 + i * 62, 84, 54, 32), 8);
                r.FillRoundedRect(chip, Palette.Paper);
                r.FillEllipse(GetCircle(new(-77 + i * 62, 100), 4), dots[i]);
                pen.Write(days[i], Fonts.GetSans(8, 600), Palette.Muted, -68 + i * 62, 89);
                pen.Write(temps[i], Fonts.GetSans(10, 700), Palette.Ink, -68 + i * 62, 100);
            }
        }
        r.StrokeRoundedRect(card, new Stroke(1.5), Palette.Line);
        return r.Finish();
    }

    private static Picture CreateChartCard()
    {
        var r = new PictureRecorder();
        var card = new RoundedRectF64(new RectF64(-108, -130, 108, 130), 16);
        using (r.Clip(card))
        {
            var bg = new LinearGradient(new(-108, -130), new(108, 130),
                [new(0, Color.Parse("#121a3d")), new(1, Color.Parse("#1a2b5e"))]);
            r.FillRect(card.Rect, bg);

            using var pen = new TextPen(r);
            pen.Write("TELEMETRY", Fonts.GetSans(10, 650), Palette.Sky, 90, -112, alignment: 1);
            pen.Write("98.4%", Fonts.GetDisplay(34, 700), Colors.White, 90, -94, alignment: 1);
            pen.Write("+4.2% this week", Fonts.GetSans(10, 600), Palette.Teal, 90, -48, alignment: 1);

            // Subtle grid lines
            for (var y = -16; y <= 84; y += 25)
            {
                r.StrokeLine(new(-90, y), new(90, y), new Stroke(1), Colors.White.WithAlpha(0.10));
            }

            // Bars and glowing trend polyline
            double[] heights = [36, 54, 42, 74, 62, 88, 96];
            var line = new PathBuilder();
            for (var i = 0; i < heights.Length; i++)
            {
                var x = -84 + i * 26;
                var h = heights[i];
                var bar = new RoundedRectF64(new RectF64(x, 86 - h, x + 16, 86), 4);
                r.FillRoundedRect(bar, i >= 5 ? Palette.Teal : Palette.Indigo.WithAlpha(0.85));
                var pt = new PointF64(x + 8, 86 - h - 8);
                if (i == 0) line.MoveTo(pt); else line.LineTo(pt);
            }
            r.Stroke(line.Build(), new Stroke(2.2) { Cap = LineCap.Round, Join = LineJoin.Round }, Palette.Amber);
            for (var i = 0; i < heights.Length; i++)
            {
                var x = -84 + i * 26;
                r.FillEllipse(GetCircle(new(x + 8, 86 - heights[i] - 8), 3.2), Palette.Amber);
            }
            pen.Write("GPU 1.1 ms · 0 B/frame", Fonts.GetMono(9.5), Colors.White.WithAlpha(0.75), 90, 99, alignment: 1);
        }
        r.StrokeRoundedRect(card, new Stroke(1.5), Colors.White.WithAlpha(0.22));
        return r.Finish();
    }

    private static Picture CreateGlassRibbon()
    {
        var r = new PictureRecorder();
        var pill = new RoundedRectF64(new RectF64(-136, -24, 136, 24), 24);
        var grad = new LinearGradient(new(-136, 0), new(136, 0),
            [new(0, Palette.Coral.WithAlpha(0.76)), new(0.5, Palette.Pink.WithAlpha(0.74)), new(1, Palette.Amber.WithAlpha(0.78))]);
        r.FillRoundedRect(pill, grad);
        r.StrokeRoundedRect(pill, new Stroke(1.5), Colors.White.WithAlpha(0.8));
        using var pen = new TextPen(r);
        pen.Write("INTERSECTING PLANES", Fonts.GetSans(11, 700), Colors.White, 0, -7, alignment: 0.5);
        return r.Finish();
    }

    private static Picture[] CreateCovers()
    {
        (Color Top, Color Bottom, Color Accent, string Label)[] specs =
        [
            (Color.Parse("#ff7c5c"), Color.Parse("#b8326a"), Palette.Amber, "SOL"),
            (Color.Parse("#2978f0"), Color.Parse("#162c6e"), Palette.Sky, "SEA"),
            (Color.Parse("#14b8a6"), Color.Parse("#0f3f5c"), Palette.Amber, "ALP"),
            (Color.Parse("#7c4dff"), Color.Parse("#2b1866"), Palette.Pink, "LUX"),
            (Color.Parse("#f59e0b"), Color.Parse("#9a3412"), Colors.White, "SUN"),
        ];
        var result = new Picture[specs.Length];
        for (var i = 0; i < specs.Length; i++)
        {
            var (top, bottom, accent, label) = specs[i];
            var r = new PictureRecorder();
            var rect = new RoundedRectF64(new RectF64(-38, -48, 38, 48), 9);
            using (r.Clip(rect))
            {
                r.FillRect(rect.Rect, new LinearGradient(new(-38, -48), new(38, 48), top, bottom));
                r.FillEllipse(GetCircle(new(0, -10), 22), accent.WithAlpha(0.85));
                r.FillEllipse(GetCircle(new(0, -10), 8), bottom);
                r.FillRect(new RectF64(-38, 20, 38, 48), Colors.Black.WithAlpha(0.28));
                using var pen = new TextPen(r);
                pen.Write(label, Fonts.GetDisplay(13, 700), Colors.White, 0, 26, alignment: 0.5);
            }
            r.StrokeRoundedRect(rect, new Stroke(1.2), Colors.White.WithAlpha(0.45));
            result[i] = r.Finish();
        }
        return result;
    }

    private static Picture CreateBadgeFront()
    {
        var r = new PictureRecorder();
        var card = new RoundedRectF64(new RectF64(-48, -60, 48, 60), 12);
        using (r.Clip(card))
        {
            r.FillRect(card.Rect, new LinearGradient(new(-48, -60), new(48, 60), Palette.Indigo, Palette.Sky));
            r.FillEllipse(GetCircle(new(0, -14), 20), Colors.White.WithAlpha(0.22));
            r.FillEllipse(GetCircle(new(0, -14), 10), Palette.Amber);
            using var pen = new TextPen(r);
            pen.Write("FRONT", Fonts.GetDisplay(13, 700), Colors.White, 0, 16, alignment: 0.5);
            pen.Write("34°", Fonts.GetMono(10), Colors.White.WithAlpha(0.85), 0, 34, alignment: 0.5);
        }
        r.StrokeRoundedRect(card, new Stroke(1.5), Colors.White.WithAlpha(0.6));
        return r.Finish();
    }

    private static Picture CreateBadgeBack()
    {
        var r = new PictureRecorder();
        var card = new RoundedRectF64(new RectF64(-48, -60, 48, 60), 12);
        using (r.Clip(card))
        {
            r.FillRect(card.Rect, new LinearGradient(new(-48, -60), new(48, 60), Palette.Coral, Palette.Pink));
            for (var d = -90; d <= 90; d += 14)
            {
                r.StrokeLine(new(d, -62), new(d + 60, 62), new Stroke(2), Colors.White.WithAlpha(0.16));
            }
            r.FillRoundedRect(new RoundedRectF64(new RectF64(-34, -22, 34, 24), 8), Palette.Night.WithAlpha(0.75));
            using var pen = new TextPen(r);
            pen.Write("BACK", Fonts.GetDisplay(13, 700), Colors.White, 0, -14, alignment: 0.5);
            pen.Write("146°", Fonts.GetMono(10), Palette.Amber, 0, 4, alignment: 0.5);
        }
        r.StrokeRoundedRect(card, new Stroke(1.5), Colors.White.WithAlpha(0.6));
        return r.Finish();
    }
}
