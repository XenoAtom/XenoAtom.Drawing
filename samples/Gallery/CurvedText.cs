using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery;

/// <summary>A line of text that follows a path. The places of its glyphs are computed once, so drawing it allocates nothing.</summary>
internal sealed class CurvedText
{
    private readonly List<GlyphRun> _runs = [];

    /// <summary>Puts each glyph on the path, and turns it to where the path goes there.</summary>
    /// <param name="text">A text with one line.</param>
    /// <param name="path">What the baseline follows.</param>
    /// <param name="start">Where the text begins, as a length along the path.</param>
    public CurvedText(TextLayout text, PathMeasure path, double start)
    {
        var outline = new PathBuilder();
        foreach (ref readonly var run in text.Runs)
        {
            if (run.Glyphs is not { } glyphs)
            {
                continue;
            }
            var positions = new PointF64[glyphs.Count];
            var rotations = new GlyphRotation[glyphs.Count];
            for (var i = 0; i < glyphs.Count; i++)
            {
                // The middle of a glyph is on the path, and not its left edge. Otherwise wide letters would lean out of a curve
                var left = glyphs.Positions[i].X;
                var right = i + 1 < glyphs.Count ? glyphs.Positions[i + 1].X : run.Left + run.Width;
                var half = (right - left) / 2;
                path.TryGetPoint(start + left + half, out var middle, out var direction);
                positions[i] = middle - direction * half;
                rotations[i] = GlyphRotation.FromDirection(direction);
            }
            var curved = new GlyphRun(glyphs.Source, glyphs.Size, glyphs.Glyphs, positions, rotations);
            _runs.Add(curved);
            outline.AddGlyphs(curved);
        }
        Outline = outline.Build();
    }

    /// <summary>Gets the outlines of all glyphs, for a stroke around the text.</summary>
    public GeometryPath Outline { get; }

    public void Draw(PictureRecorder recorder, Paint paint)
    {
        foreach (var run in _runs)
        {
            recorder.DrawGlyphs(run, paint);
        }
    }
}
