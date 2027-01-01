# Blur

```csharp
using (recorder.Clip(card))                               // a hard edge. Leave it out for a soft one
using (recorder.Layer(new LayerOptions { Blur = 16 }))    // blur(8px) of CSS
{
    recorder.DrawImage(photo, card);
}
```

- **The number is twice the standard deviation.** That is about how far the color visibly reaches.
- The blur reaches over the content on all sides. At the edge of an image it mixes with transparent, so the edge gets lighter. Draw the image larger than the clip by the blur, or use a `BlurFilter` with edges:

```csharp
private static readonly BlurFilter s_soft = new(16) { Edges = ImageTile.Clamp };

void DrawSoftPhoto()
{
    using (recorder.Clip(card))
    using (recorder.Layer(new LayerOptions { Filter = s_soft }))
    {
        recorder.DrawImage(photo, card);
    }
}
```

- Only one direction: `new BlurFilter(new SizeF64(20, 0))`.
- The blur grows with the matrix of the picture, and with the scale of the screen.
- To blur what is **behind** something, see [glass.md](glass.md).

## Speed

- Limit it with a `Clip`. The cost goes with the area.
- `BlurQuality.Fast` is much cheaper for large blurs and hardly differs. Set it for all in `RenderOptions.BlurQuality`, or for one in `LayerOptions.BlurQuality`, `BlurFilter.Quality`, `DropShadowFilter.Quality` and `Backdrop.BlurQuality`. The default is `Exact`.
- A blurred background that stays the same belongs into a `PictureImage`, with few pixels: a blur of 40 needs no more than a quarter of the resolution.

```csharp
// Once, when the image or the size changes
var part = new PictureRecorder();
using (part.Layer(new LayerOptions { Blur = 60 }))
{
    part.DrawImage(photo, new RectF64(-60, -60, 860, 660)); // larger than the window of 800 x 600
}
var wallpaper = new PictureImage(part.Finish(), new RectF64(0, 0, 800, 600), new Size32(200, 150));

// In each frame
recorder.DrawImage(wallpaper, new RectF64(0, 0, 800, 600));
```

- For the shadow of a box never use a blurred layer. `DrawShadow` is made for it.
