# Glyphs

`XenoAtom.Drawing.Primitives` has the types that a library for fonts and a renderer share. Neither of them knows the other one. To draw a text you do not need this page: `XenoAtom.Drawing.Text` makes the runs. Read it to draw glyphs of your own, or to write a renderer.

- A `GlyphRun` has the numbers of glyphs and their positions. It never changes.
- Its `GlyphSource` gives the shape of each glyph: a font with a size, its axes and a palette.

```csharp
// A font whose glyphs are icons.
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
var run = new GlyphRun(icons, glyphs: [0, 1], positions: [new(0, 100), new(120, 100)]);
```

## Rules

**Space.** Glyphs and positions have the same unit, and y points down. The origin of a glyph is on the baseline, so what stands above it is negative. Tables of fonts have y pointing up: the source turns them around.

**Identity.** A renderer keeps the pixels of glyphs, with the source as the key. So a source never changes, and another size is another source. Create it once and keep it, or override `Equals` and `GetHashCode`.

**Threads.** Several threads can use a source and a run at the same time.

**Kinds.** `GetKind` says what a glyph is:

| `GlyphKind` | What a renderer does |
| :--- | :--- |
| `Empty` | Nothing. A number that the font does not have is empty too |
| `Outline` | Fills the outline of `TryGetOutline` with the paint of the text, with `FillRule.NonZero` |
| `Painting` | Calls `TryPaint` with its `IGlyphPainter`. An emoji is such a glyph |

## Paintings

`TryPaint` calls the painter step by step: push and pop of a transform, a clip or a group, fills with a color or a gradient, and bitmaps. This is enough for the layers, the bitmaps and the graphs (`COLR` version 1) of color fonts.

- **Light.** Color fonts want linear light for gradients and for blending, with premultiplied colors.
- **Color of the text.** A `GlyphColor` is a color, or the color of the text with an alpha.
- **Groups.** A group starts empty. `PopGroup` puts it on what is under it, with a `BlendMode`. The clips around the group apply once, to the whole group. Otherwise a pixel at the edge of a clip would be cut twice.
- **Gradients.** Offsets can be below 0 and above 1. A linear gradient has two points: a source that has the third one of `COLR` turns it into two.
- **Balance.** Each push has its pop, also for a damaged font. The source limits the depth and the number of calls, because the graph of a font can contain itself.

`ReferenceGlyphPainter` in the test helpers is a painter without any shortcut. A renderer can compare its pictures with it.
