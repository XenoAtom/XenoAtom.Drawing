---
title: Your own text engine
---
# Your own text engine

When you control line breaking yourself, use `TextShaper` to turn text into positioned glyphs.

```csharp
using var shaper = new TextShaper();
string text = "Save as…";
ShapedText label = shaper.Shape(text, new TextRange(0, text.Length), font, default);
double width = label.Advance;
recorder.DrawGlyphs(label.CreateRun(new PointF64(20, 40)), Colors.Black);
```

The point is the left end of the baseline. `Advance` is the distance to the next piece. Keep one shaper per thread for all your lines.

For a label or a paragraph in a rectangle, [TextLayout](text.md) does the whole job. To draw [icons of your own](#an-icon-font), you can start with the glyphs.

## How to make a line

| Step | What to use |
| :--- | :--- |
| Find changes of direction and script | `TextAnalysis.GetLevels` and `GetScripts` on the paragraph |
| Find places for a caret or a line break | `GetBoundaries` with `TextBoundaries.Line` also gives you `Character` and `MandatoryLine` |
| Shape a piece with one font, level and script | `TextShaper.Shape` |
| Find a font for missing characters | `TryFindMissing`, then `FontCollection.TryGetFallback` and `Shape` again |
| Fit the line | Measure with `CopyAdvances`. After `Cut`, check the width again |
| Draw from left to right | `GetVisualOrder` on the levels of the pieces in the line |

Give `Shape` the whole paragraph and a range in it. That way Arabic letters can join across a change of style. Split only between whole characters. If only the color changes, shape once and use `GetGlyphs` and `GlyphRun.Slice` to draw parts in different colors.

A cut through a ligature can change the width. For a caret inside a ligature, use `GetOffset` on the uncut piece.

![An underline with gaps, vertical text, line breaks inside words, Thai words, synthetic styles and a gradient](../img/gallery/text-lines.png)

## A paragraph

This example wraps English and Hebrew at 200 units. It keeps long words whole. It leaves out the spaces at the ends of lines when it measures and orders the pieces. The caret can still stand after those spaces.

The selection starts at index 11 and ends at 47. Look at `DrawLine` to see how to draw the parts that go in opposite directions.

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
    while (end < text.Length
        && getFont(end) == getFont(start)
        && levels[end] == levels[start]
        && scripts[end] == scripts[start])
    {
        end = GetNextCharacter(end);
    }
    AddPiece(
        new TextRange(start, end),
        getFont(start),
        new ShapingOptions
        {
            Direction = TextAnalysis.GetDirection(levels[start]),
            Script = scripts[start],
        });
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
    while (GetWidth(line) > maximum
        && FindEnd(start, end - 1) is var earlier
        && earlier > start)
    {
        end = earlier; // The glyphs at a cut can be wider than before
        line = CutLine(start, end);
    }
    DrawLine(line, start, end);
}

// A letter with an accent or an emoji is one character across several chars;
// keep it in one font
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
            FontCollection.System.TryGetFallback(
                text.AsSpan(place, missing.End - place),
                first.Size,
                first.Style,
                options.Language,
                out Font? other,
                out length);
            pieces.Add(shaper.Shape(
                text,
                new TextRange(place, place + length),
                other ?? first,
                options));
        }
    }
    if (start < range.End)
    {
        pieces.Add(shaper.Cut(shaped, new TextRange(start, range.End)));
    }
}

// The last place up to `last` where a line can end and its text fits.
// Returns the first break if nothing fits, or `start` if there is none.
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

// At the end of a line: spaces, line breaks, and invisible control characters
// such as direction marks
bool NeedsNoRoom(char c) => char.IsWhiteSpace(c) && c is not ('\u00A0' or '\u2007' or '\u202F')
    || c is '\u061C' or '\u200B' or '\u200E' or '\u200F'
    || c is (>= '\u202A' and <= '\u202E') or (>= '\u2060' and <= '\u206F') or '\uFEFF';

