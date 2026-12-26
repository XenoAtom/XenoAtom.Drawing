using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A mask is the last layer in a layer, with a mode that keeps what is below it where the mask is.</summary>
internal sealed class MasksPage : Page
{
    private static readonly LayerOptions s_mask = new() { BlendMode = BlendMode.DestinationIn };

    // Bright parts of the mask keep the picture, and dark ones hide it
    private static readonly LayerOptions s_brightMask = new() { BlendMode = BlendMode.DestinationIn, IsLuminanceMask = true };

    private readonly Picture _list = CreateList();
    private readonly Picture _brush = CreateBrush();
    private readonly LinearGradient _fade = new(new(0, 92), new(0, 438), [new(0, Colors.Transparent), new(0.16, Colors.Black), new(0.72, Colors.Black), new(1, Colors.Transparent)]);
    private readonly RadialGradient _spot = new(PointF64.Zero, 74, [new(0, Colors.Black), new(0.7, Colors.Black), new(1, Colors.Transparent)]);
    private readonly LinearGradient _change = new(new(600, 0), new(700, 40), Colors.Transparent, Colors.Black);
    private readonly TextLayout _word;
    private readonly Picture _captions = Captions.Create("Masks", "A layer with `BlendMode.DestinationIn` keeps what is below it only where it has drawn",
        ("a gradient at both ends of a list", 149, 446), ("a radial gradient", 400, 246), ("one photo becomes another one", 651, 246),
        ("a text", 400, 446), ("`IsLuminanceMask`: white keeps", 651, 446));

    public MasksPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        _word = builder.Append("DUNES", new TextStyle(Fonts.GetDisplay(68, 900))).Build();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        DrawCard(recorder, new RectF64(32, 84, 266, 470));
        for (var i = 0; i < 4; i++)
        {
            DrawCard(recorder, RectF64.FromSize(283 + i % 2 * 251, 84 + i / 2 * 200, 234, 186));
        }
        recorder.Draw(_captions);

        // The clip says how far the mask reaches, and the layer keeps it from the rest of the page
        var area = new RectF64(40, 92, 258, 438);
        using (recorder.Clip(area))
        using (recorder.Layer(1))
        {
            recorder.Draw(_list, Matrix3x2F64.CreateTranslation(area.Left, area.Top));
            using (recorder.Layer(s_mask))
            {
                recorder.FillRect(area, _fade);
            }
        }

        var view = GetView(0);
        using (recorder.Clip(view))
        using (recorder.Layer(1))
        {
            DrawPhoto(recorder, SampleImages.Beach, view);
            using (recorder.Layer(s_mask))
            {
                recorder.FillRect(new RectF64(-160, -80, 160, 80), _spot, Matrix3x2F64.CreateScale(1.4, 1) * Matrix3x2F64.CreateTranslation(view.Center.X, view.Center.Y));
            }
        }

        view = GetView(1);
        using (recorder.Clip(new RoundedRectF64(view, 8)))
        {
            DrawPhoto(recorder, SampleImages.Forest, view);
            using (recorder.Layer(1))
            {
                DrawPhoto(recorder, SampleImages.Landscape, view);
                using (recorder.Layer(s_mask))
                {
                    recorder.FillRect(view, _change);
                }
            }
        }

        view = GetView(2);
        using (recorder.Clip(view))
        using (recorder.Layer(1))
        {
            DrawPhoto(recorder, SampleImages.Dunes, view);
            using (recorder.Layer(s_mask))
            {
                _word.Draw(recorder, Matrix3x2F64.CreateTranslation(-_word.Width / 2, -_word.Height / 2) * Matrix3x2F64.CreateScale(0.88, 1.6) * Matrix3x2F64.CreateTranslation(view.Center.X, view.Center.Y));
            }
        }

        view = GetView(3);
        using (recorder.Clip(view))
        using (recorder.Layer(1))
        {
            DrawPhoto(recorder, SampleImages.Balloons, view);
            using (recorder.Layer(s_brightMask))
            {
                recorder.Draw(_brush, Matrix3x2F64.CreateTranslation(view.Left, view.Top));
            }
        }
    }

    private static RectF64 GetView(int index) => RectF64.FromSize(291 + index % 2 * 251, 92 + index / 2 * 200, 218, 146);

    private static void DrawPhoto(PictureRecorder recorder, Bitmap photo, RectF64 view) => recorder.DrawImage(photo, RectF64.FromSize(view.Left, view.Top, view.Width, view.Width / 1.5));

    private static Picture CreateList()
    {
        var recorder = new PictureRecorder();
        using var pen = new TextPen(recorder);
        (string Name, string Text)[] entries = [("Morning run", "5.2 km along the river"), ("Breakfast", "Pancakes with berries"), ("Call with Mia", "About the new garden"), ("Train to the coast", "Platform 4, at 11:20"), ("Lunch at the pier", "A table for three"), ("Boat trip", "Take a warm jacket"), ("Photos", "Choose the best ten"), ("Dinner", "Soup, bread and cheese")];
        for (var i = 0; i < entries.Length; i++)
        {
            var row = RectF64.FromSize(4, 2 + i * 45, 210, 38);
            recorder.FillRoundedRect(new RoundedRectF64(row, 9), Color.Parse("#f0f2fa"));
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(row.Left + 7, row.Top + 7, 24, 24), 7), Color.FromOklch(0.74, 0.14, 20 + i * 45));
            pen.Write(entries[i].Name, Fonts.GetSans(11, 650), Palette.Ink, row.Left + 40, row.Top + 4);
            pen.Write(entries[i].Text, Fonts.GetSans(10), Palette.Muted, row.Left + 40, row.Top + 19);
        }
        return recorder.Finish();
    }

    /// <summary>Records white strokes of a brush on black.</summary>
    private static Picture CreateBrush()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 218, 146), Colors.Black);
        var random = new Random(9);
        for (var i = 0; i < 7; i++)
        {
            // Each stroke has many hairs, which begin and end where they like
            for (var hair = 0; hair < 22; hair++)
            {
                var y = 8 + i * 19 + hair * 1.05;
                PointF64 from = new(14 + 22 * random.NextDouble(), y + 9), to = new(204 - 26 * random.NextDouble(), y - 3);
                var path = new PathBuilder().MoveTo(from).CubicTo(new(70, y + 2), new(140, y - 7), to).Build();
                recorder.Stroke(path, new Stroke(1.5) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.55 + 0.45 * random.NextDouble()));
            }
        }
        return recorder.Finish();
    }
}
