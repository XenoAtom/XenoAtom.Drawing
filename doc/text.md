# Text

`XenoAtom.Drawing.Text` goes from a string to glyphs with their places, and measures text. It needs no renderer. Its types are in the namespace `XenoAtom.Drawing.Text`.

The package is in development.

![A title, a paragraph with straight sides, and Arabic, Japanese, Devanagari and emoji in it](img/text.png)

A text with one style needs one call:

```csharp
var title = new TextStyle(FontCollection.System.GetFont("sans-serif", 32), Colors.Black);
TextLayout.Create("Hello", title).Draw(recorder, new PointF64(20, 40));
```

A `TextLayoutBuilder` makes a text with several styles, or many texts:

```csharp
using var builder = new TextLayoutBuilder(); // one for many texts

var style = new TextStyle(new Font(FontFace.Load("NotoSans.ttf"), size: 16));
TextLayout layout = builder
    .Append("A text with a ", style)
    .Append("red", style with { Color = Colors.Red, Decorations = TextDecorations.Underline })
    .Append(" word.", style)
    .Build(new TextLayoutOptions { MaxWidth = 300, Alignment = TextAlignment.Justify });

var size = new SizeF64(layout.Width, layout.Height);
```

A layout is drawn with one call, here to a [`PictureRecorder`](drawing.md) of `XenoAtom.Drawing`. The point is the top left corner of the text:

```csharp
layout.Draw(recorder, new PointF64(20, 40));
```

**A text that scrolls** stays sharp if it moves by whole pixels of the screen. So round its place, here for a renderer that scales by `scaleOfTheScreen`:

```csharp
double y = Math.Round((40 - scroll) * scaleOfTheScreen) / scaleOfTheScreen;
layout.Draw(recorder, new PointF64(20, y));
```

Without this, the lines jump by a pixel, each at another moment, because a renderer can round the place of each glyph. Move everything that scrolls together by the same rounded number, and draw the same `TextLayout` object again: then a frame needs nothing new.

**A text that only changes its color**, such as the label of a button under the mouse, needs no new layout. One color is then for all of the text and for the lines below and through it; emoji keep their own:

```csharp
layout.Draw(recorder, new PointF64(20, 40), Colors.Gray);
```

`Draw` also takes a matrix instead of a point. It does not draw inline boxes: `TextLayout.InlineBoxes` has their places. To draw to something else than a recorder, implement `ITextTarget`.

It also answers the questions of an editor:

```csharp
TextHit hit = layout.HitTest(mouse);                     // the nearest place for a caret, and the character there
RectF64 caret = layout.GetCaret(hit.Position, width: 1); // the caret, to fill with a color
TextRange word = layout.GetWord(hit.Character.Start);    // what a double click selects
RectF64[] area = layout.GetSelection(word);              // several ones for several lines or directions
```

These places are in the space of the layout, so add the point where you draw it. In a selection that is made backwards, the end is before the start: `GetSelection` takes it as it is, and `TextRange.Normalize` turns it around to cut the text. To get the area in each frame without an allocation, give `GetSelection` a span. It writes the rectangles there and returns how many the area has. If these are more than the span can take, call it again with a longer one.

## Text with a gradient

`Draw` takes only colors. For another paint, draw the runs of the layout yourself:

```csharp
var sunset = new LinearGradient(new(0, 0), new(layout.Width, 0), Colors.DeepPink, Colors.Orange);
var place = Matrix3x2F64.CreateTranslation(20, 40);
foreach (var run in layout.Runs)
{
    if (run.Glyphs is { } glyphs) // a tab has none
    {
        recorder.DrawGlyphs(glyphs, sunset, place);
    }
}
```

The points of the gradient are in the space of the layout, which starts at (0, 0), so it goes over all lines. This is for a text on the left side: for a centered one or one on the right, take the edges from the `Bounds` of its `Lines`. Emoji keep their colors. The lines below and through the text are in `TextLayout.Decorations`: fill their `Bounds` with `FillRect` and the same paint and matrix.

## Fonts

```csharp
var face = FontFace.Load("NotoSans.ttf");

var font = new Font(face, size: 16);
var strong = new Font(face, 16, [new FontVariation("wght", 650)], [new FontFeature("tnum")]);

double line = font.Metrics.LineHeight; // from one baseline to the next one
bool hasOmega = face.HasCharacter('Ω');
```

`FontCollection` finds a font by its name. `GetFont` throws a `KeyNotFoundException` if the family is not there:

