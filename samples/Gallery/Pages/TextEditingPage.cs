using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>What an editor asks a layout: the place of the caret, the rectangles of a selection, and the character at a point.</summary>
internal sealed class TextEditingPage : Page
{
    private static readonly Color s_selection = Color.Parse("#c9cbff");
    private static readonly GeometryPath s_pointer = GeometryPath.Parse("M0 0V17L4.2 13.2 7 19.6 10 18.3 7.2 12H13z");

    private readonly Picture _picture;

    public TextEditingPage()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 768, 290));
        for (var i = 0; i < 4; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i * 188, 304, 172, 166));
        }
        recorder.Draw(Captions.Create("Carets and selections", "A layout knows the place of each character, for an editor and for the mouse",
            ("`GetSelection` gives a rectangle for each line, and `GetCaret` the place of the caret", 400, 266),
            ("`GetWord`", 118, 446), ("`HitTest`", 306, 446), ("one selection, two directions", 494, 446), ("carets in a ligature", 682, 446)));

        DrawLetter(recorder);
        DrawWord(recorder);
        DrawHit(recorder);
        DrawDirections(recorder);
        DrawLigature(recorder);
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static void DrawLetter(PictureRecorder recorder)
    {
        const string Text = "The keeper of the lighthouse wrote a letter every night, and threw it into the sea in a bottle in the morning. Nobody knows how many there were. But after forty years, one of them came back with an answer.";
        var font = new Font(Fonts.Serif, 22, new FontOptions { Variations = [new FontVariation("wght", 400), new FontVariation("opsz", 22)] });
        var layout = TextLayout.Create(Text, new TextStyle(font, Palette.Ink), new TextLayoutOptions { MaxWidth = 660, LineHeight = 34 });
        var place = Matrix3x2F64.CreateTranslation(70, 104);

        var range = new TextRange(Text.IndexOf("wrote", StringComparison.Ordinal), Text.IndexOf(" how many", StringComparison.Ordinal));
        foreach (var part in layout.GetSelection(range))
        {
            recorder.FillRoundedRect(new RoundedRectF64(part, 3), s_selection, place);
        }
        layout.Draw(recorder, place);

        // Two handles, as on a phone, and the caret at the end of the selection
        var start = layout.GetCaret(new TextPosition(range.Start), 2);
        var end = layout.GetCaret(new TextPosition(range.End), 2);
        recorder.FillRect(start, Palette.Indigo, place);
        recorder.FillRect(end, Palette.Indigo, place);
        recorder.FillEllipse(GetCircle(new(start.Center.X, start.Top - 3), 5), Palette.Indigo, place);
        recorder.FillEllipse(GetCircle(new(end.Center.X, end.Bottom + 3), 5), Palette.Indigo, place);
    }

    private static void DrawWord(PictureRecorder recorder)
    {
        const string Text = "A double click\nselects a word,\nwherever it is.";
        var layout = CreateText(Text);
        var word = layout.GetWord(Text.IndexOf("word", StringComparison.Ordinal) + 1);
        var place = Matrix3x2F64.CreateTranslation(52, 328);
        var bounds = layout.GetSelection(word)[0];
        recorder.FillRoundedRect(new RoundedRectF64(bounds, 3), s_selection, place);
        layout.Draw(recorder, place);
        DrawPointer(recorder, bounds.Center, place);
    }

    private static void DrawHit(PictureRecorder recorder)
    {
        var layout = CreateText("The caret goes\nto the nearest\ncharacter.");
        var place = Matrix3x2F64.CreateTranslation(240, 328);

        // Right of the end of the last line
        PointF64 point = new(112, 74);
        var hit = layout.HitTest(point);
        var caret = layout.GetCaret(hit.Position, 2);
        layout.Draw(recorder, place);
        recorder.FillRect(caret, Palette.Coral, place);
        recorder.StrokeLine(new(caret.Right + 4, point.Y), point, new Stroke(1.5) { Dashes = [0, 4], Cap = LineCap.Round }, Palette.Coral, place);
        DrawPointer(recorder, point, place);
    }

    private static void DrawDirections(PictureRecorder recorder)
    {
        // The characters of a selection follow each other in the text, but not on the screen
        const string Text = "say שלום עולם\nto all of them";
        var layout = CreateText(Text);
        var place = Matrix3x2F64.CreateTranslation(428, 340);
        foreach (var part in layout.GetSelection(new TextRange(1, Text.IndexOf(' ', 5))))
        {
            recorder.FillRoundedRect(new RoundedRectF64(part, 3), s_selection, place);
        }
        layout.Draw(recorder, place);
    }

    private static void DrawLigature(PictureRecorder recorder)
    {
        // The letters ffi are one glyph, which has carets in it
        var layout = TextLayout.Create("office", new TextStyle(Fonts.GetSans(47, 450), Palette.Ink));
        var place = Matrix3x2F64.CreateTranslation(682 - layout.Width / 2, 336);
        layout.Draw(recorder, place);
        for (var i = 0; i <= layout.Text.Length; i++)
        {
            var caret = layout.GetCaret(new TextPosition(i), 1.5);
            recorder.FillRect(new RectF64(caret.Left, caret.Top + 8, caret.Right, caret.Bottom + 8), Palette.Coral, place);
        }
    }

    private static TextLayout CreateText(string text)
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        return builder.Append(text, new TextStyle(Fonts.GetSans(16, 500), Palette.Ink)).Build(new TextLayoutOptions { LineHeight = 30 });
    }

    private static void DrawPointer(PictureRecorder recorder, PointF64 point, in Matrix3x2F64 place)
    {
        var move = Matrix3x2F64.CreateTranslation(point.X, point.Y) * place;
        recorder.Stroke(s_pointer, new Stroke(2.5) { Join = LineJoin.Round }, Colors.White, move);
        recorder.Fill(s_pointer, Palette.Ink, move);
    }
}
