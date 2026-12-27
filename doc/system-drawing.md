# Coming from System.Drawing

| `System.Drawing` | Here |
| :--- | :--- |
| `Graphics` | `PictureRecorder`, see [Drawing](drawing.md). It only records: `ToBitmap` or a [renderer](rendering.md) makes the pixels |
| `Graphics.Clear(color)` | `RenderOptions.Background`. `PictureRecorder.Clear` removes what was recorded |
| `Brush` | [`Paint`](paints.md): a color, a gradient or an image. There is nothing to dispose |
| `Pen` | [`Stroke`](paths.md#strokes) for the width, the joins and the dashes, and a `Paint` for the color |
| `Pen.DashStyle` | `Stroke.Dashes`, with lengths that are not multiples of the width: `Dash` is `[3 * width, width]`, `Dot` is `[width, width]`, and `DashDot` is `[3 * width, width, width, width]` |
| `FillRectangle`, `DrawRectangle` | `FillRect`, `StrokeRect`, and so on for ellipses, lines and paths |
| `GraphicsPath` | `PathBuilder` makes a `GeometryPath`, see [Paths](paths.md) |
| `TranslateTransform`, `RotateTransform`, `Save`, `Restore` | The matrix is a parameter of each call. Record several shapes as a `Picture` to move them together |
| `SetClip` | `Clip`, which ends with its `using` |
| `DrawString`, `MeasureString` | `TextLayout.Create`, then `Draw`, `Width` and `Height`, see [Text](text.md) |
| `StringFormat` | `TextLayoutOptions`. In place of a `LineAlignment`, [compute the place](text.md#a-layout) from the `Height` |
| `Font`, `FontFamily` | `FontCollection.System.GetFont(family, size)`, see [Fonts](fonts.md) |
| `Image.FromFile`, `Image.Save` | `Bitmap.Load`, `Bitmap.Save`, see [Images](images.md) |
| `Bitmap.LockBits` | `WritableBitmap.LockWrite`, see [Pixels that change](images.md#pixels-that-change) |
| `GetThumbnailImage` | `BitmapDecodeOptions.MinSize`, or `DrawImage` into a small picture |
| `SmoothingMode` | Edges are smooth by default. A [`SharpEdges`](drawing.md#sharp-edges) scope turns off smoothing for shapes, clips and images |
| `TextRenderingHint`, `InterpolationMode` | [`RenderOptions`](rendering.md#options) has the options for text, and [`ImageOptions.Filter`](images.md#filters) the one for images |

**What is different**

- **The four numbers of a rectangle are its edges.** `new Rectangle(x, y, width, height)` is `RectF64.FromSize(x, y, width, height)`.
- **Angles are in radians**, not in degrees.
- **What happens first is written first in a matrix.** `TranslateTransform(200, 160)` and then `RotateTransform(30)` turns a shape and then moves it. Here, this is `Matrix3x2F64.CreateRotation(Math.PI / 6) * Matrix3x2F64.CreateTranslation(200, 160)`.
- **The size of a font has the unit of the picture**, and not points. With a pixel as the unit, 12 points are 16 at 96 DPI.
- **The place of a text is its top left corner**, without the space that `DrawString` leaves around it.
- **Colors are mixed in another way:** transparent ones in linear light, and the ones of a gradient in Oklab. `System.Drawing` mixes the numbers of sRGB. For this, set `BlendSpace = BlendSpace.EncodedSrgb` in the `RenderOptions`, and `Interpolation = ColorSpace.EncodedSrgb` in each gradient.
- **Only a few things have to be disposed:** a `TextLayoutBuilder`, the lock of a `WritableBitmap`, and what belongs to the GPU. `Clip` and `Layer` end with their `using`.
