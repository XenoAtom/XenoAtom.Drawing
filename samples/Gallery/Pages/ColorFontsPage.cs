using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Emoji, from a font with gradients and from one with bitmaps.</summary>
internal sealed class ColorFontsPage : Page
{
    // Two colors of skin, a family, a flag and two keys: each one has several characters
    private const string Row = "👍👍🏻👍🏿👨‍👩‍👧🇫🇷1️⃣#️⃣";

    private static readonly double[] s_sizes = [14, 20, 30, 44, 62];

    private readonly TextLayout _large;
    private readonly TextLayout _row;
    private readonly TextLayout _bitmaps;
    private readonly TextLayout _pictures;
    private readonly TextLayout _sentence;
    private readonly TextLayout[] _steps;
    private readonly GlyphRun _rocket;
    private readonly Picture _captions = Captions.Create("Color fonts", "Glyphs with layers, gradients and bitmaps, in any size and in the middle of a text",
        ("a font with gradients: `COLR`", 149, 296), ("skin tones, a family, a flag and keys: `COLR`", 526, 142), ("the same from bitmaps: `CBDT`", 526, 211), ("sharp in each size", 526, 341),
        ("the opacity of the paint: 1 to 0.1", 149, 446), ("they come from the fallback of the text", 526, 443));

    public ColorFontsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        _large = Create("🦊", 178);
        _row = Create(Row, 37);
        _bitmaps = builder.Clear().Append(Row, new TextStyle(new Font(Fonts.EmojiBitmaps, 37))).Build();
        _pictures = Create("🚀", 44);
        _rocket = _pictures.Runs[0].Glyphs!;
        _steps = Array.ConvertAll(s_sizes, size => Create("🐙", size));

        // The font has no emoji, so the builder takes them from its collection
        _sentence = builder.Clear().Append("Good morning 🌻 ☕ The boat 🐳 leaves at nine, and there is a party 🎉 with music 🎸 in the evening 🌙", new TextStyle(Fonts.GetSans(17, 500), Palette.Ink))
            .Build(new TextLayoutOptions { MaxWidth = 440, LineHeight = 27 });

        TextLayout Create(string text, double size) => builder.Clear().Append(text, new TextStyle(new Font(Fonts.Emoji, size))).Build();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        DrawCard(recorder, new RectF64(32, 84, 266, 320));
        DrawCard(recorder, new RectF64(284, 84, 768, 236));
        DrawCard(recorder, new RectF64(284, 252, 768, 364));
        DrawCard(recorder, new RectF64(32, 336, 266, 470));
        DrawCard(recorder, new RectF64(284, 380, 768, 470));
        recorder.Draw(_captions);

        _large.Draw(recorder, new PointF64(149 - _large.Width / 2, 188 - _large.Height / 2));
        _row.Draw(recorder, new PointF64(526 - _row.Width / 2, 116 - _row.Height / 2));
        _bitmaps.Draw(recorder, new PointF64(526 - _bitmaps.Width / 2, 186 - _bitmaps.Height / 2));

        var left = 360.0;
        foreach (var step in _steps)
        {
            step.Draw(recorder, new PointF64(left, 297 - step.Height / 2));
            left += step.Width + 26;
        }

        // The paint of the text has no effect on the colors of an emoji, but its opacity has one
        for (var i = 0; i < 6; i++)
        {
            recorder.DrawGlyphs(_rocket, Colors.Black.WithAlpha(1 - i * 0.18), Matrix3x2F64.CreateTranslation(149 - _pictures.Width / 2 + (i - 2.5) * 32, 372));
        }

        _sentence.Draw(recorder, new PointF64(526 - _sentence.Width / 2, 385));
    }
}