```csharp
var fonts = FontCollection.Combine(FontCollection.FromFolder("fonts"), FontCollection.System);
var bold = fonts.GetFont("Noto Sans", 16, new FontStyle(FontWeight.Bold));

if (!fonts.TryGetFont("Fira Code", 14, out var code))
{
    code = fonts.GetFont("monospace", 14); // a usual font of this kind
}
```

## The types

| Type | What it is |
| :--- | :--- |
| `TextLayoutBuilder` | Collects text with its styles and inline boxes, and makes layouts |
| `TextLayoutOptions` | The width of the lines, alignment, wrapping, direction, height of a line, tabs, the largest number of lines, ellipsis |
| `TextStyle` | A `Font` with a color, a language, space between letters and words, and lines below or through the text |
| `TextLayout` | The finished lines. It never changes, and several threads can use it |
| `TextLine`, `TextRun`, `InlineBox`, `TextDecorationLine` | What a layout consists of |
| `TextRange`, `TextPosition`, `TextHit` | A piece of the text, a place for a caret, and what is at a point |
| `FontFace` | A font of a file, a stream or memory, without a size. It has the names, the style, the characters and the axes |
| `Font` | A face with a size, places on the axes and features |
| `FontCollection` | The fonts of the system, of a folder or of your own faces, found by family and style |
| `FontMetrics` | The measures of a `Font` for a line: ascent, descent, height of small and capital letters, underline |
| `FontStyle` | Weight, slant and width. The default value is the regular font |
| `FontVariation` | A place on an axis of a variable font, such as `wght` 650 |
| `FontFeature` | A feature of OpenType with its value, such as `tnum` for digits of the same width |
| `FontAxis` | An axis of a face, with its range and its name |
| `FontPalette` | A palette of a color font: its name, and whether it is for a light or a dark background |
| `OpenTypeTag` | The four characters that name an axis or a feature |

## Rules

**Faces**

- Load a font once and share it. Two faces of the same file are different ones, and each has its own caches.
- A face and a `Font` never change, and several threads can use them. There is nothing to dispose: the garbage collector frees them.
- A file is mapped into the memory, and memory is used without a copy. Neither may change while the font is in use.
- The formats are TrueType and OpenType, also as a collection of up to 65,536 fonts: `Load(path, index)` takes one of its `FaceCount` fonts. The fonts of web pages, WOFF and WOFF2, are not supported.
- Data that is not a font gives an `InvalidDataException`. A damaged font can still be loaded. Its broken parts are ignored.

**Fonts**

- The size is the length of the square in which the glyphs are designed. Its unit is yours, usually logical pixels, and all measures have it too.
- A value outside of the range of an axis becomes the nearest one inside. An axis that the face does not have is ignored.
- The axis `opsz` is for forms that are made for a size, such as more open letters in small text. It follows the size of the font, unless you choose a place on it.
- When an axis or a feature is there twice, the last one counts.
- Two fonts with the same values are equal.

**Collections**

- The first call that needs the fonts of `FontCollection.System` reads the names of all of them. That takes about 0.05 s on an Apple M4 Pro, and longer when the system has not read the files lately. It can be `GetFont`, or the layout of a text with a character that its font does not have. An application that shows text at its start can do it on another thread before: `Task.Run(FontCollection.System.GetFamilyNames)`. Fonts that are installed later are not found.
- Installed fonts are different on each computer, and a container of Linux often has none. An application that must look the same everywhere brings its fonts and uses `FromFolder` or `FromFaces`.
- `FromFolder` looks for `.ttf`, `.otf`, `.ttc` and `.otc` files up to eight folders deep. A damaged face in a collection file does not prevent loading its other faces.
- In `Combine`, the first collection that has the family gives the font.
- The name of a family can be in any language that the font has, and in upper or lower case. `system-ui`, `sans-serif`, `serif`, `monospace` and `emoji` give a usual font of that kind.
- The style is matched as in CSS: the width counts first, then the slant, then the weight. A variable font gets its axes `wght`, `wdth`, `slnt` and `ital` set. A font without a bold or italic face stays as it is: no style is imitated. `font.Style` says which style was found.
- Color fonts give their emoji as layers and gradients (`COLR`, versions 0 and 1) or as bitmaps in the largest size of the font (`sbix`, `CBDT`). Pictures in SVG are not read: such a glyph is its outline in the color of the text. So is a picture that needs far more work than those of real fonts, or it is empty without an outline.
- `FontFace.Palettes` lists the palettes of a color font, and `font.WithPalette(1)` chooses the second one. Without it, the first one counts.
- Fonts that cannot be drawn are left out. One of them is PingFang, the Chinese font of new versions of macOS, whose outlines are in a format of Apple.

