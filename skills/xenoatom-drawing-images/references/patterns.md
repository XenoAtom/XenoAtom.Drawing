# Images as a paint

An `ImagePattern` is a paint, so it fills rectangles, paths, strokes and text.

```csharp
// Repeat a small tile over the page
recorder.FillRect(new RectF64(0, 0, 800, 600), new ImagePattern(paper)
{
    TileX = ImageTile.Repeat,
    TileY = ImageTile.Repeat,
});

// A round avatar
recorder.FillEllipse(circle, new ImagePattern(photo)
{
    Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, photo.Width, photo.Height), circle),
});
```

- **The image starts at (0, 0) of the shape's space**, and one pixel is one unit. `Transform` takes pixels of the image to units.
- The matrix of the draw call moves shape and pattern together.
- The pattern never changes. Keep it when you draw it again.

| `ImageTile` | After the edge |
| :--- | :--- |
| `Clamp`, the default | The last pixels go on |
| `Repeat` | The image again |
| `Mirror` | The image again, mirrored each time |
| `None` | Nothing |

| Property | |
| :--- | :--- |
| `Source` | Repeats only this part of the image, in pixels |
| `Filter` | As for `DrawImage` |

## A tile of a given size

A tile of 64 pixels that shall be 16 units wide, starting at the corner of a card:

```csharp
var texture = new ImagePattern(paper)
{
    TileX = ImageTile.Repeat,
    TileY = ImageTile.Repeat,
    Transform = Matrix3x2F64.CreateScale(16.0 / 64) * Matrix3x2F64.CreateTranslation(card.Left, card.Top),
};
recorder.FillRoundedRect(new RoundedRectF64(card, 8), texture);
```

## Repeat a drawing

For a checkerboard, hatching or dots, record one tile and wrap it in a `PictureImage`. See [picture-image.md](picture-image.md). For plain stripes a `LinearGradient` with hard stops and `GradientSpread.Repeat` is simpler:

```csharp
var hatch = new LinearGradient(new(0, 0), new(6, 6), [new(0, Colors.Gray), new(0.2, Colors.Gray), new(0.2, Colors.Transparent), new(1, Colors.Transparent)])
{
    Spread = GradientSpread.Repeat,
};
recorder.FillRect(card, hatch);
```

Text with an image inside: `layout.Draw(recorder.CreateTextTarget(pattern), place)`, where the pattern is in the coordinates of the layout.
