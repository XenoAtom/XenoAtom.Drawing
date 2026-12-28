---
title: Known issues
---
# Known issues

If a font, an image or an effect looks wrong, check these limits and what you can do about them.

## Fonts and text

- **A crafted font can make HarfBuzz 15.0 loop forever.** Load [untrusted fonts](fonts.md#fonts-you-do-not-trust) and shape their text in a separate process you can stop.
- **PingFang outlines on macOS are not supported.** Let the system collection fall back to another Chinese face, such as Hiragino Sans GB.
- **Emoji lose their colors if the font has them only as SVG.** Choose a [color font](fonts.md#color-fonts) with `COLR` layers or bitmaps.
- **Small text looks lighter than in some macOS applications.** For a closer comparison in the browser, try `-webkit-font-smoothing: antialiased`.

## Images and video

| Problem | What to do |
| :--- | :--- |
| AVIF and JPEG XL have no built-in decoder | Convert the file or register an `IBitmapCodec` with [BitmapCodecs.Register](image-files.md) |
| The video decoder gives you a Direct3D 11 texture on Windows or an IOSurface on macOS | Copy the planes to memory and pass them to `VideoImage.SetPlanes` |
| Bright detail disappears in a [WritableBitmap](live-images.md) with `PeakLuminance` | Draw the `Bitmap` from `ToBitmap()` to bring the highlights into the range of the screen |

For example, take a copy after you finish writing the pixels. Keep it until the next change.

```csharp
var image = plot.ToBitmap();
recorder.DrawImage(image, card);
```

## SVG filters

Convolution and lighting filters sample neighboring pixels. There is no `kernelUnitLength` to change the sample spacing.

Record the [filter](effects.md) in a picture. Give a `PictureImage` one pixel for each step of the grid and draw it at the original size. Here the filter covers 400 by 200 units and takes a sample every two units.

```csharp
var area = RectF64.FromSize(0, 0, 400, 200);
var filtered = new PictureImage(picture, area, new Size32(200, 100));
recorder.DrawImage(filtered, area);
```

## Windows and screens

The renderer cannot tell you when a frame reached the screen. Use your own clock for animation.

## Ideas for later

| Feature | What you can do today |
| :--- | :--- |
| PDF with searchable text | For printing, render the page at printer resolution. For your own exporter, [read the picture](reading.md) with the text in its glyph runs |
| Text on a curve or beside a road | Place each glyph with [PathMeasure](text.md#text-along-a-path) and offset it across the path |
| Boolean operations on paths | Use `Clip` and `ClipOut` to draw [intersections and differences](drawing.md) |
| `miter-clip` joins | Use `LineJoin.Miter`. A corner past `MiterLimit` becomes a bevel |
| Many [planes](planes.md) moving at once | Group items that share a plane and move them together |

See [From Skia or System.Drawing](migration.md) for other features the library leaves out.
