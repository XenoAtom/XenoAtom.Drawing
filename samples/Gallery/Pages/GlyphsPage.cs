using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>What a program can do with the glyphs of a text: put them on a curve, move them, take their outlines, and make glyphs of its own.</summary>
internal sealed class GlyphsPage : Page
{
    private readonly GeometryPath _hill = new PathBuilder().MoveTo(new(46, 186)).CubicTo(new(86, 128), new(116, 124), new(150, 158)).CubicTo(new(184, 192), new(214, 186), new(254, 134)).Build();
    private readonly CurvedText _curved;
    private readonly GeometryPath _pop;
    private readonly GlyphRun _wave;
    private readonly GeometryPath _stitched;
    private readonly Stroke _stitches = new(1.8) { Dashes = [5, 3.6], Cap = LineCap.Round };
    private readonly GlyphRun _title;
    private readonly GlyphRun _icons;
    private readonly LinearGradient _sunset;
    private readonly LinearGradient _iconPaint = new(new(0, 0), new(200, 0), Palette.Sky, Palette.Pink);

    private readonly Picture _captions = Captions.Create("Glyphs", "A text gives its glyphs, which can also go other ways than on a line",
        ("`GlyphRotation`: along a curve", 149, 246), ("`PathBuilder.AddGlyphs`: outlines", 400, 246), ("`GlyphRun`: other positions", 651, 246),
        ("`Dashes` around letters", 149, 446), ("one gradient for a whole run", 400, 446), ("`GlyphSource`: a font of icons", 651, 446));

    public GlyphsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        const string Words = "over the hills and far away";
        var style = new TextStyle(Fonts.GetDisplay(17, 600));
        var measure = new PathMeasure(_hill);
        var width = builder.Append(Words, style).Build().Width;
        _curved = new CurvedText(builder.Clear().Append(Words, style with { LetterSpacing = (measure.Length - width - 8) / Words.Length }).Build(), measure, 4);

        _pop = CreateOutline("POP", Fonts.GetDisplay(82, 900), new PointF64(396, 158));
        _stitched = CreateOutline("Aa", new Font(Fonts.Serif, 128, new FontOptions { Variations = [new FontVariation("wght", 800), new FontVariation("SOFT", 100)] }), new PointF64(149, 360));

