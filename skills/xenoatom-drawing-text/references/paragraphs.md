# Paragraphs

```csharp
var paragraph = TextLayout.Create(
    "A table for two by the window, with a view of the sea.",
    new TextStyle(font, Colors.Black),
    new TextLayoutOptions
    {
        MaxWidth = card.Width,
        Alignment = TextAlignment.Center,
        MaxLines = 2,
        Ellipsis = "…",
    });
paragraph.Draw(recorder, card.TopLeft);
```

| `TextLayoutOptions` | | Default |
| :--- | :--- | :--- |
| `MaxWidth` | Where lines wrap, and the space for the alignment | No limit |
| `Wrapping` | `Wrap` splits a word that is longer than a line, `WrapWholeWords` lets it stick out, `NoWrap` keeps one line | `Wrap` |
| `Alignment` | `Start`, `End`, `Left`, `Center`, `Right`, `Justify` | `Start` |
| `MaxLines` | Hides the other lines | No limit |
| `Ellipsis` | Text at the end when something is hidden. None without it | none |
| `LineHeight` | The height of each line, in units | From the fonts |
| `TabWidth` | Distance of tab stops | Eight spaces |
| `Direction` | `Automatic`, `LeftToRight`, `RightToLeft` | `Automatic` |
| `Segmenter` | Words of Thai, Lao, Khmer, Burmese | none |
| `IncludeTextInGlyphs` | Keeps the text in the picture, for exporters | `false` |

- `\n` starts a new line, and a new paragraph for the alignment.
- `Start` is the left for English and the right for Hebrew and Arabic. `Left` is always left.
- `Justify` does not stretch the last line.
- The options never change. Keep them, and vary them with an initializer.

## One line with an ellipsis

```csharp
private static readonly TextLayoutOptions s_label = new() { MaxWidth = 180, Wrapping = TextWrapping.NoWrap, Ellipsis = "…" };

TextLayout CreateLabel(string text, TextStyle style) => TextLayout.Create(text, style, s_label);
```

`layout.IsTruncated` tells whether to show a tooltip. `layout.Text` still has everything.

## Lines

```csharp
foreach (TextLine line in layout.Lines)
{
    TextRange range = line.Range;       // chars of the text, with the line break
    double baseline = line.Baseline;    // from the top of the layout
    RectF64 bounds = line.Bounds;       // place and size in the layout
}
```

For space between paragraphs, make one layout for each and add to y:

```csharp
double y = card.Top;
foreach (string part in new[] { "First.", "Second." })
{
    var block = TextLayout.Create(part, new TextStyle(font), new TextLayoutOptions { MaxWidth = card.Width });
    block.Draw(recorder, new PointF64(card.Left, y));
    y += block.Height + 12;
}
```

This is also faster for long texts: only the changed paragraph is laid out again, and only the visible ones are drawn.
