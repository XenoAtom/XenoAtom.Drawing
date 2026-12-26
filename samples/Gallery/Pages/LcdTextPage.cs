using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>
/// Small text with and without the subpixels of a screen. It is made for a screen with few pixels, so look at it with a scale of 1.
/// </summary>
internal sealed class LcdTextPage : Page
{
    private static readonly double[] s_sizes = [10, 11, 12, 13, 14, 16, 18, 20];

    private readonly TextLayout[] _dark = CreateTexts(Color.Parse("#1f2937"));
    private readonly TextLayout[] _light = CreateTexts(Colors.White);
    private readonly Picture _captions = Captions.Create("LCD text", ("SubpixelOrder.Rgb", 590, 74), ("Gray, as each text in a layer", 210, 74));

    public override SubpixelOrder SubpixelOrder => SubpixelOrder.Rgb;

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(24, 296, 776, 472), 12), Color.Parse("#1f2937"));

        // What is below a layer is not known in it, so its text is gray
        using (recorder.Layer(new LayerOptions { Opacity = 0.999f }))
        {
            DrawTexts(recorder, 44);
        }
        DrawTexts(recorder, 424);
    }

    private void DrawTexts(PictureRecorder recorder, double left)
    {
        double y = 100;
        for (var i = 0; i < s_sizes.Length; i++)
        {
            _dark[i].Draw(recorder, new PointF64(left, y));
            _light[i].Draw(recorder, new PointF64(left, y + 210));
            y += Math.Round(_dark[i].Height * 0.92); // Whole units, so that each line is as sharp as the others
        }
    }

    private static TextLayout[] CreateTexts(Color color)
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        return Array.ConvertAll(s_sizes, size => builder.Clear().Append($"Size {size}: sharp letters", new TextStyle(Fonts.GetSans(size), color)).Build());
    }
}
