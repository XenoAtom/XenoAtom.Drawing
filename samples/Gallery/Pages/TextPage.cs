using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A paragraph with many styles, what a style can have, and texts in other scripts.</summary>
internal sealed class TextPage : Page
{
    private readonly Picture _picture;

    public TextPage()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 440, 366));
        DrawCard(recorder, new RectF64(456, 84, 768, 366));
        DrawCard(recorder, new RectF64(32, 382, 768, 470));
        recorder.Draw(Captions.Create("Text", "Styles in a paragraph, and a font for each script"));

        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        using var pen = new TextPen(recorder);
        DrawArticle(recorder, builder);

        (string Name, string Text, TextStyle Style)[] samples =
        [
            ("Underline", "read more", new TextStyle(Fonts.GetSans(19, 500), Palette.Indigo) { Decorations = TextDecorations.Underline }),
            ("Strikethrough", "€ 48", new TextStyle(Fonts.GetSans(19, 500), Palette.Coral) { Decorations = TextDecorations.Strikethrough }),
            ("LetterSpacing = 5", "HARBOUR", new TextStyle(Fonts.GetSans(17, 700), Palette.Ink) { LetterSpacing = 5 }),
            ("LetterSpacing = -1", "Headline", new TextStyle(Fonts.GetSans(23, 800), Palette.Ink) { LetterSpacing = -1 }),
            ("WordSpacing = 14", "far far away", new TextStyle(Fonts.GetSans(19), Palette.Ink) { WordSpacing = 14 }),
            ("Language = null", "şi ţară", new TextStyle(Fonts.GetSans(21), Palette.Ink)),
            ("Language = \"ro\"", "şi ţară", new TextStyle(Fonts.GetSans(21), Palette.Ink) { Language = "ro" }),
        ];
        for (var i = 0; i < samples.Length; i++)
        {
            // A line of 36 units for each one, with both texts on the same baseline
            var baseline = 114 + i * 37;
            var (name, text, style) = samples[i];
            pen.Write(name, Fonts.GetMono(10.5), Palette.Muted, 476, baseline - Fonts.GetMono(10.5).Metrics.Ascent);
            pen.Write(text, style, 750, baseline - style.Font.Metrics.Ascent, 1);
            if (i > 0)
            {
                recorder.FillRect(RectF64.FromSize(476, baseline - 26, 274, 1), Palette.Line);
            }
        }

        // The builder takes a font for each script from its collection
        (string Text, string Language)[] greetings = [("Καλημέρα", "Greek"), ("Доброе утро", "Russian"), ("مرحبا بالعالم", "Arabic"), ("שלום עולם", "Hebrew"), ("नमस्ते", "Hindi"), ("日本語", "Japanese")];
        for (var i = 0; i < greetings.Length; i++)
        {
            var center = 95 + i * 122;
            var layout = builder.Clear().Append(greetings[i].Text, new TextStyle(Fonts.GetSans(19, 500), Palette.Ink)).Build();
            layout.Draw(recorder, new PointF64(center - layout.Width / 2, 426 - layout.Lines[0].Baseline));
            pen.Write(greetings[i].Language, Fonts.GetSans(10.5), Palette.Muted, center, 440, 0.5);
        }
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static void DrawArticle(PictureRecorder recorder, TextLayoutBuilder builder)
    {
        // A layout draws itself with the colors of its styles. One paint for a whole text goes to its runs
        var titleFont = new Font(Fonts.Serif, 35, new FontOptions { Variations = [new FontVariation("wght", 700), new FontVariation("opsz", 144)] });
        var title = builder.Clear().Append("Stars below the tide", new TextStyle(titleFont)).Build();
        var paint = new LinearGradient(new(0, 0), new(title.Width, 0), Palette.Indigo, Palette.Pink);
        foreach (var run in title.Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                recorder.DrawGlyphs(glyphs, paint, Matrix3x2F64.CreateTranslation(54, 98));
            }
        }

        TextStyle text = new(Fonts.GetSans(14), Palette.Ink), strong = text with { Font = Fonts.GetSans(14, 750) }, link = text with { Color = Palette.Indigo, Decorations = TextDecorations.Underline };
        builder.Clear()
            .Append("Seven boats", strong)
            .Append(" went out in the ", text)
            .Append("darkest", text with { Font = new Font(Fonts.SerifItalic, 15.5, new FontOptions { Variations = [new FontVariation("wght", 500)] }) })
            .Append(" night of the year. ", text)
            .Append("“Do not look up,”", text with { Color = Color.Parse("#c23a54"), Font = Fonts.GetSans(14, 600) })
            .Append(" said the oldest of the crew, and pointed at the ", text)
            .Append("water", link)
            .Append(". It was full of light ⭐: each wave had a thousand small animals in it, which shine when something touches them. The instruments wrote ", text)
            .Append("depth=12.5", new TextStyle(Fonts.GetMono(12.5), Color.Parse("#0b7f7c")))
            .Append(" and then ", text)
            .Append("nothing", text with { Decorations = TextDecorations.Strikethrough })
            .Append(" a number that ", text)
            .Append("nobody", strong)
            .Append(" believed. We turned the lamps off, and stayed until the morning came.", text)
            .Build(new TextLayoutOptions { MaxWidth = 364, Alignment = TextAlignment.Justify, LineHeight = 23.5 })
            .Draw(recorder, new PointF64(54, 150));
    }
}
