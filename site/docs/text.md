---
title: Text
---
# Text

A `TextLayout` measures your text, breaks it into lines and draws it at the point you give.

```csharp
var font = FontCollection.System.GetFont("sans-serif", 24);
var label = TextLayout.Create("New message", new TextStyle(font, Colors.Teal));
label.Draw(recorder, new PointF64(20, 40));
```

The point is the top left corner of the layout. To put the first line on a baseline at 40, use `40 - label.Lines[0].Baseline` for y.

You need `XenoAtom.Drawing.Text` for the layout and [fonts](fonts.md), and `XenoAtom.Drawing` for the recorder. Keep the layout while the text, styles and width stay the same. Several threads can draw it.

## A paragraph

```csharp
var paragraph = TextLayout.Create("A table for two by the window, with a view of the sea.",
    new TextStyle(font), new TextLayoutOptions
    {
        MaxWidth = 240,
        Alignment = TextAlignment.Center,
        MaxLines = 2,
        Ellipsis = "…",
    });
paragraph.Draw(recorder, new PointF64(20, 40));
```

`MaxWidth` sets the space for the lines. Without it, only a line break in the text starts a new line.

| `Wrapping` | What happens when a word does not fit |
| :--- | :--- |
| `Wrap`, the default | Move it to the next line. Split it if it is longer than a whole line |
| `WrapWholeWords` | Move it to the next line and let it stick out if it has to |
| `NoWrap` | Keep it on this line |

Use `NoWrap` and `Ellipsis` for a long label. The ellipsis also appears on the last line when `MaxLines` hides more text. `IsTruncated` tells you whether any text is hidden. `Text` keeps it all.

![A poem with four alignments and a different line height, long words, an ellipsis, pictures between words and a table with tabs](../img/gallery/text-layout.png)

- `Start` aligns a paragraph on the left, or on the right for a paragraph that reads from right to left. `End` takes the other side.
- `Left`, `Center` and `Right` keep the same place in both directions. Set `Direction` if you know which way a paragraph reads.
- `Justify` widens the spaces between words. The last line stays at the start.
- `LineHeight` gives the lines the same height, unless an inline box needs more room. By default, the fonts of each line decide its height.
- `TabWidth` sets the distance between tab stops. The default is eight spaces of the first font.

### Words without spaces

For Thai, Lao, Khmer and Burmese, add `XenoAtom.Drawing.Text.Words`. Its dictionaries help the layout wrap at word boundaries and select a word on a double click.

```csharp
var options = new TextLayoutOptions
{
    MaxWidth = 320,
    Segmenter = DictionaryWordSegmenter.Shared,
};
```

## Several styles and an icon

```csharp
using var builder = new TextLayoutBuilder();
var normal = new TextStyle(font);
var link = normal with { Color = Colors.Teal, Decorations = TextDecorations.Underline };
builder.Append("Open ", normal)
       .AppendInlineBox(new SizeF64(16, 16), baseline: 14, style: normal)
       .Append(" Downloads", link);

var options = new TextLayoutOptions { MaxWidth = 240 };
SizeF64 size = builder.Measure(options);
var layout = builder.Build(options);

var move = Matrix3x2F64.CreateTranslation(20, 40);
layout.Draw(recorder, move);
foreach (var box in layout.InlineBoxes)
{
    recorder.DrawImage(icon, box.Bounds, move);
}
```

`AppendInlineBox` reserves space. You draw the icon with the same matrix as the text. Here the bottom of the icon falls two units below the baseline.

Set `LetterSpacing` and `WordSpacing` on a style to spread the letters or words apart. Set `Language` when you know it. The same character can look different in Japanese (`ja`) and traditional Chinese (`zh-Hant`).

### Measure before you draw

Try several widths with `Measure`, then call `Build` once at the width you want. Both give the same size. Call `Clear` to start another text. Use a builder on one thread at a time.

`Width` is the width of the longest line, without spaces at the end. `Height` includes all the lines. Here is how to center a label on a button.

```csharp
var x = card.Left + (card.Width - layout.Width) / 2;
var y = card.Top + (card.Height - layout.Height) / 2;
layout.Draw(recorder, new PointF64(x, y));
```

## Other colors

Change the color when you draw, for example when a button is disabled. Emoji keep their colors.

```csharp
layout.Draw(recorder, new PointF64(20, 40), Colors.Gray);
```

For a [gradient or an image](paints.md), give the recorder a paint in the coordinates of the layout.

```csharp
var sunset = new LinearGradient(
    new(0, 0),
    new(layout.Width, 0),
    Colors.DeepPink,
    Colors.Orange);
layout.Draw(recorder.CreateTextTarget(sunset), new PointF64(20, 40));
```