List<ShapedText> CutLine(int start, int end)
{
    end = GetContentEnd(start, end);
    var line = new List<ShapedText>();
    foreach (ShapedText piece in pieces)
    {
        var part = new TextRange(
            Math.Max(start, piece.Range.Start),
            Math.Min(end, piece.Range.End));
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
        var (from, to) = (
            Math.Max(selection.Start, piece.Range.Start),
            Math.Min(selection.End, piece.Range.End));
        if (from < to)
        {
            var (a, b) = (piece.GetOffset(from), piece.GetOffset(to));
            recorder.FillRect(
                new RectF64(x + Math.Min(a, b), top, x + Math.Max(a, b), top + lineHeight),
                Colors.LightSkyBlue);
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

If you keep the spaces, use `TextAnalysis.ApplyLineRules` on the levels of the line before you order its pieces. A space after a Hebrew word can belong on the other side of it.

To change where a line can end, pass `LineBreakOptions` to `GetBoundaries`. It takes the [word dictionaries](text.md#words-without-spaces) too. For different rules on parts of a paragraph, pass a list of `LineBreakPart`.

## Vertical lines

`TextAnalysis.GetUprights` tells you where to split a Japanese column. Shape the upright pieces with `IsVertical`. Turn a horizontal piece such as an English word a quarter turn clockwise.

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
    ShapedText piece = shaper.Shape(
        column,
        new TextRange(start, end),
        font,
        new ShapingOptions { IsVertical = isUpright[start] });
    if (piece.IsVertical)
    {
        recorder.DrawGlyphs(piece.CreateRun(new PointF64(middle, y)), Colors.Black);
    }
    else
    {
        // Center the turned word on the column
        double baseline = middle - (font.Metrics.Ascent - font.Metrics.Descent) / 2;
        var turn = Matrix3x2F64.CreateRotation(Math.PI / 2)
            * Matrix3x2F64.CreateTranslation(baseline, y);
        recorder.DrawGlyphs(piece.CreateRun(default), Colors.Black, turn);
    }
    y += piece.Advance;
}
```

Here the font stays the same. For a whole paragraph, split at changes of font, script and level too. `Advance` now measures how far to go down.

## Glyphs

Keep a `GlyphRun` when the glyphs move together. For letters that move independently in each frame, use `CopyGlyphs` and draw a `GlyphSpan`. The recorder copies it, so you can reuse the memory at once.

| To draw | Use |
| :--- | :--- |
| An underline with gaps for letters such as g and p | `run.GetInk(top, bottom, spans)` for the intervals to leave out |
| A stroke around letters or a clip | `PathBuilder.AddGlyphs` |
| [Text along a path](text.md#text-along-a-path) | A `GlyphRotation` per glyph |
| Small letters that move slowly | `GlyphOptions.IsExact` in `DrawGlyphs` |

To receive the glyphs of a whole layout, implement `ITextTarget`. It gets runs and rectangles with their colors and matrices. For searchable text, set `TextLayoutOptions.IncludeTextInGlyphs`. `GlyphRun.Text` then has the text and `Clusters` has a range for each glyph. Several glyphs can share a range.

## An icon font

Give each icon a number. This source uses paths drawn in a square of 24 units, with the origin at the top left. A size of 2 doubles them.

```csharp
var icons = new IconFont(leaf, heart);
var run = new GlyphRun(icons, size: 2, glyphs: [0, 1], positions: [new(10, 10), new(70, 10)]);
recorder.DrawGlyphs(run, Colors.Black);

sealed class IconFont(params GeometryPath[] paths) : GlyphSource
{
    private readonly GeometryPath[] _icons = [.. paths];

    public override GlyphKind GetKind(uint glyph)
        => glyph < _icons.Length ? GlyphKind.Outline : GlyphKind.Empty;

    public override RectF64 GetBounds(uint glyph)
        => glyph < _icons.Length ? _icons[glyph].Bounds : default;

    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        if (glyph >= _icons.Length)
        {
            return false;
        }
        builder.AddPath(_icons[glyph]);
        return true;
    }
}
```

![Letters on a curve, outlines, bouncing letters, a dashed stroke, a gradient and icons](../img/gallery/glyphs.png)

Keep the source unchanged. Several threads can ask it for the same glyph. For icons with colors of their own, return `GlyphKind.Painting` and draw them in `TryPaint` with the `IGlyphPainter` you receive.
