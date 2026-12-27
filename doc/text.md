# Text

`XenoAtom.Drawing.Text` goes from a string to lines of glyphs, measures them, and draws them to a recorder. The recorder is in `XenoAtom.Drawing`, a package that this one does not bring with it.

![A title, a paragraph with straight sides, and Arabic, Japanese, Devanagari and emoji in it](img/text.png)

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

var style = new TextStyle(FontCollection.System.GetFont("sans-serif", 32), Colors.Black);
var hello = TextLayout.Create("Hello", style);

var recorder = new PictureRecorder();
hello.Draw(recorder, new PointF64(20, 40)); // the top left corner of the text, and not its baseline
recorder.ToBitmap(new(200, 120), new RenderOptions { Background = Colors.White }).Save("hello.png");
```

[Fonts](fonts.md) says how to get a font: from the system, a file or a folder. Its size has the unit of the picture.

## A layout

A `TextLayout` has the finished lines. It never changes, and several threads can use it. Keep it as long as the text stays, and draw the same object again. `Width` and `Height` are the size of the text. This label is in the middle of a button:

```csharp
var place = new PointF64(card.Left + (card.Width - layout.Width) / 2, card.Top + (card.Height - layout.Height) / 2);
layout.Draw(recorder, place);
```

`TextLayoutOptions` say how a text becomes lines:

```csharp
var paragraph = TextLayout.Create("A long text that needs several lines.", new TextStyle(font), new TextLayoutOptions
{
    MaxWidth = 300,
    MaxLines = 2,
    Ellipsis = "…",
    Alignment = TextAlignment.Center,
});
```

| `TextLayoutOptions` | Meaning | Default |
| :--- | :--- | :--- |
| `MaxWidth` | The width for the lines | No limit |
| `Wrapping` | What happens to a line that is too long: `Wrap`, `WrapWholeWords` or `NoWrap` | `Wrap`, which also cuts a word that is longer than a line |
| `Alignment` | Where the lines stand in `MaxWidth`: `Start`, `End`, `Left`, `Right`, `Center` or `Justify` | `Start`, which is left, or right for Arabic and Hebrew |
| `MaxLines`, `Ellipsis` | The largest number of lines, and the text that stands where something is not shown. `IsTruncated` of the layout tells it | No limit, and no text |
| `LineHeight` | The distance from one line to the next one | What the largest font of the line asks for |
| `TabWidth` | The distance between two tab stops | 8 spaces |
| `Direction` | The direction of the paragraphs | The one of their first letter |
| `IncludeTextInGlyphs` | The [glyphs have their text](glyphs.md#rules), for a target that keeps it, such as a file in which somebody can search | `false` |

![The same poem with each alignment, long words, an ellipsis, icons between words, and a table with tab stops](img/gallery/text-layout.png)

`Draw` also takes a matrix in place of a point. To draw to something else than a recorder, implement [`ITextTarget`](glyphs.md).

## Several styles

A `TextLayoutBuilder` collects pieces of text. Keep one for many texts: it remembers what it has prepared, so a text that comes again takes much less time. One thread at a time can use it, and it has to be disposed.

```csharp
using var builder = new TextLayoutBuilder();

var normal = new TextStyle(font);
TextLayout warning = builder
    .Clear()
    .Append("A text with a ", normal)
    .Append("red", normal with { Color = Colors.Red, Decorations = TextDecorations.Underline })
    .Append(" word.", normal)
    .Build(new TextLayoutOptions { MaxWidth = 300 });