        // The same glyphs as in the layout, at other places
        var glyphs = builder.Clear().Append("bouncing", new TextStyle(Fonts.GetDisplay(43, 750))).Build().Runs[0].Glyphs!;
        var positions = glyphs.Positions.ToArray();
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = new(positions[i].X, 26 - 40 * Math.Abs(Math.Sin(i * Math.Tau / (positions.Length - 1))));
        }
        _wave = new GlyphRun(glyphs.Source, glyphs.Size, glyphs.Glyphs, positions);

        _title = builder.Clear().Append("Sunset", new TextStyle(Fonts.GetDisplay(60, 800))).Build().Runs[0].Glyphs!;
        _sunset = new LinearGradient(_title.Bounds.TopLeft, _title.Bounds.BottomLeft, [new(0, Palette.Indigo), new(0.55, Palette.Pink), new(1, Palette.Amber)]);
        _icons = CreateIcons();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 6; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 3 * 251, 84 + i / 3 * 200, 234, 186));
        }
        recorder.Draw(_captions);

        recorder.Stroke(_hill, new Stroke(3) { Cap = LineCap.Round }, Palette.Teal.WithAlpha(0.5), Matrix3x2F64.CreateTranslation(0, 7));
        _curved.Draw(recorder, Palette.Ink);

        // Many copies below each other give the letters a side
        for (var i = 14; i > 0; i--)
        {
            recorder.Stroke(_pop, new Stroke(5) { Join = LineJoin.Round }, i == 14 ? Palette.Ink : Palette.Indigo, Matrix3x2F64.CreateTranslation(i * 0.75, i * 0.9));
        }
        recorder.Stroke(_pop, new Stroke(7) { Join = LineJoin.Round }, Palette.Ink);
        recorder.Fill(_pop, Palette.Amber);

        var bounds = _wave.Bounds;
        recorder.FillEllipse(RectF64.FromSize(560, 214, 182, 8), Palette.Line);
        recorder.DrawGlyphs(_wave, Palette.Coral, Matrix3x2F64.CreateTranslation(651 - bounds.Center.X, 176));

        recorder.Fill(_stitched, Color.Parse("#ffd9a0"));
        StrokeOutside(recorder, _stitched, _stitches, Color.Parse("#a8512b"));

        var title = _title.Bounds;
        recorder.DrawGlyphs(_title, _sunset, Matrix3x2F64.CreateTranslation(400 - title.Center.X, 364 - title.Center.Y));

        recorder.DrawGlyphs(_icons, _iconPaint, Matrix3x2F64.CreateTranslation(551, 306));
    }

    private static GeometryPath CreateOutline(string text, Font font, PointF64 center)
    {
        var layout = TextLayout.Create(text, new TextStyle(font));
        var outline = new PathBuilder().AddGlyphs(layout.Runs[0].Glyphs!).Build();
        return outline.Transform(Matrix3x2F64.CreateTranslation(center - outline.Bounds.Center));
    }

    /// <summary>Creates one run with icons: a large one, and small ones beside it.</summary>
    private static GlyphRun CreateIcons()
    {
        var font = new IconFont(
        [
            GeometryPath.Parse("M12 2.5a6 6 0 0 0-6 6V14l-2 3.5h16L18 14V8.5a6 6 0 0 0-6-6zM9.5 19a2.5 2.5 0 0 0 5 0z"),
            GeometryPath.Parse("M12 21C5 15.5 2 12 2 8.2A5.2 5.2 0 0 1 12 6A5.2 5.2 0 0 1 22 8.2C22 12 19 15.5 12 21Z"),
            GeometryPath.Parse("M7 19a5 5 0 0 1-.6-10A6.5 6.5 0 0 1 18.8 10 4.5 4.5 0 0 1 18.5 19z"),
            GeometryPath.Parse("M12 2l3 6.6 7.2.8-5.4 4.8 1.6 7.1L12 17.6l-6.4 3.7 1.6-7.1L1.8 9.4 9 8.6z"),
            GeometryPath.Parse("M20.5 14.2A9 9 0 1 1 9.8 3.5a7 7 0 0 0 10.7 10.7z"),
            GeometryPath.Parse("M13.5 1.5 4 14h6.5L9 22.5 20 9.5h-7z"),
            GeometryPath.Parse("M3 11.5 12 4l9 7.5V20a1 1 0 0 1-1 1h-5.5v-6h-5v6H4a1 1 0 0 1-1-1z"),
            GeometryPath.Parse("M8 5.5v11a3.2 3.2 0 1 0 2 3V9l9-2v7.5a3.2 3.2 0 1 0 2 3V3z"),
        ]);
        var glyphs = new uint[8];
        var positions = new PointF64[8];
        for (var i = 0; i < glyphs.Length; i++)
        {
            glyphs[i] = (uint)i;
            positions[i] = new(i % 4 * 53, i / 4 * 64);
        }
        return new GlyphRun(font, size: 1.75, glyphs, positions);
    }

    /// <summary>A font whose glyphs are icons, in a square of 24 units with the origin at its top left corner.</summary>
    private sealed class IconFont(GeometryPath[] icons) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => glyph < icons.Length ? GlyphKind.Outline : GlyphKind.Empty;

        public override RectF64 GetBounds(uint glyph) => glyph < icons.Length ? icons[glyph].Bounds : default;

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            if (glyph >= icons.Length)
            {
                return false;
            }
            builder.AddPath(icons[glyph]);
            return true;
        }
    }
}
