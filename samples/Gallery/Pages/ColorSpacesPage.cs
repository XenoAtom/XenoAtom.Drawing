using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Gradients in all color spaces, around the hue in both directions, and other ways from one color to the next.</summary>
internal sealed class ColorSpacesPage : Page
{
    private readonly SweepGradient _radar = new(new(494, 366), -Math.PI / 3 - Math.Tau, -Math.PI / 3, [new(0.55, Palette.Teal.WithAlpha(0)), new(1, Palette.Teal.WithAlpha(0.9))]);
    private readonly Picture _picture;

    public ColorSpacesPage()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 538, 270));
        DrawCard(recorder, new RectF64(554, 84, 768, 270));
        for (var i = 0; i < 4; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i * 188, 284, 172, 186));
        }
        recorder.Draw(Captions.Create("Color spaces", "`Interpolation` chooses the space of the mix, `Gamut` the colors that a screen can show",
            ("Between the same red and the same blue, in each `ColorSpace`", 285, 246), ("`HueDirection`, from the dot", 661, 246),
            ("`MiddleOffset` 0.2, 0.5, 0.8", 118, 446), ("`IsAlphaSeparate` or not", 306, 446), ("a sweep from any angle", 494, 446), ("`FitTo` and `Gamut`", 682, 446)));

        using (var pen = new TextPen(recorder))
        {
            DrawSpaces(recorder, pen);
            DrawDirections(recorder, pen);
        }
        DrawMiddles(recorder);
        DrawTransparent(recorder);
        DrawStrongColors(recorder);
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_picture);

        // A radar. Its beam is where the sweep ends
        var center = _radar.Center;
        recorder.FillEllipse(GetCircle(center, 68), Color.Parse("#0b2230"));
        recorder.FillEllipse(GetCircle(center, 68), _radar);
        for (var i = 1; i <= 3; i++)
        {
            recorder.StrokeEllipse(GetCircle(center, i * 22), new Stroke(0.75), Palette.Teal.WithAlpha(0.5));
        }
        ReadOnlySpan<(double Angle, double Distance)> ships = [(-1.5, 50), (-2.2, 30), (-2.9, 57), (-3.5, 40)];
        for (var i = 0; i < ships.Length; i++)
        {
            var (sin, cos) = Math.SinCos(ships[i].Angle);
            recorder.FillEllipse(GetCircle(center + new SizeF64(cos, sin) * ships[i].Distance, 3), Color.Parse("#d8fff4").WithAlpha(1 - i * 0.22));
        }
    }

    private static void DrawSpaces(PictureRecorder recorder, TextPen pen)
    {
        var spaces = Enum.GetValues<ColorSpace>();
        for (var i = 0; i < spaces.Length; i++)
        {
            var bar = RectF64.FromSize(124 + i / 6 * 246, 97 + i % 6 * 24.5, 150, 17);
            pen.Write(spaces[i].ToString(), Fonts.GetMono(10), Palette.Ink, bar.Left - 78, bar.Top + 1.5);
            recorder.FillRoundedRect(new RoundedRectF64(bar, 5), new LinearGradient(bar.TopLeft, bar.TopRight, Color.Parse("#ff3d2e"), Color.Parse("#2f6bff")) { Interpolation = spaces[i] });
        }
    }

    private static void DrawDirections(PictureRecorder recorder, TextPen pen)
    {
        // On the ring, a hue is at its angle. Each pair needs its direction to look as it does
        (HueDirection Direction, double From, double To, double Sweep)[] ways =
            [(HueDirection.Shorter, 30, 150, 120), (HueDirection.Longer, 30, 150, -240), (HueDirection.Increasing, 200, 110, 270), (HueDirection.Decreasing, 200, 110, -90)];
        for (var i = 0; i < ways.Length; i++)
        {
            var (direction, from, to, sweep) = ways[i];
            var center = new PointF64(611 + i % 2 * 100, 131 + i / 2 * 76);
            recorder.StrokeEllipse(GetCircle(center, 31), new Stroke(2), Palette.Line);

            // A sweep to a smaller angle turns the other way
            var (start, end) = (from * Math.Tau / 360, (from + sweep) * Math.Tau / 360);
            var way = new SweepGradient(center, start, end, [new(0, Color.FromOklch(0.75, 0.125, from)), new(1, Color.FromOklch(0.75, 0.125, to))]) { Interpolation = ColorSpace.Oklch, HueDirection = direction };
            recorder.Stroke(new PathBuilder().ArcAround(center, 31, start, end - start).Build(), new Stroke(8), way);
            var (sin, cos) = Math.SinCos(start);
            recorder.FillEllipse(GetCircle(center + new SizeF64(cos, sin) * 31, 5.5), Color.FromOklch(0.75, 0.125, from));
            recorder.StrokeEllipse(GetCircle(center + new SizeF64(cos, sin) * 31, 5.5), new Stroke(1.5), Colors.White);
            pen.Write(direction.ToString(), Fonts.GetMono(7.5), Palette.Ink, center.X, center.Y - 5.5, 0.5);
        }
    }

    // The mark is where both colors have the same share
    private static void DrawMiddles(PictureRecorder recorder)
    {
        for (var i = 0; i < 3; i++)
        {
            var middle = 0.2 + i * 0.3;
            var bar = RectF64.FromSize(46, 300 + i * 46, 144, 28);
            recorder.FillRoundedRect(new RoundedRectF64(bar, 6), new LinearGradient(bar.TopLeft, bar.TopRight, [new(0, Palette.Indigo) { MiddleOffset = middle }, new(1, Palette.Amber)]));
            var mark = new PointF64(bar.Left + bar.Width * middle, bar.Bottom + 2);
            recorder.Fill(new PathBuilder().AddPolygon(mark, new(mark.X + 4, mark.Y + 6), new(mark.X - 4, mark.Y + 6)).Build(), Palette.Ink);
        }
    }

    private static void DrawTransparent(PictureRecorder recorder)
    {
        for (var i = 0; i < 2; i++)
        {
            var view = new RoundedRectF64(RectF64.FromSize(234, 300 + i * 70, 144, 62), 8);
            using (recorder.Clip(view))
            {
                recorder.FillRect(view.Rect, Colors.White);
                for (var j = 0; j < 72; j++)
                {
                    if ((j / 12 + j) % 2 == 0)
                    {
                        recorder.FillRect(RectF64.FromSize(view.Rect.Left + j % 12 * 12, view.Rect.Top + j / 12 * 12, 12, 12), Color.Parse("#dfe3f0"));
                    }
                }
            }
            recorder.FillRoundedRect(view, new LinearGradient(view.Rect.TopLeft, view.Rect.TopRight, Color.Parse("#ff3d2e"), Color.Parse("#2f6bff").WithAlpha(0))
            {
                Interpolation = ColorSpace.EncodedSrgb,
                IsAlphaSeparate = i == 0,
            });
        }
    }

    // In each pair the upper row clips the channels and the lower one fits the color.
    private static void DrawStrongColors(PictureRecorder recorder)
    {
        (double Lightness, double Hue)[] rows = [(0.7, 45), (0.75, 150)];
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < 9; j++)
            {
                var color = Color.FromOklch(rows[i].Lightness, 0.03 + j * 0.05, rows[i].Hue);
                recorder.FillRect(RectF64.FromSize(610 + j * 16, 299 + i * 46, 15, 18), color);
                recorder.FillRect(RectF64.FromSize(610 + j * 16, 318 + i * 46, 15, 18), color.FitTo(ColorSpace.EncodedSrgb));
            }
        }

        // Both stops fit in sRGB. Some of the colors between them do not.
        for (var i = 0; i < 2; i++)
        {
            var bar = RectF64.FromSize(610, 391 + i * 19, 143, 18);
            recorder.FillRect(bar, new LinearGradient(bar.TopLeft, bar.TopRight, Color.Parse("#1a1"), Color.Parse("#23f"))
            {
                Interpolation = ColorSpace.Oklch,
                Gamut = i == 0 ? null : ColorSpace.EncodedSrgb,
            });
        }
    }
}
