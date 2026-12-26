using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A mask is the last layer in a layer, with a mode that keeps what is below it where the mask is.</summary>
internal sealed class MasksPage : Page
{
    private static readonly LayerOptions s_mask = new() { BlendMode = BlendMode.DestinationIn };

    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly Picture _list = CreateList();
    private readonly LinearGradient _fade = new(new(0, 90), new(0, 420), [new(0, Colors.Transparent), new(0.12, Colors.Black), new(0.7, Colors.Black), new(1, Colors.Transparent)]);
    private readonly RadialGradient _spot = new(new(540, 170), 92, [new(0, Colors.Black), new(0.75, Colors.Black), new(1, Colors.Transparent)]);
    private readonly TextLayout _word;
    private readonly Picture _captions = Captions.Create("Masks", ("A list that fades out", 152, 440), ("A radial gradient", 540, 266), ("A text", 540, 440));

    public MasksPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        _word = builder.Append("Sunset", new TextStyle(Fonts.GetSans(130, 900))).Build();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // The clip says how far the mask reaches, and the layer keeps it from the rest of the page
        var area = new RectF64(24, 90, 280, 420);
        using (recorder.Clip(area))
        using (recorder.Layer(1))
        {
            recorder.Draw(_list, Matrix3x2F64.CreateTranslation(24, 90));
            using (recorder.Layer(s_mask))
            {
                recorder.FillRect(area, _fade);
            }
        }

        var view = new RectF64(402, 78, 678, 262);
        using (recorder.Clip(view))
        using (recorder.Layer(1))
        {
            recorder.DrawImage(_photo, view);
            using (recorder.Layer(s_mask))
            {
                recorder.FillRect(view, _spot, Matrix3x2F64.CreateScale(1.45, 1, new PointF64(540, 170)));
            }
        }

        view = new RectF64(312, 286, 768, 436);
        using (recorder.Clip(view))
        using (recorder.Layer(1))
        {
            recorder.DrawImage(_photo, new RectF64(312, 296, 768, 600));
            using (recorder.Layer(s_mask))
            {
                _word.Draw(recorder, new PointF64(540 - _word.Width / 2, 356 - _word.Height / 2));
            }
        }
    }

    private static Picture CreateList()
    {
        var recorder = new PictureRecorder();
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var style = new TextStyle(Fonts.GetSans(15, 600), Color.Parse("#1f2937"));
        for (var i = 0; i < 8; i++)
        {
            var row = RectF64.FromSize(8, 4 + i * 50, 240, 42);
            recorder.FillRoundedRect(new RoundedRectF64(row, 10), Colors.White);
            recorder.FillEllipse(RectF64.FromSize(row.Left + 9, row.Top + 9, 24, 24), Color.FromOklch(0.7f, 0.15f, i * 40));
            builder.Clear().Append($"Item number {i + 1}", style).Build().Draw(recorder, new PointF64(row.Left + 46, row.Top + 10));
        }
        return recorder.Finish();
    }
}
