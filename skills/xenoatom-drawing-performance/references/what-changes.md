# What counts as a change

| You draw | `RedrawHistory` finds |
| :--- | :--- |
| A rectangle in another color | The rectangle |
| A moved shape or picture | The old and the new place |
| A `Picture` recorded again at the same place | The parts that differ |
| A `WritableBitmap` | The pixels that were written |
| An `ImageSlot` with a new content | Its place |
| Something below glass or a blur | It, and everything that the blur reaches |
| A plane in a `Space` | The plane, or the whole space when it moved |
| A texture of your own | All of it in every frame, unless `UsesExplicitInvalidation` is set |
| Another `Background`, `Transform` or other option | The whole window |

## Why is too much drawn?

Print `LastStatistics?.DrawnPixels`, or show the area:

```csharp
void ShowArea(PixelArea area, PictureRecorder overlay) // a second picture over the window, for debugging
{
    PixelArea visible = area.Intersect(new Rect32(Point32.Zero, size));
    for (var i = 0; i < visible.Count; i++)
    {
        overlay.FillRect(visible[i], Colors.Red.WithAlpha(0.2));
    }
}
```

| Cause | Repair |
| :--- | :--- |
| New gradient, filter, `PictureImage` or `Bitmap` objects in each frame | Keep them in fields. Animate filters with `FilterChange` |
| A large blur or glass lies over the change | Make the pane smaller, or the content below calmer |
| The offset of everything moves by a fraction | Round it to whole pixels |
| The scale of the frame changes, as in a zoom | Nothing to do. All pixels differ |
| `age: 0` | Look at `ImageAge`. MoltenVK and Metal always draw everything |
| `Invalidate()` in each frame | Call it only when pixels were lost |
| One `PixelArea` has few rectangles, so two far changes can become one large one | Usually fine. Two corners of a window can cost the area between them |
| `EndFrame` is never called, or with a result that is not complete | Call it. A frame with missing parts is drawn again on purpose |

## Large content that is the same

Put it into a `Picture` and draw that object in each frame. Two draws of the same object at the same place are equal at once, without a look at the content. Content that is recorded into the frame directly is compared call by call, which is still fast.

Order matters. If a shape is inserted in the middle of a long flat recording, more can differ than you see. Separate pictures for the parts of a page avoid this.
