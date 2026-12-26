using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A paragraph with styles, a text with a gradient, the weights of a variable font, and other scripts.</summary>
internal sealed class TextPage : Page
{
    private readonly TextLayout _title;
    private readonly LinearGradient _titlePaint;
    private readonly TextLayout _paragraph;
    private readonly TextLayout[] _weights = new TextLayout[9];
    private readonly TextLayout[] _scripts;

    public TextPage()
    {
        // One builder makes many texts
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var ink = Color.Parse("#1f2937");
        var style = new TextStyle(Fonts.GetSans(19), ink);

        _title = builder.Append("Typography", new TextStyle(Fonts.GetSans(84, 800))).Build();
        _titlePaint = new LinearGradient(new(0, 0), new(_title.Width, 0), [new(0, Colors.MediumSlateBlue), new(0.5, Colors.DeepPink), new(1, Colors.Orange)]);

        _paragraph = builder.Clear()
            .Append("A paragraph has as many ", style)
            .Append("styles", style with { Font = Fonts.GetSans(19, 700), Color = Colors.MediumSlateBlue })
            .Append(" as it needs: another ", style)
            .Append("weight", style with { Font = Fonts.GetSans(19, 800) })
            .Append(", another ", style)
            .Append("color", style with { Color = Colors.Crimson })
            .Append(", ", style)
            .Append("a line below", style with { Decorations = TextDecorations.Underline })
            .Append(" or ", style)
            .Append("through", style with { Decorations = TextDecorations.Strikethrough })
            .Append(" the text, or another font such as ", style)
            .Append("monospace", new TextStyle(new Font(Fonts.Mono, 17), Colors.Teal))
            .Append(". Its lines end where Unicode allows it, and both sides are straight. What a font does not have comes from another one, and the layout knows the place of each character, for a caret or a selection.", style)
            .Build(new TextLayoutOptions { MaxWidth = 498, Alignment = TextAlignment.Justify, LineHeight = 31 });

        for (var i = 0; i < _weights.Length; i++)
        {
            var weight = 100 * (i + 1);
            _weights[i] = builder.Clear().Append($"Weight {weight}", new TextStyle(Fonts.GetSans(24, weight), ink)).Build();
        }

        // The builder takes a font for each script from its collection
        string[] words = ["مرحبا بالعالم", "שלום עולם", "नमस्ते", "日本語の文字"];
        _scripts = Array.ConvertAll(words, word => builder.Clear().Append(word, new TextStyle(Fonts.GetSans(26), ink)).Build());
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        // A layout draws itself with the colors of its styles. For a gradient, draw its runs
        foreach (var run in _title.Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                recorder.DrawGlyphs(glyphs, _titlePaint, Matrix3x2F64.CreateTranslation(32, 14));
            }
        }
        _paragraph.Draw(recorder, new PointF64(36, 146));
        for (var i = 0; i < _weights.Length; i++)
        {
            _weights[i].Draw(recorder, new PointF64(580, 44 + i * 37));
        }

        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(32, 402, 736, 66), 14), Colors.White);
        for (var i = 0; i < _scripts.Length; i++)
        {
            var layout = _scripts[i];
            layout.Draw(recorder, new PointF64(124 + i * 184 - layout.Width / 2, 435 - layout.Height / 2));
        }
    }
}