**Text**

- Places in the text count UTF-16 units, as a `string` does. What a reader takes for one character can have several ones: a letter with an accent, or a family of emoji. A caret never stands inside of it, and it has the style of its first unit.
- A line break starts a new line: `\n`, `\r\n`, `\r`, and the separators of Unicode, including the paragraph controls U+001C through U+001E. A text that ends with one has an empty line after it.
- When the font of a style does not have a character, the builder looks for one in its `FontCollection`, by default `FontCollection.System`. It also looks for a color font for emoji, including when a font has the parts of a sequence but not the whole picture.
- Private-use characters stay with the chosen font. Glyph 0 stands for a missing character.
- The same Han character looks different in Chinese, Japanese and Korean. `TextStyle.Language` says which one is meant. Without it, a paragraph with Kana is Japanese, one with Hangul is Korean, and any other one is simplified Chinese.
- An inline box is one character, `U+FFFC`. `TextLayout.InlineBoxes` says where to draw what belongs there.

**Lines**

- A line ends where Unicode allows it (UAX #14), and has as much text as fits. A word that is longer than a line is cut, unless `Wrapping` is `WrapWholeWords`. A line takes at least one character of the text that is left, also when it is too wide.
- Spaces at the end of a line hang over it. They do not count for `Width` and for the alignment, but a caret can stand between them.
- `TextStyle.LetterSpacing` puts a half of the space on each side of a character, as in CSS. Two characters with different values have the mean of both between them. There is none at the left and at the right end of a line, so a word stands exactly at the side or in the middle, and none beside a tab. An inline box has no space of its own. A hyphen or an ellipsis that the layout adds counts as a character.
- A soft hyphen is shown where a line ends at it.
- An ellipsis takes the style of the last character shown, or the first character of the line if only the ellipsis fits.
- `TextAlignment.Justify` makes the spaces between words wider, except in the last line of a paragraph. Chinese, Japanese and Thai have no such spaces and stay as they are.
- With `LineHeight` 0, a line is as high as its largest font asks for. A font that was only taken for a missing character counts too, so such a line can be higher than the others. Set a `LineHeight` for even lines.
- Thai, Lao, Khmer and Burmese have no spaces between words, and finding the words needs a dictionary. Until there is one, a line can end between any two characters. It never ends after a vowel that is written before its consonant, but a vowel after its consonant can still start one.

**Directions**

- The first letter decides whether a paragraph goes from left to right or from right to left, unless `Direction` says it. `Start` and `End` of `TextAlignment` follow the paragraph.
- Where two directions meet, one place in the text has two places on the screen: beside the character before it, and beside the one after it. `TextPosition.IsAfterPrevious` chooses, and `HitTest` gives the side that was hit.

**Speed**

- Keep a `TextLayoutBuilder`. It remembers what it has shaped, [up to 4 MB](memory.md), so a text that comes again takes much less time. One thread at a time can use it.
- `Build` keeps the text until `Clear`, so that the same text can get another width.

## The native library

The glyphs and their places come from [HarfBuzz](https://harfbuzz.github.io/), a native library. The package brings it for Windows, macOS and Linux, also for Alpine, with the packages `HarfBuzzSharp.NativeAssets.*`. An application published for one platform gets one file of 2 to 4 MB.

To use the HarfBuzz of the system instead, version 7.0 or later, leave the binaries out in the project of the application:

```xml
<ItemGroup>
  <PackageReference Include="HarfBuzzSharp.NativeAssets.Linux" Version="15.0.0.100" ExcludeAssets="all" />
  <PackageReference Include="HarfBuzzSharp.NativeAssets.macOS" Version="15.0.0.100" ExcludeAssets="all" />
  <PackageReference Include="HarfBuzzSharp.NativeAssets.Win32" Version="15.0.0.100" ExcludeAssets="all" />
</ItemGroup>
```

On Linux, `libharfbuzz.so.0` is then found where the system has it. macOS and Windows have none: put the library beside the application, or name it with `harfbuzz.HarfbuzzDllImporterResolver` of `XenoAtom.Interop` before the first font is loaded.
