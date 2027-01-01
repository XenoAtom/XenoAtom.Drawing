# Shape text without a layout

`TextShaper` turns a piece of text with **one font, one direction and one script** into glyphs. Use it for an engine of your own. For a label, `TextLayout` does all of this.

```csharp
using var shaper = new TextShaper(); // keep one per thread: it remembers what it shaped
string text = "Save as…";
ShapedText label = shaper.Shape(text, new TextRange(0, text.Length), font, default);
recorder.DrawGlyphs(label.CreateRun(new PointF64(20, 40)), Colors.Black); // the left end of the baseline
double next = 20 + label.Advance;
```

Give `Shape` the **whole paragraph** and a range in it, so that letters join over the edges of the range. Split only between whole characters.

| `ShapedText` | |
| :--- | :--- |
| `Advance` | Distance to the next piece |
| `CreateRun(origin)` | Glyphs to draw. With a list of advances for your own spacing |
| `CopyAdvances(span)` | The width of each `char` of the range. Measure lines with the sum |
| `GetOffset(index)` | x of a caret, also inside a ligature |
| `GetGlyphRange(part)` | Start and count of the glyphs of a part, for `GlyphRun.Slice` |
| `GetAdvance(part)` | The width of a part |
| `CanCutAt(index)` | Whether a cut there changes nothing |
| `HasMissingGlyphs`, `TryFindMissing(start, out range)` | For fallback |

`shaper.Cut(shaped, part)` gives the piece for a part, and shapes again where that is needed. The width can change, so measure after a cut.

`ShapingOptions` has `Direction`, `Script`, `Language` and `IsVertical`. Features for a part of the text go into the last argument of `Shape`, as `TextFeature`.

## Fallback

```csharp
static List<ShapedText> ShapeWithFallback(TextShaper shaper, string text, Font font)
{
    var pieces = new List<ShapedText>();
    ShapedText all = shaper.Shape(text, new TextRange(0, text.Length), font, default);
    var start = 0;
    while (all.TryFindMissing(start, out TextRange missing))
    {
        if (start < missing.Start)
        {
            pieces.Add(shaper.Cut(all, new TextRange(start, missing.Start)));
        }
        for (int place = missing.Start, length; place < missing.End; place += length)
        {
            FontCollection.System.TryGetFallback(text.AsSpan(place, missing.End - place), font.Size, font.Style, null, out Font? other, out length);
            pieces.Add(shaper.Shape(text, new TextRange(place, place + length), other ?? font, default));
        }
        start = missing.End;
    }
    if (start < text.Length)
    {
        pieces.Add(shaper.Cut(all, new TextRange(start, text.Length)));
    }
    return pieces;
}
```

## Two colors in one word

Shape once. Split the run by glyphs, and give each part its color:

```csharp
using var shaper = new TextShaper();
ShapedText label = shaper.Shape("Drawing", new TextRange(0, 7), font, default);
GlyphRun run = label.CreateRun(new PointF64(20, 40));
var (first, count) = label.GetGlyphRange(new TextRange(0, 4));
recorder.DrawGlyphs(run.Slice(first, count), Colors.Crimson);
```

A ligature belongs only to the part where its text starts. To color its halves, draw the whole run twice, each time with a clip that ends or begins at `GetOffset(index)`.
