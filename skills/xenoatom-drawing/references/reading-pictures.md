# Read what a picture draws

For an exporter, a test, or a tool.

```csharp
static int CountGlyphs(Picture picture)
{
    var count = 0;
    var reader = picture.Read();
    while (reader.MoveNext()) // before the first item too
    {
        if (reader.Kind == PictureItemKind.Glyphs)
        {
            count += reader.Glyphs.Count;
        }
        else if (reader.Kind == PictureItemKind.Picture)
        {
            count += CountGlyphs(reader.Picture); // a nested picture is one item
        }
    }
    return count;
}
```

Look at `Kind` before you read a property. One for another kind throws `InvalidOperationException`.

| `PictureItemKind` | Properties |
| :--- | :--- |
| `FillRect`, `FillEllipse`, `StrokeRect`, `StrokeEllipse` | `Rect`, `Paint`, and `Stroke` for an outline |
| `FillRoundedRect`, `StrokeRoundedRect` | `RoundedRect`, `Paint`, `Stroke` |
| `StrokeLine` | `From`, `To`, `Stroke`, `Paint` |
| `Fill`, `Stroke` | `Path`, `Paint`, and `FillRule` or `Stroke` |
| `Glyphs` | `Glyphs` (a `GlyphRun`), `Paint`, `GlyphOptions` |
| `Image` | `Image`, `Destination`, `ImageOptions` |
| `Picture` | `Picture`, `MaxWork` |
| `Shadow`, `Backdrop` | `RoundedRect`, and `Shadow` or `Backdrop` |
| `ClipRect`, `ClipRoundedRect`, `ClipPath` | The shape, `IsClipOut` |
| `ClipUnion` | `ClipShapeCount`, `GetClipShape(i)` |
| `Layer` | `LayerOptions`, `ReadFilterChanges()` |
| `Plane` | `PlaneTransform`, `PlaneOptions` |
| `Space`, `SharpEdges` | Only `Transform` |
| `Mark` | `MarkId` |
| `EndClip`, `EndLayer`, and the other ends | |

- `Transform` takes an item to the coordinates of its parent.
- Kinds can be added later. Go on with an unknown kind only if `CanSkip` is true.
- The reader is a `ref struct`: copy what you need before an `await`.
- Calls can come back simpler. A rectangular path can be a `FillRect`, and one shape can take the opacity of its layer.

## Marks

A mark groups draws for a tool, and changes no pixel:

```csharp
using (recorder.Mark(42)) // your own number, for a link or a control
{
    recorder.Draw(picture);
}
```

You read a `Mark` item, the draws, and an `EndMark`, both with the same `MarkId`.

## Text in a picture

Glyphs have their text only if the layout was built with `TextLayoutOptions.IncludeTextInGlyphs`. Then `GlyphRun.Text` has it, and `Clusters` one range per glyph. `Font.TryGetFont(run.Source, out var font)` finds the font, for example to embed it.

To copy a picture item by item, start with the sample [PictureReplay.cs](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/ReadPicture/PictureReplay.cs).
