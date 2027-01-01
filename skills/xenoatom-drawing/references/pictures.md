# Pictures

```csharp
Picture picture = recorder.Finish(); // the recorder is empty again

recorder.Draw(picture);
recorder.Draw(picture, Matrix3x2F64.CreateScale(0.5) * Matrix3x2F64.CreateTranslation(300, 0));
```

`Draw` keeps a reference and copies nothing. A picture can hold other pictures.

| Content | Use |
| :--- | :--- |
| Stays the same: a page, the rows of a list, an icon | A `Picture`, recorded once |
| New in every frame | One `PictureRecorder` with `Clear()`, given to the renderer directly. No `Finish()` |
| A small part that changes often, such as a button | Its own recorder, drawn into the frame with `recorder.Draw(button, matrix)`. This copies the content, and allocates nothing after a few frames |
| Expensive and static: many shapes, filters | A `PictureImage`, which keeps the pixels. See the skill `xenoatom-drawing-images` |

- `Draw(picture)` is not a group for opacity or blending. Put `recorder.Layer(0.5)` around it.
- `picture.Bounds` is the box of all that it draws.
- Pictures need no disposal.
- Nesting deeper than `Picture.MaxDepth` leaves parts out. `picture.IsComplete` is then `false`.

## Has it changed?

Recording is cheap, rendering is not. Record again and compare:

```csharp
var (now, before) = (new PictureRecorder(), new PictureRecorder()); // keep both

bool RecordAndCompare()
{
    now.Clear();
    DrawFrame(now);
    if (now.HasSameContent(before))
    {
        return false;
    }
    (now, before) = (before, now);
    return true;
}
```

For a window, `RedrawHistory` does this and also finds the area: see the skill `xenoatom-drawing-performance`.

## Threads

- A recorder, a `PathBuilder` and a renderer: one thread at a time.
- `Picture`, `GeometryPath`, gradients, filters, `Bitmap`: any thread, at the same time.

Record large parts in parallel, each with its own recorder, and draw the pictures into one frame:

```csharp
Picture[] parts = new Picture[4];
Parallel.For(0, parts.Length, i =>
{
    var part = new PictureRecorder();
    DrawFrame(part);
    parts[i] = part.Finish();
});
foreach (var part in parts)
{
    recorder.Draw(part);
}
```

## Pictures from others

A small picture can ask for endless work. Give it a limit, in pixels filled: `recorder.Draw(picture, maxWork: 4000L * size.Width * size.Height)`. Put a layer around it, so that its blend modes do not see yours. Then look at `RenderResult.OmittedBy`.
