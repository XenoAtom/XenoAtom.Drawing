using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Emoji, from a font with gradients and from one with bitmaps.</summary>
internal sealed class ColorFontsPage : Page
{
    // A thumb with two colors of skin, a family, a flag and two keys: each one has several characters
    private const string Row = "👍👍🏻👍🏿👨‍👩‍👧🇫🇷1️⃣#️⃣";

    private readonly TextLayout _large;
    private readonly TextLayout _row;
    private readonly TextLayout _bitmaps;
    private readonly TextLayout _sentence;
    private readonly GlyphRun _thumb;
    private readonly Picture _captions = Captions.Create("Color fonts",
        ("Layers and gradients (COLR), 200 units", 168, 330), ("COLR, 56 units", 528, 158), ("Bitmaps (CBDT), 56 units", 528, 258), ("Each step is more transparent", 528, 358));

    public ColorFontsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        _large = builder.Append("😀", new TextStyle(new Font(Fonts.Emoji, 200))).Build();
        _row = builder.Clear().Append(Row, new TextStyle(new Font(Fonts.Emoji, 56))).Build();
        _thumb = _row.Runs[0].Glyphs!.Slice(0, 1);
        _bitmaps = builder.Clear().Append(Row, new TextStyle(new Font(Fonts.EmojiBitmaps, 56))).Build();

        // A text finds the emoji in the collection of its builder
        _sentence = builder.Clear().Append("Emoji 😀 stand in a text ❤️ like letters 👍 and have its size.", new TextStyle(Fonts.GetSans(24), Color.Parse("#1f2937"))).Build();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        _large.Draw(recorder, new PointF64(168 - _large.Width / 2, 200 - _large.Height / 2));
        _row.Draw(recorder, new PointF64(528 - _row.Width / 2, 84));
        _bitmaps.Draw(recorder, new PointF64(528 - _bitmaps.Width / 2, 184));

        // The paint of the text has no effect on the colors of an emoji, but its opacity has one
        for (var i = 0; i < 7; i++)
        {
            recorder.DrawGlyphs(_thumb, Colors.Black.WithAlpha(1 - i * 0.15f), Matrix3x2F64.CreateTranslation(528 - _row.Width / 2 + i * _row.Width / 7, 284));
        }

        _sentence.Draw(recorder, new PointF64(400 - _sentence.Width / 2, 412));
    }
}
