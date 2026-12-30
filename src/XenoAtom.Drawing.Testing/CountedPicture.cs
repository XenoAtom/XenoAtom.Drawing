namespace XenoAtom.Drawing.Testing;

/// <summary>A small picture of which one can count by hand what a renderer has to do.</summary>
public static class CountedPicture
{
    /// <summary>The size for which it is made.</summary>
    public static Size32 Size => new(160, 112);

    /// <summary>Gets how many small glyphs are in it. All are the same letter, at the same place within a pixel.</summary>
    public const int GlyphCount = 3;

    /// <summary>
    /// Creates it: a rectangle, a rounded one, a path, three glyphs, a layer with two rectangles, a blurred layer with one, a backdrop, a rounded clip that cuts a rectangle,
    /// one with a path, and one around everything, which hides nothing.
    /// </summary>
    /// <param name="letters">The outlines of its glyphs.</param>
    public static Picture Create(GlyphSource letters)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(4, 4, 30, 20), Colors.Red);
        recorder.FillRoundedRect(new(new RectF64(36, 4, 60, 20), 4), Colors.Green);
        recorder.Fill(new PathBuilder().AddPolygon(new(70, 4), new(90, 20), new(66, 18)).Build(), Colors.Blue);
        recorder.DrawGlyphs(new GlyphRun(letters, 16, [1u, 1u, 1u], [new(100, 20), new(118, 20), new(136, 20)]), Colors.Black);
        using (recorder.Layer(0.5))
        {
            recorder.FillRect(new(4, 30, 30, 50), Colors.Red);
            recorder.FillRect(new(20, 40, 50, 60), Colors.Green);
        }
        using (recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            recorder.FillRect(new(70, 34, 90, 50), Colors.Red);
        }
        recorder.DrawBackdrop(new RectF64(10, 34, 40, 54), new Backdrop { Blur = 2 });
        using (recorder.Clip(new RoundedRectF64(new RectF64(4, 70, 40, 100), 8)))
        {
            recorder.FillRect(new(0, 66, 30, 90), Colors.Blue);
        }
        using (recorder.Clip(new PathBuilder().AddPolygon(new(60, 70), new(100, 100), new(56, 104)).Build()))
        {
            recorder.FillRect(new(50, 66, 90, 102), Colors.Blue);
        }
        using (recorder.Clip(new RectF64(-10000, -10000, 10000, 10000)))
        {
            recorder.FillRect(new(110, 70, 130, 90), Colors.Teal);
        }
        return recorder.Finish();
    }

    /// <summary>Letters that are ellipses. The first one is empty.</summary>
    public sealed class Letters : GlyphSource
    {
        /// <inheritdoc />
        public override GlyphKind GetKind(uint glyph) => glyph == 0 ? GlyphKind.Empty : GlyphKind.Outline;

        /// <inheritdoc />
        public override RectF64 GetBounds(uint glyph) => new(0, -0.8, 0.7, 0);

        /// <inheritdoc />
        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            builder.AddEllipse(GetBounds(glyph));
            return true;
        }
    }
}