```

- A `TextStyle` has the font, the color, lines below or through the text, a language, and space between letters and words.
- `Build` keeps the text until `Clear`. So the same text can get another width with a second `Build`.
- `Measure` gives only the size, exactly the one that `Build` gives with the same options. An interface that tries several widths calls it for each of them, and `Build` once at the end. A second call with the same text and options allocates nothing.
- `AppendInlineBox` keeps a place for something in the text, such as an icon. `Draw` does not draw it: `TextLayout.InlineBoxes` says where it belongs.

## Other colors

**One color for all of the text** needs no new layout, for example for the label of a button under the mouse. Emoji keep their colors:

```csharp
layout.Draw(recorder, new PointF64(20, 40), Colors.Gray);
```

**A gradient or an image** over the whole text needs a target with this paint:

```csharp
var sunset = new LinearGradient(new(0, 0), new(layout.Width, 0), Colors.DeepPink, Colors.Orange);
layout.Draw(recorder.CreateTextTarget(sunset), new PointF64(20, 40));
```

The points of the gradient are in the space of the layout, which starts at (0, 0). For a text that is centered or on the right, take the edges from the `Bounds` of its `Lines`. The lines below and through the text have the same paint. Where two glyphs overlap, a transparent paint is there twice. A program that draws in each frame can keep the target.

**The outline of the text** is for a stroke around the letters, or for a [clip](drawing.md):

```csharp
var builder = new PathBuilder();
layout.AddOutline(builder);
recorder.Stroke(builder.Build(), new Stroke(2) { Join = LineJoin.Round }, Colors.Black, Matrix3x2F64.CreateTranslation(20, 40));
```

Emoji have no outline. Keep the path as long as the text stays the same.

## A text along a path

![A large ampersand with a text around it, greetings in fifteen scripts, and a line that goes from thin to black](img/gallery/typography.png)

A `GlyphRun` can turn each of its glyphs. So make new runs from the ones of the layout, with the places and the directions of a [path](paths.md):

```csharp
var measure = new PathMeasure(heart);
foreach (var run in layout.Runs)
{
    if (run.Glyphs is { } glyphs) // a tab has none
    {
        var positions = new PointF64[glyphs.Count];
        var rotations = new GlyphRotation[glyphs.Count];
        for (var i = 0; i < glyphs.Count; i++)
        {
            measure.TryGetPoint(glyphs.Positions[i].X, out positions[i], out SizeF64 direction);
            rotations[i] = GlyphRotation.FromDirection(direction);
        }
        recorder.DrawGlyphs(new GlyphRun(glyphs.Source, glyphs.Size, glyphs.Glyphs, positions, rotations), Colors.Black);
    }
}
```

- Keep the new runs as long as the text and the path stay the same.
- All glyphs beyond the end of the path are at its end. To leave them out, give them a position with `NaN`.
- The origin of a glyph is at its left. In a narrow curve, take the point below the middle of a glyph, and go back from there by half of its width.
- If a run turns one of its glyphs, all of them have their exact outlines and gray edges. So [small letters](rendering.md#small-text) are less sharp than in other texts.

## Text that scrolls

A text stays sharp if it moves by whole pixels of the screen. So round its place, here for a renderer that scales by `scaleOfTheScreen`:

```csharp
double y = Math.Round((40 - scroll) * scaleOfTheScreen) / scaleOfTheScreen;
layout.Draw(recorder, new PointF64(20, y));
```

Without this, the lines jump by a pixel, each at another moment, because a renderer rounds the place of small glyphs. Move everything that scrolls together by the same rounded number.

## An editor

All places in a layout count from its top left corner. This line of text is in a `field` and can scroll, so the `offset` is where it starts:

```csharp
var offset = new SizeF64(field.Left - scroll, field.Top);

// A click sets the caret, and a double click selects a word
TextHit hit = layout.HitTest(mouse - offset);
TextPosition caret = hit.Position;
TextRange word = layout.GetWord(hit.Character.Start);

// For each frame
var move = Matrix3x2F64.CreateTranslation(offset);
using (recorder.Clip(field))
{
    foreach (RectF64 part in layout.GetSelection(word)) // several ones for several lines or directions
    {
        recorder.FillRect(part, Colors.LightSkyBlue, move);
    }
    layout.Draw(recorder, move);
    recorder.FillRect(layout.GetCaret(caret, width: 1), Colors.Black, move);
}
```

![A selection over two lines, a word that is selected, the caret nearest to the mouse, a selection in two directions, and the carets of a word](img/gallery/text-editing.png)

- **The `End` of a `TextRange` is after its last character.** So the caret behind the word is `new TextPosition(word.End) { IsAfterPrevious = true }`, and the one before it is `new TextPosition(word.Start)`.
- **Places in the text count the `char` values of the `string`.** What a reader takes for one character can have several ones: a letter with an accent, or a family of emoji. A caret never stands inside of it.
- **A selection can go backwards.** `GetSelection` takes a range whose end is before its start. `TextRange.Normalize` turns it around, to cut the text.
- **Where two directions or two lines meet**, one place in the text has two places on the screen: after the character before it, and before the one after it. `TextPosition.IsAfterPrevious` chooses, and `HitTest` gives the side that was hit.
- **Without an allocation:** `int count = layout.GetSelection(word, parts)` writes the rectangles into a `Span<RectF64>`. If `count` is larger than the length of the span, call it again with a longer one.
- **A caret that blinks changes few pixels.** [Draw only these](redraw.md).

### Keys that move the caret

The left and right arrow keys move the caret on the screen, whatever the direction of the text is:

```csharp
TextPosition caret = layout.HitTest(mouse).Position;

