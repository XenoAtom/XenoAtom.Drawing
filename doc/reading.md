# Reading a picture

A [picture](drawing.md#pictures) can tell you what it draws. For example, count the glyphs in this one, including those in its layers.

```csharp
var reader = picture.Read();
long count = 0;
while (reader.MoveNext())
{
    if (reader.Kind == PictureItemKind.Glyphs)
    {
        count += reader.Glyphs.Count;
    }
}
```

A reader goes in drawing order and allocates nothing. It is a `ref struct` that stays on the stack. To keep values in a field or across an `await`, copy what you need.

A draw of another picture is one item. The example counts no glyphs inside that other picture. To visit those too, read `reader.Picture` when the kind is `Picture`.

The [ReadPicture sample](../samples/ReadPicture/PictureReplay.cs) records every item again. Run it from the root of the repository with `dotnet run --project samples/ReadPicture -c Release`. It writes `copy.png`.

## One call for each item

Use the properties in the row for the current `Kind`. The table writes `m` for `Transform`, the matrix from the space of the item to the one around it. A property for another kind throws `InvalidOperationException`.

| `PictureItemKind` | Call on the recorder |
|---|---|
| `FillRect` | `FillRect(Rect, Paint, m)` |
| `StrokeRect` | `StrokeRect(Rect, Stroke, Paint, m)` |
| `FillRoundedRect` | `FillRoundedRect(RoundedRect, Paint, m)` |
| `StrokeRoundedRect` | `StrokeRoundedRect(RoundedRect, Stroke, Paint, m)` |
| `FillEllipse` | `FillEllipse(Rect, Paint, m)` |
| `StrokeEllipse` | `StrokeEllipse(Rect, Stroke, Paint, m)` |
| `StrokeLine` | `StrokeLine(From, To, Stroke, Paint, m)` |
| `Fill` | `Fill(Path, FillRule, Paint, m)` |
| `Stroke` | `Stroke(Path, Stroke, Paint, m)` |
| `Picture` | `Draw(Picture, m)`, or `Draw(Picture, MaxWork, m)` if it has a limit |
| `Glyphs` | `DrawGlyphs(Glyphs, Paint, GlyphOptions, m)` |
| `Image` | `DrawImage(Image, Destination, ImageOptions, m)` |
| `Shadow` | `DrawShadow(RoundedRect, Shadow, m)` |
| `Backdrop` | `DrawBackdrop(RoundedRect, Backdrop, m)` |
| `ClipRect` | `Clip(Rect, m)` |
| `ClipRoundedRect` | `Clip(RoundedRect, m)` |
| `ClipPath` | `Clip(Path, FillRule, m)` |
| `ClipUnion` | `Clip(shapes)` with the paths from `GetClipShape(i)` |
| `Layer` | `Layer(LayerOptions, changes, m)` with the changes below |
| `SharpEdges` | `SharpEdges(m)` |
| `Plane` | `Plane(PlaneTransform, PlaneOptions, m)` |
| `Space` | `Space(m)` |
| `Mark` | `Mark(MarkId)` |
| `EndClip`, `EndLayer`, `EndSharpEdges`, `EndPlane`, `EndSpace`, `EndMark` | `Dispose()` on the last scope still open |

- **Clips** with `IsClipOut` use `ClipOut` in place of `Clip`. A union shows the inside of any of its `ClipShapeCount` paths. Each `ClipShape` has its own `Path`, `Transform` and `FillRule`.
- **Scopes** always have an end, even if they contain no items. Keep a stack of the `RecordingScope` values returned by the opening calls.
- **New kinds** can appear in later versions. For an exact copy, ignore an unknown item only if `CanSkip` is true. Otherwise stop and report the unsupported kind. An unknown clip could change every draw that follows it.

## Spaces

Between `Space` and `EndSpace`, the reader gives the planes and the draws between them in recording order. The renderer sorts the planes by depth and cuts them where they cross. Draws between planes form a flat plane at depth zero. Record them directly in the space.

For a plane directly in the space, `PlaneTransform` includes the matrix applied after projection and `Transform` is the identity. The space itself has its own `Transform`.

A clip around several children can appear again for each child. A mark directly in the space stands outside those clips, so the reader closes them before the mark and opens them again where needed. A mark inside a plane keeps the clips of that plane. Repeated clips can make a copy reach the [limits of a frame](rendering.md#when-something-is-missing) sooner.

Two details keep the same depth and blending on replay. A plane in a flat run comes inside a layer with default options so it stays part of that run. An empty plane can separate two flat runs. Keep it even though it draws nothing, or a `ClearRect` in the second run could erase part of the first.

## Marks

Use a mark to associate a link, a tag or an entry in a tool with the following draws. Keep the meaning of the number in your own table.

```csharp
using (recorder.Mark(42))
using (recorder.Clip(card))
{
    recorder.Draw(picture);
}
```

The reader gives `Mark` and `EndMark` with the same `MarkId`. Any `int` works, and several marks can have the same number. Marks can nest inside or around other scopes. Ending a scope ends all scopes in it. A mark with no recorded draw disappears.

Both boundaries have `CanSkip` set. Marks leave runs and layer folding alone. They change no pixels and do not count as a change for [redraw history](redraw.md).

## What survives recording

The recorder keeps what it needs to draw. It can turn a path into a rectangle or a line. A dashed stroke keeps the direction and starting point of the path. A matrix on the path alone has already moved its points. A path from a builder becomes a `GeometryPath`, and a `GlyphSpan` becomes a `GlyphRun`.

- A folded layer leaves its opacity on the draw and its matrix on the draws and clips. A flat plane can become an ordinary layer or draw. The copy can have other bounds. A plane is drawn through a page whose grid fits those bounds, so its pixels can then differ a little.
- When the recorder finds a draw outside a clip on the second recording, it can leave out a layer or simplify a clip. An edge that coincides with another can then be cut once instead of twice. For example, at a half-covered pixel, the alpha of a layer with opacity 0.5 can go from 32 to 64 out of 255.
- `ClearRect` gives a rectangular clip around an empty layer with `BlendMode.Clear`. This layer erases even though it has no content.
- An unblurred shadow gives a fill, with a cutout for an inner shadow. A blurred outer shadow gives the rectangle after spread and offset. A blurred inner shadow gives the original shape and the whole `Shadow`.
- A short backdrop gives `Backdrop`. A backdrop with a graph belongs to the options of a layer. If the recorder folded that layer, an empty layer draws the backdrop and the other draws follow it.
- Automatic clips of backdrops and blurred inner shadows and transparent rectangles for filters belong to their call. The reader gives no separate items for them.
- Draws left out during recording, even at the [nesting limit](drawing.md#pictures), are absent. A reader cannot recover them. Check `picture.IsComplete` before sending or replaying a picture if omitted nested pictures matter.

## The numbers of filters

`LayerOptions.Filter` and `LayerOptions.BackdropFilter` give the original [steps](effects.md#several-steps). Read the changes to get their final values. For example, find the length of a blur in this layer.

```csharp
static SizeF64 ReadBlur(PictureReader layer, BlurFilter blur)
{
    foreach (var change in layer.ReadFilterChanges())
    {
        if (change.Step == blur && !change.IsRegion)
        {
            return change.GetBlur();
        }
    }
    return blur.Blur;
}
```

Each changed region (`IsRegion`, `GetRegion()`) and set of changed parameters comes once, even for a step shared by both filters. For parameters, the type of `Step` tells which getters apply. For example, a drop shadow has `GetOffset()`, `GetBlur()` and `GetColor()`. Give all changes together to the new layer.

## Shared resources

The same path, glyph run, paint source, image or nested picture gives the same object each time. A picture can also occur in a `PictureFilter` or in a [`PictureImage`](images.md#a-picture-as-an-image). A tiled image is the `Image` of an `ImagePattern` in `Paint.Source`.

To reuse these objects across frames in a second process, see [Sending a picture to another process](processes.md).

An image stays the image recorded, including a `GainMapImage` or an `ImageSlot`. To read what a slot shows now, use `slot.GetContent(out var validArea)`. The rectangle is in pixels of the returned image. A slot can be empty, change between reads or refer back to itself through other images. When following references, keep a set of objects already visited. This also avoids reading the same picture thousands of times.
