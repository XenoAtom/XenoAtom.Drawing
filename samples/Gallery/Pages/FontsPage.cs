using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>The heights of a font, its axes, and the features of OpenType.</summary>
internal sealed class FontsPage : Page
{
    private readonly Picture _picture;

    public FontsPage()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 392, 282));
        DrawCard(recorder, new RectF64(408, 84, 768, 282));
        for (var i = 0; i < 4; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i * 188, 298, 172, 172));
        }
        recorder.Draw(Captions.Create("Fonts", "One file has many weights and widths, and other glyphs for special uses",
            ("`FontMetrics`", 212, 258), ("`FontVariation`, `CreateOblique`: the axes of a font", 588, 258),
            ("`tnum`: digits of one width", 118, 446), ("`calt`: glyphs by context", 306, 446), ("`case`: signs for capitals", 494, 446), ("`kern`: pairs move together", 682, 446)));

        using var pen = new TextPen(recorder);
        DrawMetrics(recorder, pen);
        DrawAxes(recorder, pen);
        DrawFeature(recorder, pen, 118, "tnum", "171.40\n88.15\n1,111.00", 17, 1);
        DrawFeature(recorder, pen, 306, "calt", "a -> b\n3 x 4\n<- c", 19, 0);
        DrawFeature(recorder, pen, 494, "case", "(HA)\nA-V\nH:A", 23, 0);
        DrawFeature(recorder, pen, 682, "kern", "AVAV\nVAVA\nLTLT", 25, 0);
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static void DrawMetrics(PictureRecorder recorder, TextPen pen)
    {
        const double Baseline = 201;
        var font = new Font(Fonts.Serif, 100, new FontOptions { Variations = [new FontVariation("wght", 500), new FontVariation("opsz", 14)] });
        var metrics = font.Metrics;
        (string Name, double Y, Color Color)[] lines =
        [
            ("Ascent", Baseline - metrics.Ascent, Palette.Sky), ("CapHeight", Baseline - metrics.CapHeight, Palette.Indigo), ("XHeight", Baseline - metrics.XHeight, Palette.Pink),
            ("Baseline", Baseline, Palette.Coral), ("Descent", Baseline + metrics.Descent, Palette.Amber),
        ];
        pen.Write("Hxgd", font, Palette.Ink, 48, Baseline - metrics.Ascent);
        foreach (var (name, y, color) in lines)
        {
            recorder.FillRect(new RectF64(44, y - 0.5, 312, y + 0.5), color);
            pen.Write(name, Fonts.GetMono(10), Palette.Ink, 318, y - 7);
        }
    }

    private static void DrawAxes(PictureRecorder recorder, TextPen pen)
    {
        string[] names = ["wght", "wdth", "opsz", "SOFT", "slnt"];
        for (var i = 0; i < names.Length; i++)
        {
            pen.Write(names[i], Fonts.GetMono(10.5), Palette.Muted, 428, 100 + i * 31);
        }
        for (var i = 0; i < 9; i++)
        {
            pen.Write("a", Fonts.GetSans(27, 100 + i * 100), Palette.Indigo, 494 + i * 31, 89, 0.5);
        }

        // From left to right, the same word gets wider, finer, softer or leans more
        ReadOnlySpan<double> widths = [62.5, 75, 87.5, 100];
        for (var i = 0; i < widths.Length; i++)
        {
            pen.Write("wide", new Font(Fonts.Sans, 21, new FontOptions { Variations = [new FontVariation("wght", 600), new FontVariation("wdth", widths[i])] }), Palette.Teal, 484 + i * 68 + i * i * 2, 124);
        }
        ReadOnlySpan<double> sizes = [9, 30, 144];
        ReadOnlySpan<double> softness = [0, 50, 100];
        for (var i = 0; i < 3; i++)
        {
            pen.Write("Ragno", new Font(Fonts.Serif, 26, new FontOptions { Variations = [new FontVariation("opsz", sizes[i]), new FontVariation("wght", 400)] }), Palette.Coral, 484 + i * 96, 154);
            pen.Write("Ragno", new Font(Fonts.Serif, 26, new FontOptions { Variations = [new FontVariation("SOFT", softness[i]), new FontVariation("wght", 900), new FontVariation("opsz", 144)] }), Palette.Pink, 484 + i * 96, 185);
        }

        // A collection finds the axis for the slant, whose numbers go down when the letters lean to the right
        var family = FontCollection.FromFaces(Fonts.Casual);
        for (var i = 0; i < 4; i++)
        {
            pen.Write("lean", family.GetFont(Fonts.Casual.FamilyName, 21, FontStyle.CreateOblique(FontWeight.Bold, i * 5)), Palette.Sky, 484 + i * 72, 218);
        }
    }

    /// <summary>Writes some lines without a feature, and the same ones with it.</summary>
    private static void DrawFeature(PictureRecorder recorder, TextPen pen, double center, string feature, string text, double size, double alignment)
    {
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(center + 2, 306, center + 78, 436), 8), Palette.Indigo.WithAlpha(0.08));
        pen.Write("off", Fonts.GetSans(10.5), Palette.Muted, center - 40, 312, 0.5);
        pen.Write("on", Fonts.GetSans(10.5, 700), Palette.Indigo, center + 40, 312, 0.5);
        for (var column = 0; column < 2; column++)
        {
            var font = new Font(Fonts.Inter, size * 0.86, new FontOptions { Variations = [new FontVariation("wght", 500)], Features = [new FontFeature(feature, column)] });
            var x = center + (column == 0 ? -40 : 40) + (alignment == 1 ? 34 : 0);
            var lines = text.Split('\n');
            for (var line = 0; line < lines.Length; line++)
            {
                pen.Write(lines[line], font, column == 0 ? Palette.Muted : Palette.Ink, x, 336 + line * 31, alignment == 1 ? 1 : 0.5);
            }
        }
    }
}
