using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A poster of letters: a greeting in many scripts, a text around a circle, outlines around a glyph, and a line from thin to black.</summary>
internal sealed class TypographyPage : Page
{
    private static readonly Color s_paper = Color.Parse("#fff3e0");
    private static readonly Color s_ink = Color.Parse("#231942");
    private static readonly Color s_red = Color.Parse("#ff5745");
    private static readonly Color s_blue = Color.Parse("#4a45e0");

    // Each word comes from the font that has its script. The builder finds it
    private static readonly (string Word, string Language)[] s_greetings =
    [
        ("Hello", "English"), ("Привет", "Russian"), ("Γειά σου", "Greek"),
        ("مرحبا", "Arabic"), ("שלום", "Hebrew"), ("გამარჯობა", "Georgian"),
        ("नमस्ते", "Hindi"), ("নমস্কার", "Bengali"), ("வணக்கம்", "Tamil"),
        ("สวัสดี", "Thai"), ("ሰላም", "Amharic"), ("こんにちは", "Japanese"),
        ("你好", "Chinese"), ("Բարև", "Armenian"), ("안녕하세요", "Korean"),
    ];

    private readonly Picture _picture;

    public TypographyPage()
    {
        var recorder = new PictureRecorder();
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        recorder.Draw(CreateAmpersand(builder), Matrix3x2F64.CreateScale(0.95) * Matrix3x2F64.CreateTranslation(200, 200));
        DrawGreetings(recorder, builder);
        DrawWeights(recorder, builder);
        _picture = recorder.Finish();
    }

    public override Color Background => s_paper;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static Picture CreateAmpersand(TextLayoutBuilder builder)
    {
        var recorder = new PictureRecorder();
        var center = PointF64.Zero;
        recorder.FillEllipse(GetCircle(center, 176), s_ink);

        // The outline of a glyph is a path. Wide lines below narrow ones become rings that follow its shape
        var font = new Font(Fonts.Serif, 262, new FontOptions { Variations = [new FontVariation("wght", 800), new FontVariation("opsz", 144)] });
        var glyph = builder.Clear().Append("&", new TextStyle(font)).Build().Runs[0].Glyphs!;
        var outline = new PathBuilder().AddGlyphs(glyph).Build();
        var place = Matrix3x2F64.CreateTranslation(center - outline.Bounds.Center);
        using (recorder.Clip(new RoundedRectF64(GetCircle(center, 134), 134)))
        {
            const int Count = 9;
            for (var i = Count; i > 0; i--)
            {
                recorder.Stroke(outline, new Stroke(i * 15) { Join = LineJoin.Round }, Color.Lerp(Color.Parse("#ff8a3d"), Color.Parse("#5a2fb0"), (i - 1.0) / (Count - 1), ColorInterpolation.Oklab), place);
                recorder.Stroke(outline, new Stroke(i * 15 - 10) { Join = LineJoin.Round }, s_ink, place);
            }
        }
        recorder.StrokeEllipse(GetCircle(center, 154.5), new Stroke(43), s_ink); // The band for the text covers the edge of the clip
        recorder.Fill(outline, s_paper, place);

        // The space between the letters is chosen so that the text ends where it begins
        const double Radius = 149;
        const string Text = "LETTERS FOLLOW ANY PATH  •  EVERY SCRIPT HAS ITS FONT  •  ";
        var style = new TextStyle(Fonts.GetDisplay(15, 600));
        var width = builder.Clear().Append(Text + "|", style).Build().Width - builder.Clear().Append("|", style).Build().Width;
        var layout = builder.Clear().Append(Text, style with { LetterSpacing = (Math.Tau * Radius - width) / Text.Length }).Build();
        var circle = new PathBuilder().ArcAround(center, Radius, -2.2, Math.Tau).Build();
        new CurvedText(layout, new PathMeasure(circle), 0).Draw(recorder, s_paper);
        return recorder.Finish();
    }

    private static void DrawGreetings(PictureRecorder recorder, TextLayoutBuilder builder)
    {
        Color[] colors = [s_red, s_ink, s_blue];
        for (var i = 0; i < s_greetings.Length; i++)
        {
            var (word, language) = s_greetings[i];
            double left = 400 + i % 3 * 112, baseline = 62 + i / 3 * 70;
            var layout = builder.Clear().Append(word, new TextStyle(Fonts.GetSans(25, 700), colors[(i + i / 3) % 3])).Build();

            // All words stand on the same line, whatever the height of their font
            layout.Draw(recorder, new PointF64(left, baseline - layout.Lines[0].Baseline));
            builder.Clear().Append(language, new TextStyle(Fonts.GetSans(9.5, 500), s_ink.WithAlpha(0.6))).Build().Draw(recorder, new PointF64(left + 1, baseline + 10));
        }
    }

    private static void DrawWeights(PictureRecorder recorder, TextLayoutBuilder builder)
    {
        // One text, in which each letter has a weight of its own
        const string Text = "from thin to black";
        builder.Clear();
        for (var i = 0; i < Text.Length; i++)
        {
            var font = new Font(Fonts.Serif, 92, new FontOptions { Variations = [new FontVariation("wght", 100 + 800.0 * i / (Text.Length - 1)), new FontVariation("opsz", 144)] });
            builder.Append(Text.AsSpan(i, 1), new TextStyle(font, s_ink));
        }
        var layout = builder.Build();
        layout.Draw(recorder, new PointF64((Width - layout.Width) / 2, 478 - layout.Lines[0].Baseline));
    }
}
