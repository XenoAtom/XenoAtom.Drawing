using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Colors that change along a line, from a center, and around a point.</summary>
internal sealed class GradientsPage : Page
{
    // The points of a gradient are in the space of the shape
    private readonly LinearGradient _sky = new(new(100, 104), new(100, 226), [new(0, Color.Parse("#2b1a63")), new(0.45, Color.Parse("#a8327f")), new(0.75, Color.Parse("#ff7a59")), new(1, Color.Parse("#ffc36b"))]);
    private readonly LinearGradient _sun = CreateSun();
    private readonly RadialGradient _corona = new(new(250, 165), 60, [new(0, Color.Parse("#fff9d6")), new(0.34, Color.Parse("#ffd23f")), new(0.4, Color.Parse("#ff8a2b")), new(0.62, Color.Parse("#b3261e").WithAlpha(0.75)), new(1, Color.Parse("#2a0f45").WithAlpha(0))]);
    private readonly RadialGradient _ball = new(new(382, 138), 3, new(400, 160), 52, [new(0, Colors.White), new(0.18, Color.Parse("#a9d8ff")), new(0.6, Palette.Sky), new(1, Color.Parse("#173a8f"))]);
    private readonly RadialGradient _shade = new(PointF64.Zero, 46, Palette.Ink.WithAlpha(0.45), Palette.Ink.WithAlpha(0));

    private readonly SweepGradient _wheel = new(new(550, 165), Palette.Hues);
    private readonly SweepGradient _umbrella;

    private readonly (RadialGradient Radial, LinearGradient Linear)[] _spreads = [CreateSpread(100, GradientSpread.Pad), CreateSpread(250, GradientSpread.Repeat), CreateSpread(400, GradientSpread.Reflect)];

    // A circle becomes an ellipse that is turned
    private readonly RadialGradient _galaxy = new(PointF64.Zero, 54, [new(0, Color.Parse("#fff6e0")), new(0.12, Color.Parse("#ffd9a8")), new(0.35, Color.Parse("#c86bd6").WithAlpha(0.8)), new(0.7, Color.Parse("#4b56d6").WithAlpha(0.4)), new(1, Color.Parse("#4b56d6").WithAlpha(0))])
    {
        Transform = Matrix3x2F64.CreateScale(1, 0.34) * Matrix3x2F64.CreateRotation(-0.55) * Matrix3x2F64.CreateTranslation(550, 365),
    };
    private readonly LinearGradient _fade = new(new(648, 0), new(752, 0), Palette.Indigo, Palette.Indigo.WithAlpha(0));

    private readonly Picture _captions = Captions.Create("Gradients", "Colors along a line, from a center or around a point. `Spread` says how they go on",
        ("`LinearGradient`", 100, 246), ("`RadialGradient`", 250, 246), ("between two circles", 400, 246), ("`SweepGradient`", 550, 246), ("two stops at one place", 700, 246),
        ("`Pad`, with a stop at 2", 100, 446), ("`Repeat`", 250, 446), ("`Reflect`", 400, 446), ("`Transform`", 550, 446), ("to transparent", 700, 446));

