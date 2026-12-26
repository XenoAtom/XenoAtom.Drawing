# Coming from System.Drawing

| `System.Drawing` | Here |
| :--- | :--- |
| `Graphics` | `PictureRecorder`, see [Drawing](drawing.md). It only records: `ToBitmap` or a [renderer](vulkan.md) makes the pixels |
| `Graphics.Clear(color)` | `RenderOptions.Background`. `PictureRecorder.Clear` removes what was recorded |
| `Brush` | [`Paint`](paints.md): a color, a gradient or an image. There is nothing to dispose |
| `Pen` | [`Stroke`](paths.md#strokes) for the width, the joins and the dashes, and a `Paint` for the color |
| `FillRectangle`, `DrawRectangle` | `FillRect`, `StrokeRect`, and so on for ellipses, lines and paths |
| `GraphicsPath` | `PathBuilder` makes a `GeometryPath`, see [Paths](paths.md) |
| `TranslateTransform`, `RotateTransform`, `Save`, `Restore` | The matrix is a parameter of each call. Record several shapes as a `Picture` to move them together |
| `SetClip` | `Clip`, which ends with its `using` |
| `DrawString`, `MeasureString` | `TextLayout.Create`, then `Draw`, `Width` and `Height`, see [Text](text.md) |
| `StringFormat` | `TextLayoutOptions` |
| `Font`, `FontFamily` | `FontCollection.System.GetFont(family, size)`, see [Fonts](fonts.md) |
| `Image.FromFile`, `Image.Save` | `Bitmap.Load`, `Bitmap.Save`, see [Images](images.md) |
| `Bitmap.LockBits` | `WritableBitmap.LockWrite`, see [Pixels that change](images.md#pixels-that-change) |
| `GetThumbnailImage` | `BitmapDecodeOptions.MinSize`, or `DrawImage` into a small picture |
| `SmoothingMode`, `TextRenderingHint`, `InterpolationMode` | Edges and text are always smooth. [`RenderOptions`](vulkan.md#colors-and-formats) has the options for text, and [`ImageOptions.Filter`](images.md#filters) the one for images |

**What is different**

- **The four numbers of a rectangle are its edges.** `new Rectangle(x, y, width, height)` is `RectF64.FromSize(x, y, width, height)`.
- **Angles are in radians**, not in degrees.
- **The size of a font has the unit of the picture**, and not points. With a pixel as the unit, 12 points are 16 at 96 DPI.
- **The place of a text is its top left corner**, without the space that `DrawString` leaves around it.
- **Transparent colors are mixed in linear light.** `RenderOptions.BlendSpace` mixes the numbers of sRGB, as `System.Drawing` does.
- **Nothing has to be disposed**, except the lock of a `WritableBitmap`, a `TextLayoutBuilder`, and what belongs to the GPU.
