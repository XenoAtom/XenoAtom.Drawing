# Several styles in one text

```csharp
using var builder = new TextLayoutBuilder(); // keep one for each thread
var normal = new TextStyle(font, Colors.Black);
var bold = normal with { Font = FontCollection.System.GetFont("sans-serif", font.Size, new FontStyle(FontWeight.Bold)) };
var link = normal with { Color = Colors.Teal, Decorations = TextDecorations.Underline };

builder.Clear()
    .Append("Read the ", normal)
    .Append("whole", bold)
    .Append(" story ", normal)
    .Append("here", link);
TextLayout text = builder.Build(new TextLayoutOptions { MaxWidth = 240 });
text.Draw(recorder, new PointF64(20, 40));
```

| `TextStyle` | |
| :--- | :--- |
| `Font`, `Color` | |
| `Decorations` | `Underline`, `Strikethrough`, or both with `\|` |
| `LetterSpacing`, `WordSpacing` | Added to each letter or space, in units |
| `Language` | `"ja"`, `"zh-Hant"`, `"tr"`. Changes shapes and line breaks |

- It is a record class: change a copy with `with`.
- The builder keeps its text after `Build`. Call `Clear()` for the next one.
- Styles may change in the middle of a word. Kerning and Arabic joining go on when only the color differs.
- There is no background color. Draw it below: `layout.GetSelection(range)` gives the rectangles of a range.

```csharp
// A marker behind some words
foreach (RectF64 part in layout.GetSelection(new TextRange(9, 14)))
{
    recorder.FillRoundedRect(new RoundedRectF64(part.Inflate(new InsetsF64(3, 0)), 4), Colors.Yellow, Matrix3x2F64.CreateTranslation(20, 40));
}
layout.Draw(recorder, new PointF64(20, 40));
```

## Icons between words

`AppendInlineBox` keeps a place free. You draw into it:

```csharp
using var builder = new TextLayoutBuilder();
var normal = new TextStyle(font, Colors.Black);
builder
    .Append("Open ", normal)
    .AppendInlineBox(new SizeF64(16, 16), baseline: 13, style: normal) // 13 above the baseline, 3 below
    .Append(" Downloads", normal);
TextLayout withIcon = builder.Build();
var move = Matrix3x2F64.CreateTranslation(20, 80);
withIcon.Draw(recorder, move);
foreach (InlineBox box in withIcon.InlineBoxes)
{
    recorder.DrawImage(icon, box.Bounds, move); // box.Index says which one
}
```

## Links

Keep the ranges of the links when you append (`builder.Length` is the index of the next char), and look at the hit:

```csharp
using var builder = new TextLayoutBuilder();
builder.Append("Read the ", new TextStyle(font, Colors.Black));
int start = builder.Length;
builder.Append("terms", new TextStyle(font, Colors.Teal));
var range = new TextRange(start, builder.Length);

TextHit hit = layout.HitTest(mouse - new SizeF64(20, 40)); // in the coordinates of the layout
bool isOnLink = hit.IsInside && range.Contains(hit.Character.Start);
```
