# Glyphs

A `GlyphRun` is a list of glyph numbers with places, from one source at one size. It never changes. Keep it.

```csharp
var run = new GlyphRun(font.GlyphSource, font.Size, glyphs: [36, 37], positions: [new(20, 40), new(34, 40)]); // baselines
recorder.DrawGlyphs(run, Colors.Black);
```

The numbers are glyphs of the font, not characters. Get them from a `TextShaper` or from `TextLayout.Runs`.

| To | Use |
| :--- | :--- |
| Move, turn or scale all | A matrix in `DrawGlyphs` |
| Move each letter in each frame | `GlyphSpan`, a struct over your own arrays. The recorder copies it |
| Turn each glyph | `GlyphRotation` per glyph |
| Know the box of the ink | `run.Bounds` |
| Draw a part | `run.Slice(start, count)` |
| Get outlines | `PathBuilder.AddGlyphs(run)` |
| Leave gaps in an underline | `run.GetInk(top, bottom, spans)` |
| Find the font again | `Font.TryGetFont(run.Source, out var font)` |

## Letters that bounce

```csharp
void DrawBouncing(GlyphRun source, double time, PointF64[] places) // places.Length == source.Count
{
    for (var i = 0; i < places.Length; i++)
    {
        places[i] = source.Positions[i] + new SizeF64(0, -8 * Math.Abs(Math.Sin(time * 4 + i * 0.5)));
    }
    recorder.DrawGlyphs(new GlyphSpan(source.Source, source.Size, source.Glyphs, places), Colors.Black, new GlyphOptions { IsExact = true });
}
```

## Icons of your own as glyphs

Good for hundreds of small icons in one color: they are cached as letters are.

```csharp
var icons = new IconSource(leaf, heart); // keep it
var row = new GlyphRun(icons, size: 1, glyphs: [0, 1], positions: [new(10, 10), new(70, 10)]);
recorder.DrawGlyphs(row, Colors.Black);

sealed class IconSource(params GeometryPath[] paths) : GlyphSource
{
    private readonly GeometryPath[] _paths = [.. paths];

    public override GlyphKind GetKind(uint glyph) => glyph < _paths.Length ? GlyphKind.Outline : GlyphKind.Empty;

    public override RectF64 GetBounds(uint glyph) => glyph < _paths.Length ? _paths[glyph].Bounds : default;

    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        if (glyph >= _paths.Length)
        {
            return false;
        }
        builder.AddPath(_paths[glyph]);
        return true;
    }
}
```

- The size multiplies the coordinates of the outline. For paths made for a 24 unit square, size 2 gives 48 units.
- The same number must always give the same shape. Several threads can ask at once.
- For icons with colors of their own, return `GlyphKind.Painting` and draw in `TryPaint` with the `IGlyphPainter`.

## An icon font as a file

It is a font like any other: `new Font(FontFace.Load("icons.ttf"), 20)` and the character of the icon, `TextLayout.Create("\uE001", style)`.

## Receive the glyphs of a layout

Implement `ITextTarget` to send text to another renderer or a file. `layout.Draw(target, place)` calls it with runs, rectangles of decorations, colors and matrices. With `TextLayoutOptions.IncludeTextInGlyphs`, `GlyphRun.Text` and `Clusters` connect each glyph with its characters.
