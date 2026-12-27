# Glyphs

**You do not need this page to draw a text:** see [Text](text.md). Read it to draw glyphs of your own, such as an icon font, or to write a renderer.

- A `GlyphRun` has the numbers of glyphs, their positions and the size of the font. It can also turn each glyph. It never changes. `DrawGlyphs` of a recorder draws it with any paint, which goes over the whole run.
- A `GlyphSpan` has the same in memory of the caller, for [a text that is new in each frame](text-lines.md#rules).
- Their `GlyphSource` gives the shape of each glyph: a font with its axes and a palette, without a size.
- An `ITextTarget` is what a whole text is drawn to: runs and rectangles, each with a color and a matrix. A `PictureRecorder` is one.

```csharp
// A font whose glyphs are icons, drawn in a square of 24 with the origin at its top left corner.
sealed class IconFont(params GeometryPath[] icons) : GlyphSource
{
    public override GlyphKind GetKind(uint glyph) => glyph < icons.Length ? GlyphKind.Outline : GlyphKind.Empty;

    public override RectF64 GetBounds(uint glyph) => glyph < icons.Length ? icons[glyph].Bounds : default;

    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        if (glyph >= icons.Length)
        {
            return false;
        }
        builder.AddPath(icons[glyph]);
        return true;
    }
}

var icons = new IconFont(leaf, heart);

// Two icons of 48 x 48. Their top left corners are at (10, 10) and (70, 10).
var run = new GlyphRun(icons, size: 2, glyphs: [0, 1], positions: [new(10, 10), new(70, 10)]);
recorder.DrawGlyphs(run, Colors.Black);
```

![A text on a curve, letters with a side, letters that bounce, dashes around letters, a gradient over a word, and icons](img/gallery/glyphs.png)

## Rules

**Space.** In the space of a glyph, the square of a font has the size 1. The origin is on the baseline and y points down, so what stands above the baseline is negative. Tables of fonts have other units and y pointing up: the source converts them.

**Size.** The run scales a glyph by its `Size` and then moves it to its position, which has the unit of the text. A source can have a square of its own, such as the icons above. Then the size is simply a scale. With the size 0, nothing is drawn, also not by a stroke around the outlines.

**Rotations.** A run can have a `GlyphRotation` for each glyph, which turns it around its origin, as in a [text along a path](text.md#a-text-along-a-path). `GlyphRotation.FromDirection(new SizeF64(rotation.Cos, rotation.Sin))` gives the same rotation, down to the last bit. `Rotations` is empty if nothing is turned, also for a slice without a turned glyph. The paint of the run does not turn with a glyph.

**Vertical lines.** `IsVertical` says that the line of the run goes down. The positions say so already, and this only matters for small glyphs: a renderer moves them to whole pixels across the line, and to quarters of a pixel along it.

**Ink.** `GetInk` finds where the ink of the glyphs lies between two heights, for [an underline with gaps](text-lines.md#lines-below-the-text).

**Text.** Nobody needs the text of a run to draw it. But a file in which somebody can search or copy needs it, and it cannot be found again from the numbers of the glyphs. So a run can have it:

- `Text` is the whole text, such as a paragraph, also for a run that shows only a part of it. `Clusters` has the part of it for each glyph. Both are missing if nobody gave them: a `TextLayout` does with `IncludeTextInGlyphs`.
- Several glyphs beside each other can have the same part, such as a letter and its marks. A ligature has a part with several characters. From right to left, the parts go backwards.
- A part without a length is not in the text, such as a hyphen at the end of a line.
- `Slice` keeps the text. If it cuts between a letter and its mark, both slices have the same part: count it once.

**Sources.** A source never changes. Other axes or another palette are another source. Another size is not, except when the font has the axis `opsz` for it.

**Heights.** A source can say how high its x and its H are, with `XHeightEm` and `CapHeightEm` as parts of the size. A renderer can then make small text sharp, by moving these heights to whole pixels. The default is 0: unknown, and nothing is moved. The icons above need nothing else.

**Threads.** Several threads can use a source and a run at the same time.

**Memory.** A source adds an outline to the `PathBuilder` of the caller, who can use one for many glyphs. To give an outline again, a source allocates nothing. `PathBuilder.AddGlyphs` adds the outlines of a whole run at their places, for a stroke or a clip. Whatever the font does, their outer contours go clockwise, as those of `AddRect` and the other shapes of the builder do. So with `FillRule.NonZero`, a shape over a letter makes no hole.

**Glyph 0** is a normal glyph: the box for a missing character. It is drawn.

**Overlaps.** The glyphs are drawn one after the other. Where two of them overlap, a transparent paint is there twice.

**Kinds.** `GetKind` says what a glyph is:

| `GlyphKind` | What a renderer does |
| :--- | :--- |
| `Empty` | Nothing. A number that the font does not have is empty too |
| `Outline` | Fills the outline of `TryGetOutline` with the paint of the text, with `FillRule.NonZero` |
| `Painting` | Calls `TryPaint` with its `IGlyphPainter`. An emoji is such a glyph |

## Rules for a renderer

- **`GetGlyphTransform` gives the matrix of a glyph**, with its size, its rotation and its position. Who only reads `Positions` draws a turned glyph upright. A glyph with a number that is infinite or `NaN` in its matrix is not drawn.
- **The identity of a source is its reference.** `XenoAtom.Drawing.Text` gives the same object for the same font while somebody uses it.
- **Keep pixels by the source and the whole scale of the glyph on the screen**, not by the size of the run. A size of 12 on a display with a scale of 2 and a size of 24 with a scale of 1 then share their pixels.
- **A cache holds a source weakly**, for example in a `ConditionalWeakTable`. Otherwise it keeps the file of a font mapped that nobody uses any more.

**Later versions can add members** to `ITextTarget` and `IGlyphPainter`. They have a body that uses the members of today, so what you write now still compiles and works.

## Paintings

`TryPaint` calls the painter step by step: push and pop of a transform, a clip or a group, fills with a color or a gradient, and bitmaps. This is enough for the layers, the bitmaps and the graphs (`COLR` version 1) of color fonts.

- **Light.** The gradients of color fonts change in linear light, with colors that are multiplied by their alpha before. What they draw, and the modes of the groups, are blended as the renderer blends everything else.
- **Color of the text.** A `GlyphColor` is a color, or the color of the text with an alpha. That is always one color. If a gradient paints the text, it is the one of its first stop, and if an image paints it, black. Then its alpha is the opacity of the paint.
- **Groups.** A group starts empty. `PopGroup` puts it on what is under it, with a `BlendMode`. The clips around the group apply once, to the whole group. Otherwise a pixel at the edge of a clip would be cut twice. The painting itself is a group too: a mode in it does not see what is below the glyph.
- **Bitmaps.** A font can have a bitmap in several sizes. The source gives the largest one, because it does not know the scale on the screen, and the renderer makes it smaller. It is a file, such as PNG, or raw pixels. As in a font, the colors of raw pixels are multiplied by the alpha after they are encoded, as in a `Bitmap` that is `PremultipliedEncoded`: half transparent white is 128.
- **Gradients.** Offsets can be below 0 and above 1. A linear gradient has two points: a source that has the third one of `COLR` turns it into two. A radial gradient paints only circles with a radius above 0.
- **Balance.** Each push has its pop, also for a damaged font. Only when the painter throws, the source calls nothing more, and the exception comes back. The source limits the depth and the number of calls, because the graph of a font can contain itself.
