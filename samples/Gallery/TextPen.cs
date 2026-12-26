using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery;

/// <summary>Writes short texts into a recorder.</summary>
internal sealed class TextPen(PictureRecorder recorder) : IDisposable
{
    private readonly TextLayoutBuilder _builder = new(Fonts.Fallback);

    /// <summary>Writes one line.</summary>
    /// <param name="text">The text.</param>
    /// <param name="font">Its font.</param>
    /// <param name="color">Its color.</param>
    /// <param name="x">A place in the text, which <paramref name="alignment"/> chooses.</param>
    /// <param name="top">The upper edge of the line.</param>
    /// <param name="alignment">0 if the text begins at <paramref name="x"/>, 0.5 if its middle is there, and 1 if it ends there.</param>
    public TextLayout Write(string text, Font font, Color color, double x, double top, double alignment = 0) => Write(text, new TextStyle(font, color), x, top, alignment);

    /// <summary>Writes one line with a style.</summary>
    public TextLayout Write(string text, TextStyle style, double x, double top, double alignment = 0)
    {
        var layout = _builder.Clear().Append(text, style).Build();
        layout.Draw(recorder, new PointF64(x - layout.Width * alignment, top));
        return layout;
    }

    public void Dispose() => _builder.Dispose();
}
