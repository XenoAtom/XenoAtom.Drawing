# Vertical text

`TextLayout` writes only horizontal lines. For a column of Japanese or Chinese, shape pieces with `IsVertical`:

```csharp
string column = "縦書きの「スーパー」とEnglish";
var isUpright = new bool[column.Length];
TextAnalysis.GetUprights(column, isUpright); // false for Latin words, which lie on their side

using var shaper = new TextShaper();
double middle = 100, y = 20; // the column is centered at x = 100
for (int start = 0, end; start < column.Length; start = end)
{
    end = start + 1;
    while (end < column.Length && isUpright[end] == isUpright[start])
    {
        end++;
    }
    ShapedText piece = shaper.Shape(column, new TextRange(start, end), font, new ShapingOptions { IsVertical = isUpright[start] });
    if (piece.IsVertical)
    {
        recorder.DrawGlyphs(piece.CreateRun(new PointF64(middle, y)), Colors.Black);
    }
    else
    {
        double baseline = middle - (font.Metrics.Ascent - font.Metrics.Descent) / 2;
        recorder.DrawGlyphs(
            piece.CreateRun(default),
            Colors.Black,
            Matrix3x2F64.CreateRotation(Math.PI / 2) * Matrix3x2F64.CreateTranslation(baseline, y));
    }
    y += piece.Advance; // goes down
}
```

- The origin of a vertical piece is the **middle** of the column at its top. The one of a horizontal piece is the left end of the baseline.
- The font needs the characters: take a Japanese or Chinese family, or look for a fallback as in [shaping.md](shaping.md). A piece must have one font.
- Brackets and long marks get their vertical forms from the font, when the piece is shaped with `IsVertical`.
- `font.VerticalMetrics` has `Ascent` and `Descent` to the right and left of the middle, and `LineHeight` as the distance of columns.
- Columns go from the right to the left: `middle -= font.VerticalMetrics.LineHeight`.
- Break columns with `TextAnalysis.GetBoundaries` as for lines. For Japanese set `LineBreakOptions.Strictness`.
- Short numbers that stand upright in one cell: shape them horizontally, and center them on the column.