// The right arrow key. GetPositionLeftOf is for the left one
TextPosition next = layout.GetPositionRightOf(caret);
bool isAtSide = next == caret; // Nothing comes to the right in this layout
caret = next;
```

- **A step goes over one visible character.** In Arabic and Hebrew, a step to the left goes forward in the text. Where the direction changes, the index jumps.
- **At the side of a line, there is nothing to do.** The step goes on by itself: to the start of the next line, or to the end of the line before.
- **At the side of the layout, the place stays the same.** If each paragraph has a layout of its own, go on there: the right arrow key goes to the start of the next paragraph, the left one to the end of the paragraph before. If `TextLine.IsRightToLeft` is `true` for the line of the caret, it is the other way round.
- **Keys that delete go in the order of the text.** `layout.GetCharacter(caret.Index)` is the character that `Delete` removes, and `layout.GetCharacter(caret.Index - 1)` the one before the caret, if there is one.

## Words without spaces

A line should end between two words. In Thai, Lao, Khmer and Burmese, nothing in the text says where that is. The package `XenoAtom.Drawing.Text.Words` finds the words with lists that come from [ICU](https://icu.unicode.org/):

```csharp
var options = new TextLayoutOptions { MaxWidth = 320, Segmenter = DictionaryWordSegmenter.Shared };
```

- **It costs nothing for other texts.** The list of a language is unpacked when a text first needs it, once for the whole process. On an Apple M4 Pro, that takes 4 to 8 ms, and the words stay in memory: from 0.15 MB for Thai to 0.53 MB for Khmer.
- **Then a letter costs 13 to 26 ns,** once, when the text is laid out for the first time. Another width needs no words again.
- **Names and new words are in no list.** A piece with up to 12 unknown letters stays together, and a longer one can end anywhere, because it is probably another language with the same letters.
- For another list, or a service of the system, write an `IWordSegmenter` of your own. [Lines of your own](text-lines.md) take one too, in `LineBreakOptions`.

## Rules

**Lines**

- `\n`, `\r\n`, `\r` and the separators of Unicode (also U+001C to U+001E) start a new line. A text that ends with one has an empty line after it.
- A line ends where Unicode allows it (UAX #14), and takes at least one character, also when this is too wide.
- Spaces at the end of a line hang over it, also if an invisible character such as U+200F or U+2069 comes after them. They do not count for `Width` and for the alignment, but a caret can stand between them.
- A soft hyphen is only shown where a line ends at it.
- `Justify` makes the spaces between words wider, except in the last line of a paragraph. Chinese, Japanese and Thai have no such spaces and stay as they are.
- A font that was only taken for a missing character can make its line higher. Set a `LineHeight` for even lines.
- `LetterSpacing` puts a half of the space on each side of a character, as in CSS, but none at the ends of a line and beside a tab.
- An ellipsis has the style of the last character that is shown.
- **Thai, Lao, Khmer and Burmese** have no spaces between words. Without help, a line can end inside of a word: see [words without spaces](#words-without-spaces).
- For other rules, such as those of CSS, or for lines around a picture, [make the lines yourself](text-lines.md) with the types below the layout.

**Characters and languages**

- If a font does not have a character, another font is taken: from the `FontCollection` of the builder, by default from `FontCollection.System`. This is also how emoji get their colors. If no font has it, the font of the style shows its box for a missing character. Characters for private use never come from another font.
- The same Han character looks different in Chinese, Japanese and Korean. `TextStyle.Language` says which one is meant, such as `ja` or `zh-Hant`. Without it, a paragraph with Kana is Japanese, one with Hangul is Korean, and any other one is simplified Chinese.