    public GradientsPage()
    {
        // Two stops at the same place make a hard edge
        Color[] colors = [Palette.Coral, Color.Parse("#fff3dc"), Palette.Teal, Color.Parse("#fff3dc")];

        // Its center is a bit beside the one of the circle. Else the edges go through the middle of pixels, and rounding decides which color these have
        _umbrella = new SweepGradient(new(700.125, 165), [.. from i in Enumerable.Range(0, 16) select new GradientStop((i + 1) / 2 / 8.0, colors[i / 2 % 4])]);
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 10; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 5 * 150, 84 + i / 5 * 200, 136, 186));
        }
        recorder.Draw(_captions);

        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(48, 104, 152, 226), 14), _sky);
        recorder.FillEllipse(GetCircle(new(100, 170), 36), _sun);

        recorder.FillEllipse(GetCircle(new(250, 165), 60), Color.Parse("#160d33"));
        recorder.FillEllipse(GetCircle(new(250, 165), 60), _corona);

        recorder.FillEllipse(GetCircle(PointF64.Zero, 46), _shade, Matrix3x2F64.CreateScale(1.05, 0.2) * Matrix3x2F64.CreateTranslation(406, 216));
        recorder.FillEllipse(GetCircle(new(400, 160), 52), _ball);

        recorder.StrokeEllipse(GetCircle(new(550, 165), 45), new Stroke(26), _wheel);
        recorder.StrokeEllipse(GetCircle(new(582, 133), 9), new Stroke(3), Colors.White);

        recorder.FillEllipse(GetCircle(new(700, 165), 58), _umbrella);
        recorder.FillEllipse(GetCircle(new(700, 165), 4), Palette.Ink);

        // The gradients only cover the inner third. The spread says what comes after it
        for (var i = 0; i < _spreads.Length; i++)
        {
            recorder.FillEllipse(GetCircle(new(100 + i * 150, 353), 50), _spreads[i].Radial);
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(50 + i * 150, 414, 100, 18), 5), _spreads[i].Linear);
        }

        recorder.FillEllipse(GetCircle(new(550, 365), 60), Color.Parse("#0b0d2c"));
        for (var i = 0; i < 26; i++)
        {
            var (sin, cos) = Math.SinCos(i * 2.4);
            recorder.FillEllipse(GetCircle(new(550 + cos * 11 * Math.Sqrt(i + 1), 365 + sin * 11 * Math.Sqrt(i + 1)), 0.5 + i % 3 * 0.25), Colors.White.WithAlpha(0.7));
        }
        recorder.FillEllipse(GetCircle(new(550, 365), 60), _galaxy);

        // The usual squares below something transparent
        var view = new RoundedRectF64(new RectF64(648, 309, 752, 421), 10);
        using (recorder.Clip(view))
        {
            for (var i = 0; i < 56; i++)
            {
                if ((i % 7 + i / 7) % 2 == 0)
                {
                    recorder.FillRect(RectF64.FromSize(648 + i % 7 * 15, 309 + i / 7 * 15, 15, 15), Color.Parse("#d5daea"));
                }
            }
        }
        recorder.FillRoundedRect(view, _fade);
    }

    // Bars that become thinner: each one ends with two stops at the same place
    private static LinearGradient CreateSun()
    {
        Color top = Color.Parse("#fff2a8"), bottom = Color.Parse("#ff4f8b");
        var stops = new List<GradientStop> { new(0, top) };
        for (var i = 0; i < 6; i++)
        {
            var (start, end) = (0.42 + i * 0.1, 0.42 + i * 0.1 + 0.018 + i * 0.009);
            var color = Color.Lerp(top, bottom, start);
            stops.AddRange([new(start, color), new(start, color.WithAlpha(0)), new(end, color.WithAlpha(0)), new(end, color)]);
        }
        stops.Add(new(1, bottom));
        return new LinearGradient(new(100, 134), new(100, 206), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(stops));
    }

    private static (RadialGradient, LinearGradient) CreateSpread(double center, GradientSpread spread)
    {
        GradientStop[] stops = spread switch
        {
            // Only here, the stops after the end can be seen
            GradientSpread.Pad => [new(0, Palette.Amber), new(1, Palette.Indigo), new(2, Palette.Pink)],

            // A color that changes from one pixel to the next one makes steps along a curve. So the end that repeats is a bit softer
            GradientSpread.Repeat => [new(0, Palette.Amber), new(0.95, Palette.Indigo), new(1, Palette.Amber)],
            _ => [new(0, Palette.Amber), new(1, Palette.Indigo)],
        };
        return (new RadialGradient(new(center, 353), 17, stops) { Spread = spread }, new LinearGradient(new(center - 17, 0), new(center + 17, 0), stops) { Spread = spread });
    }
}
