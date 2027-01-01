# Break lines yourself

For text around floats, columns, or an editor with its own line model. If each line has the same width, take a `TextLayout`.

| Step | Call |
| :--- | :--- |
| 1. Directions of the paragraph | `TextAnalysis.GetLevels(text, direction, levels)`: one byte per `char`. Odd is right to left |
| 2. Scripts | `TextAnalysis.GetScripts(text, scripts)` |
| 3. Places for breaks and carets | `TextAnalysis.GetBoundaries(text, TextBoundaries.Line, places)`, with `text.Length + 1` places. Also sets `Character` and `MandatoryLine` |
| 4. Pieces with one font, level and script | `shaper.Shape(text, range, font, new ShapingOptions { Direction = TextAnalysis.GetDirection(level), Script = script })` |
| 5. Missing characters | `TryFindMissing` and `FontCollection.TryGetFallback`, as in [shaping.md](shaping.md) |
| 6. Measure | `CopyAdvances` of each piece into one array for the paragraph |
| 7. Choose the end of a line | The last place with `Line` where the sum fits, without the spaces at the end |
| 8. Cut the pieces | `shaper.Cut(piece, part)`, then check the width again |
| 9. Order on the screen | `TextAnalysis.GetVisualOrder(levelsOfThePieces, order)` |
| 10. Draw | `piece.CreateRun(new PointF64(x, baseline))`, then `x += piece.Advance` |

The short form, for text in one font and from left to right:

```csharp
using var shaper = new TextShaper();
string text = "Some words that have to be broken into lines of different widths.";
ShapedText all = shaper.Shape(text, new TextRange(0, text.Length), font, default);
var advances = new double[text.Length];
all.CopyAdvances(advances);
var places = new TextBoundaries[text.Length + 1];
TextAnalysis.GetBoundaries(text, TextBoundaries.Line, places);

double y = font.Metrics.Ascent;
for (int start = 0, line = 0; start < text.Length; line++)
{
    double maximum = line < 2 ? 120 : 240; // beside a float, then the whole width
    double x = 0, width = 0;
    int end = start;
    for (int i = start; i < text.Length; i++)
    {
        x += advances[i];
        width = char.IsWhiteSpace(text[i]) ? width : x; // spaces at the end may hang over
        if (width > maximum && end > start)
        {
            break;
        }
        if ((places[i + 1] & TextBoundaries.Line) != 0 || i + 1 == text.Length)
        {
            end = i + 1;
            if ((places[i + 1] & TextBoundaries.MandatoryLine) != 0)
            {
                break;
            }
        }
    }
    int content = start + text.AsSpan(start, end - start).TrimEnd().Length;
    if (content > start)
    {
        recorder.DrawGlyphs(shaper.Cut(all, new TextRange(start, content)).CreateRun(new PointF64(0, y)), Colors.Black);
    }
    y += font.Metrics.LineHeight;
    start = end;
}
```

- A word longer than the line sticks out here. To split it, look for `TextBoundaries.Character`.
- Rules for breaks: pass `LineBreakOptions` with `Strictness`, `WordBreak`, `Language` and `Segmenter`.
- If the spaces at the end of a line are drawn or selected, call `ApplyLineRules` on the levels of the line first.
- Selection: `GetOffset(from)` and `GetOffset(to)` of each piece in the line. The smaller one is the left side, also for Hebrew.
- Justify: give `CreateRun` a list of advances with the additional space.

The whole version with two directions, fallback, selection and caret is on [Your own text engine](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/text-lines.md), in the section "A paragraph".
