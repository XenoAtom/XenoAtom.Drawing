using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Panes of glass that change what is behind them, as backdrop-filter of CSS does. Something moves there, so they change in each frame.</summary>
internal sealed class BackdropsPage : Page
{
    private static readonly RectF64 s_view = new(32, 84, 768, 470);

    // A bubble with a tip
    private readonly GeometryPath _bubble = new PathBuilder()
        .AddRoundedRect(new RoundedRectF64(new RectF64(0, 0, 208, 132), 18))
        .AddPolygon(new(40, 124), new(84, 124), new(48, 158))
        .Build();
    private readonly Picture[] _balloons = [Scenery.CreateBalloon(Palette.Coral, Color.Parse("#fff3dc")), Scenery.CreateBalloon(Palette.Indigo, Palette.Amber), Scenery.CreateBalloon(Palette.Pink, Color.Parse("#ffd36b"))];
    private readonly Picture _texts = CreateTexts();
    private readonly Picture _captions = Captions.Create("Frosted glass", "A backdrop blurs what is behind it, and can change its colors");

    public override bool IsAnimated => true;

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        using (recorder.Clip(new RoundedRectF64(s_view, 14)))
        {
            recorder.DrawImage(SampleImages.Balloons, RectF64.FromSize(s_view.Left, s_view.Top - 50, s_view.Width, s_view.Width / 1.5));
            for (var i = 0; i < 6; i++)
            {
                var x = 166 + i % 3 * 236 + 84 * Math.Sin(seconds * 0.5 + i * 1.7);
                var y = 190 + i / 3 * 184 + 50 * Math.Cos(seconds * 0.4 + i * 2.3);
                recorder.Draw(_balloons[i % 3], Matrix3x2F64.CreateScale(0.72) * Matrix3x2F64.CreateTranslation(x, y));
            }

            DrawPane(recorder, GetPane(0), new Backdrop { Blur = 8 }, Colors.White.WithAlpha(0.35));
            DrawPane(recorder, GetPane(1), new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8) }, Colors.White.WithAlpha(0.45));
            DrawPane(recorder, GetPane(2), new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateBrightness(0.3) }, Palette.Night.WithAlpha(0.35));
            DrawPane(recorder, GetPane(3), new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation(0) }, Colors.Black.WithAlpha(0.3));

            // The clip gives the backdrop its shape
            var bubble = GetPane(4);
            using (recorder.Clip(_bubble, Matrix3x2F64.CreateTranslation(bubble.Left, bubble.Top)))
            {
                recorder.DrawBackdrop(bubble, new Backdrop { Blur = 24 });
                recorder.FillRect(bubble, Colors.White.WithAlpha(0.55));
            }

            // The second pane also blurs the edge of the first one
            var pane = GetPane(5);
            DrawPane(recorder, new RectF64(pane.Left, pane.Top, pane.Right - 44, pane.Bottom - 44), new Backdrop { Blur = 12 }, Palette.Coral.WithAlpha(0.35));
            DrawPane(recorder, new RectF64(pane.Left + 44, pane.Top + 44, pane.Right, pane.Bottom), new Backdrop { Blur = 12 }, Colors.White.WithAlpha(0.45));

            recorder.Draw(_texts);
        }
    }

    private static void DrawPane(PictureRecorder recorder, RectF64 rect, Backdrop backdrop, Color color)
    {
        var pane = new RoundedRectF64(rect, 18);
        recorder.DrawBackdrop(pane, backdrop);
        recorder.FillRoundedRect(pane, color);
        recorder.StrokeRoundedRect(pane.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.5)); // The light on the edge of the glass
    }

    private static RectF64 GetPane(int index) => RectF64.FromSize(60 + index % 3 * 236, 106 + index / 3 * 184, 208, 158);

    private static Picture CreateTexts()
    {
        var recorder = new PictureRecorder();
        using var pen = new TextPen(recorder);
        string[] names = ["Blur = 8", "Blur = 40", "CreateBrightness(0.3)", "CreateSaturation(0)", "Clip", "two panes"];
        for (var i = 0; i < names.Length; i++)
        {
            var pane = GetPane(i);
            var (x, alignment) = i switch
            {
                3 => (pane.Right - 16, 1.0), // Beside the balloon
                5 => (pane.Left + 60, 0.0), // On the pane in front
                _ => (pane.Left + 16, 0.0),
            };
            pen.Write(names[i], i == 5 ? Fonts.GetSans(11) : Fonts.GetMono(10.5), i is 2 or 3 ? Colors.White.WithAlpha(0.85) : Palette.Ink.WithAlpha(0.85), x, pane.Bottom - (i == 4 ? 52 : 26), alignment);
        }

        // The time
        var place = GetPane(0);
        pen.Write("10:24", Fonts.GetDisplay(50, 300), Palette.Ink, place.Center.X, place.Top + 22, 0.5);
        pen.Write("Tuesday, 6 June", Fonts.GetSans(12.5, 500), Palette.Ink, place.Center.X, place.Top + 84, 0.5);

        // The weather of the next hours
        place = GetPane(1);
        pen.Write("21°", Fonts.GetDisplay(34, 400), Palette.Ink, place.Left + 16, place.Top + 8);
        pen.Write("Sunny, light wind", Fonts.GetSans(11, 500), Palette.Ink, place.Left + 76, place.Top + 24);
        ReadOnlySpan<int> degrees = [21, 23, 25, 24, 20];
        for (var i = 0; i < degrees.Length; i++)
        {
            var x = place.Left + 28 + i * 38;
            recorder.FillEllipse(GetCircle(new(x, place.Top + 84 - (degrees[i] - 20) * 3), 5), Palette.Amber);
            pen.Write(string.Create(CultureInfo.InvariantCulture, $"{degrees[i]}°"), Fonts.GetSans(10.5, 600), Palette.Ink, x, place.Top + 92, 0.5);
            pen.Write(string.Create(CultureInfo.InvariantCulture, $"{11 + i}h"), Fonts.GetSans(9.5), Palette.Ink.WithAlpha(0.8), x, place.Top + 106, 0.5);
        }

        // A player
        place = GetPane(2);
        pen.Write("High Above", Fonts.GetSans(14, 650), Colors.White, place.Left + 16, place.Top + 14);
        pen.Write("The Paper Kites Club", Fonts.GetSans(11), Colors.White.WithAlpha(0.75), place.Left + 16, place.Top + 34);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(place.Left + 16, place.Top + 62, 176, 4), 2), Colors.White.WithAlpha(0.3));
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(place.Left + 16, place.Top + 62, 74, 4), 2), Colors.White);
        recorder.FillEllipse(GetCircle(new(place.Left + 90, place.Top + 64), 5), Colors.White);
        var play = GeometryPath.Parse("M-7-9 10 0-7 9Z");
        recorder.Fill(GeometryPath.Parse("M-8-9h6V9h-6zM3-9h6V9H3z"), Colors.White, Matrix3x2F64.CreateTranslation(place.Center.X, place.Top + 98));
        foreach (var side in (ReadOnlySpan<double>)[-1, 1])
        {
            recorder.Fill(play, Colors.White, Matrix3x2F64.CreateScale(side * 0.7, 0.7) * Matrix3x2F64.CreateTranslation(place.Center.X + side * 42, place.Top + 98));
            recorder.Fill(play, Colors.White, Matrix3x2F64.CreateScale(side * 0.7, 0.7) * Matrix3x2F64.CreateTranslation(place.Center.X + side * 53, place.Top + 98));
        }

        // The view of a camera
        place = GetPane(3);
        var corner = new PathBuilder().MoveTo(new(0, 16)).LinesTo(new(0, 0), new(16, 0)).Build();
        for (var i = 0; i < 4; i++)
        {
            var x = i % 2 == 0 ? 1 : -1;
            var y = i / 2 == 0 ? 1 : -1;
            recorder.Stroke(corner, new Stroke(2), Colors.White, Matrix3x2F64.CreateScale(x, y) * Matrix3x2F64.CreateTranslation(place.Center.X - x * 88, place.Center.Y - 14 - y * 48));
        }
        recorder.FillEllipse(GetCircle(new(place.Left + 34, place.Top + 34), 4), Palette.Coral);
        pen.Write("REC 00:42", Fonts.GetMono(10.5), Colors.White, place.Left + 44, place.Top + 27);
        recorder.StrokeEllipse(GetCircle(new(place.Center.X, place.Center.Y - 14), 15), new Stroke(1), Colors.White.WithAlpha(0.8));

        place = GetPane(4);
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        builder.Append("Look up! We are the third one from the left 🎈 See you on the ground.", new TextStyle(Fonts.GetSans(14, 500), Palette.Ink))
            .Build(new TextLayoutOptions { MaxWidth = 176 }).Draw(recorder, new PointF64(place.Left + 16, place.Top + 14));
        return recorder.Finish();
    }
}
