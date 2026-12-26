# Lines of your own

A [`TextLayout`](text.md) makes the lines of a paragraph, and that is enough for most programs. An editor for code or the engine of a browser has rules of its own for lines: floats, columns, hyphens, elements with borders. It uses the types below the layout, which are the ones that the layout uses itself.

| Type | What it does |
| :--- | :--- |
| `TextAnalysis` | Says what the rules of Unicode know about a text: directions, scripts, what stands upright in a vertical line, and where characters, words, sentences and lines end |
| `TextShaper` | Finds the glyphs of a piece of text with one font, one direction and one script |
| `ShapedText` | Such a piece: its glyphs, its lengths, the places of carets, and what the font does not have |
| `FontCollection.TryGetFallback` | Finds another font for what the font does not have |

A single piece needs one call:

```csharp
using var shaper = new TextShaper();
ShapedText label = shaper.Shape("Save as…", new TextRange(0, 8), font, default);
recorder.DrawGlyphs(label.CreateRun(new PointF64(20, 40)), Colors.Black); // the left end on the baseline
double width = label.Advance;
```

## A paragraph

This is a small engine. It breaks a paragraph with two fonts into lines, and draws them with a selection and a caret. It is right for a text in several directions, and for a font that lacks some of the text.

```csharp
string text = "Some words are larger, and some are Hebrew: שלום עולם.";
Font large = font.WithSize(24);
Func<int, Font> getFont = index => index is >= 5 and < 21 ? large : font;
var (maximum, lineHeight) = (200.0, 32.0);
var (selection, caret) = (new TextRange(11, 47), text.Length);

// 1. What the text is
var levels = new byte[text.Length];
var scripts = new UnicodeScript[text.Length];
var places = new TextBoundaries[text.Length + 1];
TextAnalysis.GetLevels(text, TextDirection.LeftToRight, levels);
TextAnalysis.GetScripts(text, scripts);
TextAnalysis.GetBoundaries(text, TextBoundaries.Line, places);

// 2. Pieces with one font, one direction and one script
using var shaper = new TextShaper(); // Keep it for all texts: it remembers them
var pieces = new List<ShapedText>();
for (int start = 0, end; start < text.Length; start = end)
{
    end = GetNextCharacter(start);
    while (end < text.Length && getFont(end) == getFont(start) && levels[end] == levels[start] && scripts[end] == scripts[start])
    {
        end = GetNextCharacter(end);
    }
    AddPiece(new TextRange(start, end), getFont(start), new ShapingOptions { Direction = TextAnalysis.GetDirection(levels[start]), Script = scripts[start] });
}
var advances = new double[text.Length];
foreach (ShapedText piece in pieces)
{
    piece.CopyAdvances(advances.AsSpan(piece.Range.Start));
}

// 3. Lines
var top = 0.0;
for (int start = 0, end; start < text.Length; start = end, top += lineHeight)
{
    end = FindEnd(start, text.Length);
    List<ShapedText> line = CutLine(start, end);
    while (GetWidth(line) > maximum && FindEnd(start, end - 1) is var earlier && earlier > start)
    {
        end = earlier; // The glyphs at a cut can be wider than before
        line = CutLine(start, end);
    }
    DrawLine(line, start, end);
}

// A letter with an accent and an emoji are one character with several units, and one font has all of it
int GetNextCharacter(int place)
{
    do
    {
        place++;
    }
    while (places[place] == TextBoundaries.None);
    return place;
}

void AddPiece(TextRange range, Font first, ShapingOptions options)
{
    ShapedText shaped = shaper.Shape(text, range, first, options);
    int start = range.Start;
    for (; shaped.TryFindMissing(start, out TextRange missing); start = missing.End)
    {
        if (start < missing.Start)
        {
            pieces.Add(shaper.Cut(shaped, new TextRange(start, missing.Start)));
        }
        for (int place = missing.Start, length; place < missing.End; place += length)
        {
            FontCollection.System.TryGetFallback(text.AsSpan(place, missing.End - place), first.Size, first.Style, options.Language, out Font? other, out length);
            pieces.Add(shaper.Shape(text, new TextRange(place, place + length), other ?? first, options));
        }
    }
    if (start < range.End)
    {
        pieces.Add(shaper.Cut(shaped, new TextRange(start, range.End)));
    }
}

// The last place up to `last` where a line can end and its text fits. The first one if nothing fits, and `start` if there is none
int FindEnd(int start, int last)
{
    var (x, width, end) = (0.0, 0.0, start);
    for (var i = start; i < last;)
    {
        x += advances[i];
        width = NeedsNoRoom(text[i]) ? width : x;
        i++;
        if (width > maximum && end > start)
        {
            break;
        }
        end = (places[i] & TextBoundaries.Line) != 0 ? i : end;
        if ((places[i] & TextBoundaries.MandatoryLine) != 0)
        {
            break;
        }
    }
    return end;
}

int GetContentEnd(int start, int end)
{
    while (end > start && NeedsNoRoom(text[end - 1]))
    {
        end--;
    }
    return end;
}

// At the end of a line: spaces, line breaks, and invisible characters such as those that set a direction
bool NeedsNoRoom(char c) => char.IsWhiteSpace(c) && c is not ('\u00A0' or '\u2007' or '\u202F')
    || c is '\u061C' or '\u200B' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2060' and <= '\u206F') or '\uFEFF';

List<ShapedText> CutLine(int start, int end)
{
    end = GetContentEnd(start, end);
    var line = new List<ShapedText>();
    foreach (ShapedText piece in pieces)
    {
        var part = new TextRange(Math.Max(start, piece.Range.Start), Math.Min(end, piece.Range.End));
        if (part.Start < part.End)
        {
            line.Add(shaper.Cut(piece, part));
        }
    }
    return line;
}

double GetWidth(List<ShapedText> line)
{
    var width = 0.0;
    foreach (ShapedText piece in line)
    {
        width += piece.Advance;
    }
    return width;
}

// 4. One run of glyphs for each piece, from left to right, with the selection below it
void DrawLine(List<ShapedText> line, int start, int end)
{
    var lineLevels = new byte[line.Count];
    var order = new int[line.Count];
    for (var i = 0; i < line.Count; i++)
    {
        lineLevels[i] = levels[line[i].Range.Start];
    }
    TextAnalysis.GetVisualOrder(lineLevels, order);

    double x = 0, caretX = -1;
    foreach (int index in order)
    {
        ShapedText piece = line[index];
        var (from, to) = (Math.Max(selection.Start, piece.Range.Start), Math.Min(selection.End, piece.Range.End));
        if (from < to)
        {
            var (a, b) = (piece.GetOffset(from), piece.GetOffset(to));
            recorder.FillRect(new RectF64(x + Math.Min(a, b), top, x + Math.Max(a, b), top + lineHeight), Colors.LightSkyBlue);
        }
        recorder.DrawGlyphs(piece.CreateRun(new PointF64(x, top + 24)), Colors.Black);
        if (piece.Range.Contains(caret))
        {
            caretX = x + piece.GetOffset(caret);
        }
        x += piece.Advance;
    }

    // At the end of the line, a caret stands behind the spaces that hang over it
    if (caretX < 0 && caret >= start && (caret < end || end == text.Length))
    {
        caretX = x;
        for (int i = GetContentEnd(start, end); i < caret; i++)
        {
            caretX += advances[i];
        }
    }
    if (caretX >= 0)
    {
        recorder.FillRect(RectF64.FromSize(caretX, top, 1, lineHeight), Colors.Black);
    }
}
```