For a stroke around the letters or a [clip](drawing.md), use the outlines. A glyph that has only a bitmap adds nothing.

```csharp
var path = new PathBuilder();
layout.AddOutline(path);
var stroke = new Stroke(2) { Join = LineJoin.Round };
recorder.Stroke(path.Build(), stroke, Colors.Black, Matrix3x2F64.CreateTranslation(20, 40));
```

## Text that changes often

A counter or a live value needs new lines each time. Fill the same `ReusableTextLayout` instead of making a `TextLayout`.

```csharp
using var builder = new TextLayoutBuilder(cacheBudget: 64 * 1024);
var style = new TextStyle(font);
var label = new ReusableTextLayout();

void ShowClicks(int clicks)
{
    Span<char> text = stackalloc char[32];
    text.TryWrite($"Clicked {clicks} times", out var length);
    builder.Clear().Append(text[..length], style).Build(TextLayoutOptions.Default, label);
    label.Draw(recorder, new PointF64(20, 40));
}
```

- **It allocates nothing** once the builder and the layout have had texts of this length. The cache of the builder has to fill up first, so give it a small `cacheBudget`.
- **A recorder copies the glyphs.** You can fill the layout again at once, also while another thread draws the last recording.
- **Both share `TextLayoutBase`.** A method that takes `TextLayoutBase` can measure, hit-test, outline and draw either a `TextLayout` or a `ReusableTextLayout` through one code path. Only `TextLayout` has `Runs`, because the glyphs of a reusable layout change.
- **Use it on one thread at a time**, and keep a `TextLayout` for text that stays: a renderer draws it faster.

## An editor

Subtract the position of the text from the mouse position. Add it back when you draw the selection, the text and the caret.

```csharp
var offset = new SizeF64(field.Left - scroll, field.Top);
TextHit hit = layout.HitTest(mouse - offset);
TextPosition caret = hit.Position;
TextRange word = layout.GetWord(hit.Character.Start); // double click

var move = Matrix3x2F64.CreateTranslation(offset);
using (recorder.Clip(field))
{
    foreach (var part in layout.GetSelection(word))
    {
        recorder.FillRect(part, Colors.LightSkyBlue, move);
    }
    layout.Draw(recorder, move);
    recorder.FillRect(layout.GetCaret(caret, width: 1), Colors.Black, move);
}
```

![Selections across lines and between two directions, a word and the caret nearest the mouse](../img/gallery/text-editing.png)

A `TextRange` uses `char` indices in the string, with `End` after the last character. Dragging backwards sets `Start` past `End`, so call `Normalize` before slicing the string.

- **Arrow keys** move on the screen. `GetPositionLeftOf` and `GetPositionRightOf` cross line breaks and return the same position at the edge of the layout.
- **Delete** removes `layout.GetCharacter(caret.Index)`, which keeps a letter and its accent together. For Backspace, use `caret.Index - 1` when the index is positive.
- **At a line break or a change of direction**, one index can have two places on the screen. Keep the whole `TextPosition` from `HitTest`, including `IsAfterPrevious`.

For your own line breaks or glyphs, see [Your own text engine](text-lines.md).

## Text along a path

Use one line. Each letter starts at its distance along the [path](paths.md) and turns with it.

```csharp
var measure = new PathMeasure(heart);
foreach (var run in layout.Runs)
{
    if (run.Glyphs is not { } glyphs) continue;

    var positions = new PointF64[glyphs.Count];
    var rotations = new GlyphRotation[glyphs.Count];
    for (var i = 0; i < glyphs.Count; i++)
    {
        var p = glyphs.Positions[i];
        if (p.X > measure.Length || !measure.TryGetPoint(p.X, out var point, out var direction))
        {
            positions[i] = new PointF64(double.NaN, double.NaN); // past the end
            continue;
        }
        var dy = p.Y - layout.Lines[0].Baseline;
        positions[i] = point + new SizeF64(-direction.Height * dy, direction.Width * dy);
        rotations[i] = GlyphRotation.FromDirection(direction);
    }
    var curved = new GlyphRun(glyphs.Source, glyphs.Size, glyphs.Glyphs, positions, rotations);
    recorder.DrawGlyphs(curved, run.Style.Color);
}
```

The distance from the baseline keeps accents above their letters. Keep the new runs while the text and the path stay the same.

![Text around an ampersand, greetings in many scripts and letters from thin to black](../img/gallery/typography.png)

## Text that scrolls

Move the whole page by the same number of screen pixels. This keeps small letters on different lines from jumping at different times.

```csharp
double y = Math.Round((40 - scroll) * scaleOfTheScreen) / scaleOfTheScreen;
layout.Draw(recorder, new PointF64(20, y));
```
