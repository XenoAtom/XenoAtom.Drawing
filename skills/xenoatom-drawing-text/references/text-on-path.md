# Text on a path

Lay out one line, then place each glyph at its distance along the path:

```csharp
static List<(GlyphRun Run, Color Color)> Bend(TextLayout layout, PathMeasure measure, double start)
{
    var result = new List<(GlyphRun, Color)>();
    double baseline = layout.Lines[0].Baseline;
    foreach (TextRun run in layout.Runs)
    {
        if (run.Glyphs is not { } glyphs)
        {
            continue; // an inline box
        }
        var positions = new PointF64[glyphs.Count];
        var rotations = new GlyphRotation[glyphs.Count];
        for (var i = 0; i < glyphs.Count; i++)
        {
            PointF64 p = glyphs.Positions[i];
            double distance = start + p.X;
            if (distance < 0 || distance > measure.Length || !measure.TryGetPoint(distance, out PointF64 point, out SizeF64 direction))
            {
                positions[i] = new PointF64(double.NaN, double.NaN); // not drawn
                continue;
            }
            double down = p.Y - baseline; // keeps accents over their letters
            positions[i] = point + new SizeF64(-direction.Height * down, direction.Width * down);
            rotations[i] = GlyphRotation.FromDirection(direction);
        }
        result.Add((new GlyphRun(glyphs.Source, glyphs.Size, glyphs.Glyphs, positions, rotations), run.Style.Color));
    }
    return result;
}
```

Keep the result while text and path stay the same, and draw it:

```csharp
// Along the upper half of a circle, centered
GeometryPath arc = new PathBuilder().ArcAround(new(150, 150), 100, Math.PI, Math.PI).Build();
var measure = new PathMeasure(arc);
var curved = Bend(layout, measure, (measure.Length - layout.Width) / 2);
foreach (var (run, color) in curved)
{
    recorder.DrawGlyphs(run, color);
}

static List<(GlyphRun Run, Color Color)> Bend(TextLayout layout, PathMeasure measure, double start) => []; // the method above
```

- The text stands on the left side of the direction of the path: outside of a circle that goes clockwise. For text at the bottom that reads from left to right, let the arc go the other way, and move the letters by the height of the capitals.
- To lift the text off a line, subtract a distance from `down`.
- On a tight curve, add `LetterSpacing` to the style, because the feet of the letters touch.
- Turn by the direction at the middle of a glyph for a better look: take the point at `distance + advance / 2` for the direction.
- Joined scripts such as Arabic show gaps on a curve.
