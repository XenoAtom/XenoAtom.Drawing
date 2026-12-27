using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Text.Words;

namespace Gallery.Pages;

/// <summary>What a web engine uses, which makes its lines itself: a shaper, the rules of Unicode for lines, and what CSS asks of glyphs and fonts.</summary>
internal sealed class TextLinesPage : Page
{
    private readonly Picture _picture;

    public TextLinesPage()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 6; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 3 * 251, 84 + i / 3 * 200, 234, 186));
        }
        recorder.Draw(Captions.Create("Lines of text", "What a web engine takes from the library, because it makes its lines itself",
            ("`GetInk`: gaps in an underline", 149, 246), ("`IsVertical`: from top to bottom", 400, 246), ("`LineBreakOptions`: inside of words", 651, 246),
            ("`IWordSegmenter`: Thai words", 149, 446), ("`FontOptions`: synthetic bold and slant", 400, 446), ("`CreateTextTarget`: one paint", 651, 446)));

        using var shaper = new TextShaper();
        using var pen = new TextPen(recorder);
        DrawUnderline(recorder, shaper);
        DrawColumns(recorder, shaper, 400);
        DrawBreaks(recorder, shaper, pen, 594, WordBreakMode.Normal);
        DrawBreaks(recorder, shaper, pen, 708, WordBreakMode.BreakAll);
        DrawWords(recorder);
        DrawSyntheticStyles(pen);
        DrawOnePaint(recorder);
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static void DrawUnderline(PictureRecorder recorder, TextShaper shaper)
    {
        const string Text = "gypsy frog";
        const double Baseline = 170, Top = Baseline + 6, Bottom = Baseline + 9.5, Margin = 3;
        var font = new Font(Fonts.Serif, 43, new FontOptions { Variations = [new FontVariation("wght", 500), new FontVariation("opsz", 40)] });
        var text = shaper.Shape(Text, new TextRange(0, Text.Length), font, default);
        var x = 149 - text.Advance / 2;
        var run = text.CreateRun(new PointF64(x, Baseline));

        // The line is drawn between the places where the ink of a letter crosses it
        var ink = new (double Start, double End)[run.Count];
        var count = run.GetInk(Top, Bottom, ink);
        var from = x;
        foreach (var (start, end) in ink.AsSpan(0, count))
        {
            recorder.FillRect(new RectF64(from, Top, Math.Max(from, start - Margin), Bottom), Palette.Coral);
            from = Math.Max(from, end + Margin);
        }
        recorder.FillRect(new RectF64(from, Top, Math.Max(from, x + text.Advance), Bottom), Palette.Coral);
        recorder.DrawGlyphs(run, Palette.Ink);
    }

    private static void DrawColumns(PictureRecorder recorder, TextShaper shaper, double center)
    {
        // The first line is on the right
        (string Text, Color Color)[] columns = [("日本語の文字組", Palette.Ink), ("「ストリート」", Palette.Indigo), ("漢字とCSS。", Palette.Coral)];
        var font = Fonts.Fallback.GetFont("Noto Sans JP", 18.5);
        for (var i = 0; i < columns.Length; i++)
        {
            var (text, color) = columns[i];
            var middle = center + 52 - i * 52;
            var y = 99.0;
            var isUpright = new bool[text.Length];
            TextAnalysis.GetUprights(text, isUpright);
            for (int start = 0, end; start < text.Length; start = end)
            {
                end = start + 1;
                while (end < text.Length && isUpright[end] == isUpright[start])
                {
                    end++;
                }
                var piece = shaper.Shape(text, new TextRange(start, end), isUpright[start] ? font : Fonts.GetSans(18.5), new ShapingOptions { IsVertical = isUpright[start] });
                if (piece.IsVertical)
                {
                    recorder.DrawGlyphs(piece.CreateRun(new PointF64(middle, y)), color);
                }
                else
                {
                    // Letters go down on their side
                    var metrics = piece.Font.Metrics;
                    var turn = Matrix3x2F64.CreateRotation(Math.PI / 2) * Matrix3x2F64.CreateTranslation(middle - (metrics.Ascent - metrics.Descent) / 2, y);
                    recorder.DrawGlyphs(piece.CreateRun(default), color, turn);
                }
                y += piece.Advance;
            }
        }
    }

    /// <summary>Breaks a text into lines of a narrow column.</summary>
    private static void DrawBreaks(PictureRecorder recorder, TextShaper shaper, TextPen pen, double center, WordBreakMode mode)
    {
        const string Text = "An extraordinary adventure begins";
        const double Width = 94, LineHeight = 22;
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(center - 51, 118, center + 51, 226), 8), Palette.Indigo.WithAlpha(0.08));
        pen.Write(mode.ToString(), Fonts.GetMono(10.5), Palette.Muted, center, 97, 0.5);

        var places = new TextBoundaries[Text.Length + 1];
        TextAnalysis.GetBoundaries(Text, TextBoundaries.Line, new LineBreakOptions { WordBreak = mode }, places);
        var text = shaper.Shape(Text, new TextRange(0, Text.Length), Fonts.GetSans(14, 500), default);
        var baseline = 142.0;
        for (int start = 0, end; start < Text.Length; start = end, baseline += LineHeight)
        {
            // The last place that fits, or the first one. A space at the end needs no room
            end = start;
            for (var next = start + 1; next <= Text.Length; next++)
            {
                if ((places[next] & TextBoundaries.Line) != 0 && (end == start || text.GetAdvance(GetContent(start, next)) <= Width))
                {
                    end = next;
                }
            }
            recorder.DrawGlyphs(shaper.Cut(text, GetContent(start, end)).CreateRun(new PointF64(center - Width / 2, baseline)), Palette.Ink);
        }

        static TextRange GetContent(int start, int end) => new(start, start + Text.AsSpan(start, end - start).TrimEnd().Length);
    }

    private static void DrawWords(PictureRecorder recorder)
    {
        // "Thai is written without a space between the words"
        const string Text = "ภาษาไทยเขียนติดกันโดยไม่มีช่องว่างระหว่างคำ";
        var segmenter = DictionaryWordSegmenter.Shared;
        var places = new TextBoundaries[Text.Length + 1];
        TextAnalysis.GetBoundaries(Text, TextBoundaries.Word, new LineBreakOptions { Segmenter = segmenter }, places);

        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        ReadOnlySpan<Color> colors = [Palette.Indigo, Palette.Coral, Palette.Teal];
        var count = 0;
        for (int start = 0, end; start < Text.Length; start = end)
        {
            end = start + 1;
            while ((places[end] & TextBoundaries.Word) == 0)
            {
                end++;
            }
            builder.Append(Text.AsSpan(start, end - start), new TextStyle(Fonts.GetSans(24, 500), colors[count++ % colors.Length]));
        }
        var layout = builder.Build(new TextLayoutOptions { MaxWidth = 200, Alignment = TextAlignment.Center, Segmenter = segmenter });
        layout.Draw(recorder, new PointF64(49, 361 - layout.Height / 2));
    }

    private static void DrawSyntheticStyles(TextPen pen)
    {
        // The advances stay the same, so all four words are equally wide
        var plain = new FontOptions { Variations = [new FontVariation("wght", 400), new FontVariation("opsz", 40)] };
        (FontOptions Options, Color Color)[] styles =
        [
            (plain, Palette.Ink), (plain with { SyntheticBoldEm = 1 / 24.0 }, Palette.Indigo),
            (plain with { SyntheticSlantDegrees = 14 }, Palette.Coral), (plain with { SyntheticBoldEm = 1 / 24.0, SyntheticSlantDegrees = 14 }, Palette.Pink),
        ];
        for (var i = 0; i < styles.Length; i++)
        {
            pen.Write("Cabin", new Font(Fonts.Serif, 34, styles[i].Options), styles[i].Color, 347 + i % 2 * 106, 311 + i / 2 * 57, 0.5);
        }
    }

    private static void DrawOnePaint(PictureRecorder recorder)
    {
        var layout = TextLayout.Create("One sunset for all lines", new TextStyle(Fonts.GetDisplay(34, 800)), new TextLayoutOptions { MaxWidth = 190, Alignment = TextAlignment.Center });
        var sunset = new LinearGradient(new(0, 0), new(0, layout.Height), [new(0.1, Palette.Indigo), new(0.55, Palette.Pink), new(0.95, Palette.Amber)]);
        layout.Draw(recorder.CreateTextTarget(sunset), new PointF64(651 - 95, 361 - layout.Height / 2));
    }
}
