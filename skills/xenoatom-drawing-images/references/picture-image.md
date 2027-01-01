# A picture as an image

A `PictureImage` draws a `Picture` once and keeps the pixels.

```csharp
// This part of the picture, in so many pixels
var map = new PictureImage(picture, new RectF64(0, 0, 800, 600), new Size32(1600, 1200)); // keep it
recorder.DrawImage(map, new RectF64(0, 0, 800, 600), Matrix3x2F64.CreateRotation(0.2));
```

Use it for:

- a large drawing that turns or zooms in an animation
- an expensive filter or noise that does not change
- a tile that repeats

For other static content draw the `Picture` itself: it stays sharp at each scale, and the GPU keeps its work anyway.

- **You choose the pixels.** Take as many as the image covers on the screen, with the screen scale. Too few are soft. Above 16,777,216 the renderer takes fewer.
- **Renderers cache it by reference.** A new object in each frame draws everything again.
- It starts transparent. Blend modes, `ClearRect` and glass in it do not see what is below.
- Text in it has gray edges.
- `BlendSpace` can differ from the one of the frame: `new PictureImage(…) { BlendSpace = BlendSpace.EncodedSrgb }`.

## Tiles

A checkerboard, as behind transparent images. One tile of 16 x 16 units with 32 x 32 pixels for a 2x screen:

```csharp
var part = new PictureRecorder();
part.FillRect(new RectF64(0, 0, 16, 16), Colors.White);
part.FillRect(new RectF64(0, 0, 8, 8), Colors.LightGray);
part.FillRect(new RectF64(8, 8, 16, 16), Colors.LightGray);
var tile = new PictureImage(part.Finish(), new RectF64(0, 0, 16, 16), new Size32(32, 32));

var checkers = new ImagePattern(tile)
{
    TileX = ImageTile.Repeat,
    TileY = ImageTile.Repeat,
    Transform = Matrix3x2F64.CreateScale(0.5), // a pixel of the tile is half a unit
};
recorder.FillRect(card, checkers);
```

A pattern counts in pixels of the image, so the scale of `Transform` is units divided by pixels. Use whole pixels for the tile, otherwise lines show between the tiles.

To get a `Bitmap` instead, for a file or for pixels to read: `picture.ToBitmap(size, options)`.