## Vertical lines

In a vertical line of Japanese or Chinese, most characters stand upright below each other, and words with Latin letters are turned to the right. `GetUprights` says which is which. So a piece also ends where this changes, beside the font, the direction and the script, which this example leaves out:

```csharp
string column = "縦書きの「スーパー」とEnglish";
var isUpright = new bool[column.Length];
TextAnalysis.GetUprights(column, isUpright);

using var shaper = new TextShaper();
var (middle, y) = (100.0, 20.0);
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
        // Turned to the right, with the middle between ascent and descent on the middle of the line
        double baseline = middle - (font.Metrics.Ascent - font.Metrics.Descent) / 2;
        var turn = Matrix3x2F64.CreateRotation(Math.PI / 2) * Matrix3x2F64.CreateTranslation(baseline, y);
        recorder.DrawGlyphs(piece.CreateRun(default), Colors.Black, turn);
    }
    y += piece.Advance;
}
```

- **All lengths are along the line.** So `Advance`, `GetOffset`, `CopyAdvances`, `Cut` and the search for the end of a line work as in a horizontal one, and only the axes change places.
- **Brackets and the `ー` of Katakana need a glyph for vertical text.** If the font has none, the shaper turns the normal one. So `CopyGlyphs` of a vertical piece also gives rotations.
- **A line for upright Latin letters** (`text-orientation: upright` in CSS) gives `IsVertical` for all pieces. Letters that join stand alone in it.
- `TextLayout` has no vertical lines.

