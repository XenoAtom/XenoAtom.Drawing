using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery;

/// <summary>The words on a page that explain what is drawn. They stay the same, so they are one picture that is recorded once.</summary>
internal static class Captions
{
    /// <summary>Records a title at the top, and captions below it.</summary>
    /// <param name="title">The title.</param>
    /// <param name="captions">Each text with the middle of its first line, and the place of its top edge.</param>
    public static Picture Create(string title, params ReadOnlySpan<(string Text, double Center, double Top)> captions)
    {
        var recorder = new PictureRecorder();
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        builder.Append(title, new TextStyle(Fonts.GetSans(22, 700), Color.Parse("#1f2937"))).Build().Draw(recorder, new PointF64(32, 20));

        var style = new TextStyle(Fonts.GetSans(12), Color.Parse("#5b6472"));
        foreach (var (text, center, top) in captions)
        {
            var layout = builder.Clear().Append(text, style).Build();
            layout.Draw(recorder, new PointF64(center - layout.Width / 2, top));
        }
        return recorder.Finish();
    }
}
