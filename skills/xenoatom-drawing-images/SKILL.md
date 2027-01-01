---
name: xenoatom-drawing-images
description: Loads, saves, draws and changes images in .NET with XenoAtom.Drawing (Bitmap, WritableBitmap, DrawImage, ImagePattern, BitmapDecoder). Use for PNG, JPEG, WebP, GIF, BMP or ICO files, thumbnails, cropping, tinting, sprites, nine-slice, tiling, raw pixels, GIF playback, images still loading, video frames and HDR photos. Not for SVG files or blur.
---
# Images with XenoAtom.Drawing

```csharp
using XenoAtom.Drawing;

Bitmap photo = Bitmap.Load("photo.jpg");
var recorder = new PictureRecorder();
var place = new RectF64(20, 20, 340, 260); // left, top, right, bottom. The image is stretched to it
using (recorder.Clip(new RoundedRectF64(place, 12)))
{
    recorder.DrawImage(photo, place);
}
recorder.ToBitmap(new(360, 280), new RenderOptions { Background = Colors.White }).Save("card.png");
```

The codecs are managed code in the package `XenoAtom.Drawing`. They read PNG, JPEG, WebP, GIF, BMP, ICO and CUR, and write **PNG and JPEG only**.

## Which type

All of these are an `ImageSource`, which `DrawImage` and `ImagePattern` take.

| Type | For | Dispose |
| :--- | :--- | :--- |
| `Bitmap` | Pixels that never change. Any thread | no |
| `WritableBitmap` | Pixels that your code writes, and the target of `BitmapRenderer` | no |
| `ImageSlot` | A place whose image comes later or is replaced | no |
| `PictureImage` | A `Picture` kept as pixels: tiles, expensive static drawings | no |
| `GainMapImage` | HDR photos of phones | no |
| `VideoImage` | YUV frames, in `XenoAtom.Drawing.Vulkan` and `XenoAtom.Drawing.Metal` | no |
| `TextureImage` | A texture of your own, in the same two packages | see there |

## What goes wrong most often

- Basics, from the skill `xenoatom-drawing`: `new RectF64(left, top, right, bottom)`, or `RectF64.FromSize(left, top, width, height)`. `FillRect`, `FillRoundedRect`, `FillEllipse`, `Fill(path, …)`, `StrokeLine`. The matrix is the last argument.
- **Renderers cache images by reference.** Load once and keep the object. A new `Bitmap` in each frame is uploaded each time.
- `DrawImage` stretches. It keeps no aspect ratio: compute the rectangle, or crop with `ImageOptions.Source`.
- `Source` and `NineSliceCenter` are in **pixels of the image**, the destination in units of the picture.
- Nobody can see that a `BitmapAlpha` does not fit the pixels. The wrong one gives dark or light edges without an error. PNG-like data is `Straight`, and most native surfaces are `PremultipliedEncoded`.
- An `ImagePattern` starts at (0, 0) of the picture, not at the shape, and one pixel is one unit. Move it with `Transform`. Its default tile is `Clamp`, not `Repeat`.
- JPEG has no alpha. Draw over a color before you save.
- Close the writer of a `WritableBitmap` before you draw or save, on the same thread it throws.
- `Bitmap.Load` of an animated file gives one frame.
- To resize an image, draw it into a smaller `ToBitmap`, or load it smaller with `MinSize`.

## You want to

| To | Read |
| :--- | :--- |
| Load and save, streams, async, metadata, quality | [references/files.md](references/files.md) |
| Make thumbnails, resize, crop, convert | [references/resize.md](references/resize.md) |
| Crop, fade, tint, choose a filter, nine-slice | [references/draw.md](references/draw.md) |
| Fill a shape or text with an image, repeat it | [references/patterns.md](references/patterns.md) |
| Make a bitmap from bytes, choose format and alpha | [references/pixels.md](references/pixels.md) |
| Write pixels while they are shown (plots, emulators) | [references/writable.md](references/writable.md) |
| Show an image before it is loaded, lazy loading | [references/slots.md](references/slots.md) |
| Play or split a GIF, WebP or animated PNG | [references/animations.md](references/animations.md) |
| Show a file while it downloads | [references/progressive.md](references/progressive.md) |
| Load files from strangers | [references/untrusted.md](references/untrusted.md) |
| Cache a drawing as pixels, tile a drawing | [references/picture-image.md](references/picture-image.md) |
| Show video frames | [references/video.md](references/video.md) |
| Show HDR photos, keep wide colors | [references/hdr.md](references/hdr.md) |
| Add AVIF, TIFF or another format | [references/codec.md](references/codec.md) |
| See a complete contact sheet program | [references/example-contact-sheet.md](references/example-contact-sheet.md) |

Shapes, clips and output are in the skill `xenoatom-drawing`. Blur, masks and color effects on images are in `xenoatom-drawing-effects`.

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/images.md`, `image-files.md` and `live-images.md` beside it.