## Lines below the text

An underline of a web page leaves gaps where letters such as g and p cross it. `GlyphRun.GetInk` finds these places between the upper and the lower edge of the line:

```csharp
using var shaper = new TextShaper();
GlyphRun run = shaper.Shape("Typography", new TextRange(0, 10), font, default).CreateRun(new PointF64(20, 40));
var (top, bottom) = (42.0, 43.5);
var ink = new (double Start, double End)[run.Count];
int count = run.GetInk(top, bottom, ink);

double from = 20, margin = 1;
foreach (var (start, end) in ink.AsSpan(0, count))
{
    recorder.FillRect(new RectF64(from, top, Math.Max(from, start - margin), bottom), Colors.Black);
    from = end + margin;
}
recorder.FillRect(new RectF64(from, top, Math.Max(from, run.Bounds.Right), bottom), Colors.Black);
```

How wide the gaps are, and which scripts have none, is up to the engine. Do this when a line is made and not for each frame, because it reads the outlines.

## Rules

**Pieces**

- **Give `Shape` the whole paragraph and the piece as a range.** Letters that join see their neighbors then, also over the border of two styles. All places in a `ShapedText` are those of the paragraph.
- **Do not cut a word without a need.** Only the joining goes over the end of a piece. Ligatures and pairs of letters that a font moves closer do not, and neither do the few forms that depend on more than the joining, such as those of the Syriac alaph.
- **The same color is not needed for one piece.** `CreateRun` gives the glyphs of the whole piece, and `GetGlyphs(part)` says which ones belong to a part of the text: `run.Slice(start, count)` draws them in another color. So pairs of letters stay together where only the color changes.
- **Cut a text between two characters:** at a place with `TextBoundaries.Character`. A letter with an accent, or a family of emoji, is one character with several `char` values. If a style changes inside of it, the character has the one of its start.
- **Emoji:** a font without colors can have an emoji too, so it is not missing. To get it in color, let a piece also end where `TextAnalysis.IsEmoji` changes, and ask `TryGetFallback` for the ones that are emoji. Take its answer if `Face.HasColorGlyphs` is true, and go on as for other text if not.
- **A shaper remembers the last texts**, and a text that it knows needs no allocation. Keep one for each thread.

**Lines**

- **`Cut` always gives the right glyphs for a line that ends there.** Mostly this takes no time. If a ligature is cut, or two letters that a font moves closer, it shapes the part again, and the part can have another width. So measure the line again. Inside of an Arabic word, the letters keep their joined forms.
- **`GetAdvance(part)` and `GetOffset(index)` are for a text that is not cut**, such as for a caret between the letters of a ligature.
- **Leave out what needs no room at the end of a line** before you ask for its width and its order: the spaces, and with them the invisible characters. An engine adds some of those for `<bdi>`, such as U+2067 and U+2069, and a space can stand before them. `TextLayout` does the same.
- **If you keep the spaces, call `TextAnalysis.ApplyLineRules`.** Otherwise the space after a Hebrew word at the end of an English line stands on the wrong side of it. The rule of Unicode stops at a mark such as U+200F after the space. `TextLayout` does not: it gives the level of the paragraph to all that needs no room at the end. Let a piece also end where the levels change by the call. If its new direction is not that of `IsRightToLeft`, its carets count from the other side: `piece.Advance - piece.GetOffset(index)`.
- **A line must end at a place with `TextBoundaries.MandatoryLine`**, such as after U+2028, also if more text fits.
- **Letter spacing and straight sides:** get the lengths with `CopyAdvances`, add to them, and give them to `CreateRun`. Turn off ligatures for a text with letter spacing.
- **Below the mouse:** add up `CopyAdvances` from the start of the text. `GetOffset` adds them up itself each time, so do not call it for each character.

