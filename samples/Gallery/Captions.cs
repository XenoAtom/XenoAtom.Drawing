using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery;

/// <summary>The words on a page that explain what is drawn. They stay the same, so they are one picture that is recorded once.</summary>
internal static class Captions
{
    /// <summary>Records a title with a sentence below it, and captions below what they explain.</summary>
    /// <param name="title">The title.</param>
    /// <param name="sentence">What the page shows.</param>
    /// <param name="captions">Each text, with the middle of its line, and the place of its top edge.</param>
    /// <remarks>In the sentence and in the captions, names and values of the API are between `backquotes`, as in Markdown.</remarks>
    public static Picture Create(string title, string sentence, params ReadOnlySpan<(string Text, double Center, double Top)> captions)
    {
        var recorder = new PictureRecorder();
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        builder.Append(title, new TextStyle(Fonts.GetDisplay(27, 650), Palette.Ink)).Build().Draw(recorder, new PointF64(32, 18));
        Draw(sentence, 12.5, 33, 66.5, 0);
        foreach (var (text, center, top) in captions)
        {
            Draw(text, 11, center, top + 12, 0.5);
        }
        return recorder.Finish();

        void Draw(string text, double size, double x, double baseline, double alignment)
        {
            // Every second part is code
            TextStyle words = new(Fonts.GetSans(size), Palette.Muted), code = new(Fonts.GetMono(size * 0.95), Palette.Muted);
            builder.Clear();
            var parts = text.Split('`');
            for (var i = 0; i < parts.Length; i++)
            {
                builder.Append(parts[i], i % 2 == 0 ? words : code);
            }
            var layout = builder.Build();
            layout.Draw(recorder, new PointF64(x - layout.Width * alignment, baseline - layout.Lines[0].Baseline));
        }
    }
}