**Where a line can end**

- `LineBreakOptions` has `line-break` and `word-break` of CSS as `Strictness` and `WordBreak`. `LineBreakPart` gives them to parts of a paragraph.
- `LineBreakStrictness.Default` is what `TextLayout` does: the rules of Unicode without a change. For `line-break: auto`, take `Normal`, which has what all browsers do: `23/Jan` and `!important` stay together.
- `Language` matters for Chinese and Japanese with `Loose` and `Normal`.
- **`overflow-wrap` is no option**, because it depends on the width. It cuts a word only if the word is longer than a whole line: look for the last place with `TextBoundaries.Line` that fits, and only if there is none for the last one with `TextBoundaries.Character`. `LineBreakStrictness.Anywhere` is `line-break: anywhere`, which cuts words also where a space comes before them. For the smallest width of a box, `overflow-wrap: anywhere` counts the places between characters, and `break-word` does not.
- **Thai, Lao, Khmer and Burmese** have no spaces between words. An `IWordSegmenter` knows the words, such as `DictionaryWordSegmenter.Shared` of the package [`XenoAtom.Drawing.Text.Words`](text.md#words-without-spaces). Without one, or for a language that it does not know, a line can end between any two of their characters.

**How a run is drawn**

- `DrawGlyphs` takes `GlyphOptions`, for what one text does not take from the frame. `IsGray` is for a text over something that is not opaque, and it is all that `-webkit-font-smoothing: antialiased` means here. `IsExact` is for a text that moves or zooms slowly.
- **A page that zooms below two fingers** needs no other way: draw the same runs with the matrix of each frame. Each glyph gets an image of its new size then, which takes a few milliseconds for a full page at 3072 × 2048.
- **For `-webkit-text-stroke` or `background-clip: text`,** add the outlines to a path with `PathBuilder.AddGlyphs`. A stroke of it or a clip is then as any other.

**A text that is new in each frame**

Letters that wave, or a label that follows the mouse with each letter, have other places in each frame. For them, `CopyGlyphs` writes the glyphs and their places into memory of the caller, and a `GlyphSpan` draws them from there:

```csharp
using var shaper = new TextShaper(); // Keep it: it knows the glyphs of a text that comes again
ShapedText text = shaper.Shape("Wave", new TextRange(0, 4), font, default);
Span<uint> glyphs = stackalloc uint[text.GlyphCount];
Span<PointF64> positions = stackalloc PointF64[text.GlyphCount];
text.CopyGlyphs(new PointF64(20, 40), glyphs, positions);

double seconds = Environment.TickCount64 / 1000.0;
for (int i = 0; i < positions.Length; i++)
{
    positions[i] += new SizeF64(0, 4 * Math.Sin(seconds * 6 + i));
}
recorder.DrawGlyphs(new GlyphSpan(font.GlyphSource, font.Size, glyphs, positions), Colors.Black);
```

- The recorder copies the glyphs, so the memory is free again after the call. Once its lists are large enough, nothing is allocated.
- **A `GlyphRun` is faster for a text that stays, also if it moves as a whole.** A renderer knows it again in the next frame, with the places of its images. For a span, it looks for the image of each glyph in each frame.
- The images themselves stay for the next frames in both cases. They belong to the font, the size, the look and the glyph, and not to a run.
