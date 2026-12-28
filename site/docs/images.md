---
title: Drawing images
---
# Drawing images

Draw photos, icons, buttons and patterns in any size and shape.

```csharp
Bitmap photo = Bitmap.Load("photo.jpg");
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240));
```

**Reuse a `Bitmap` when you draw it again.** The renderer uploads it to the GPU once and caches it by reference. Bitmaps never change, are thread-safe and need no disposal.

![The frames of a GIF, photos that are transparent, turned and cut out, a small cat with three filters, bubbles in nine parts, and a computed fractal](../img/gallery/images.png)

## Crop, turn, fade and tint

```csharp
// One picture of a sheet
recorder.DrawImage(
    sheet,
    new RectF64(10, 10, 42, 42),
    new ImageOptions { Source = new RectF64(64, 0, 96, 32) });

// Turned and half transparent
recorder.DrawImage(
    photo,
    new RectF64(0, 0, 320, 240),
    new ImageOptions { Opacity = 0.5 },
    Matrix3x2F64.CreateRotation(0.1));

// An icon in the color of the text
recorder.DrawImage(
    icon,
    new RectF64(50, 10, 82, 42),
    new ImageOptions { TintColor = Colors.Teal });

// Round corners
using (recorder.Clip(new RoundedRectF64(new RectF64(0, 0, 320, 240), 12)))
{
    recorder.DrawImage(photo, new RectF64(0, 0, 320, 240));
}
```

An image stretches to fit its destination rectangle. Match their aspect ratios to avoid distortion.

| `ImageOptions` | What it does |
| :--- | :--- |
| `Source` | Draws only this part of the image, in pixels |
| `Filter` | How [pixels are mixed](#sharp-or-smooth) |
| `Opacity` | From 0 to 1 |
| `TintColor` | Gives all pixels one color, and keeps their alpha |
| `NineSliceCenter` | Splits the image into [nine parts](#buttons-and-bubbles) |
| `ReadsBesideSource` | For several parts that show one image without lines between them |
| `MaxHeadroom` | Limits the brightness of an [HDR image](#hdr-photos) |

## Sharp or smooth

The default is right for photos and icons at any size. `ImageFilter` has others:

| `ImageFilter` | Use it for |
| :--- | :--- |
| `LinearMipmap` | Everything. An image that is drawn small stays calm. The default |
| `Cubic` | Images that are drawn larger, a little sharper |
| `Pixelated` | Pixel art, at any size and angle |
| `Nearest` | Looking at single pixels |
| `Linear` | Images that are a little smaller and must stay sharp. Below half of the size, fine lines get holes |

At its native size on whole pixels, every filter copies pixels directly. This is also the fastest path.

## Buttons and bubbles

One small image can become a frame of any size. `NineSliceCenter` is the part that stretches, and the corners keep their size. If there is no room for them, they shrink together:

```csharp
// 64 × 64 pixels for a 2× display. The 16-pixel corners draw at 8 units.
recorder.DrawImage(
    button,
    new RectF64(20, 60, 180, 100),
    new ImageOptions
    {
        NineSliceCenter = new RectF64(16, 16, 48, 48),
        NineSlicePixelsPerUnit = 2,
    });
```

![A small image of a button, and the same drawn wide and high with round corners that stay the same](../img/nine-parts.png)

## Patterns

An `ImagePattern` is a [paint](paints.md), so it fills shapes, lines and text:

```csharp
// Paper that repeats
recorder.FillRect(
    new RectF64(0, 0, 800, 600),
    new ImagePattern(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });

// A photo of 400 × 400 pixels in a circle of 100 units
recorder.FillEllipse(new RectF64(20, 20, 120, 120), new ImagePattern(photo)
{
    Transform = Matrix3x2F64.CreateFromRects(
        new RectF64(0, 0, 400, 400),
        new RectF64(20, 20, 120, 120)),
});
```

**The image begins at (0, 0), not at the shape,** and one of its pixels is one unit. `Transform` moves and scales it.

| `ImageTile` | What comes after the edge |
| :--- | :--- |
| `Clamp` | The last pixels go on. The default |
| `Repeat` | The image starts again |
| `Mirror` | It starts again, mirrored each time |
| `None` | Nothing |

![The same small image with Clamp, Repeat, Mirror and None](../img/tiles.png)

`Source` repeats only a part of the image. To repeat a drawing instead of a bitmap, use a [`PictureImage`](live-images.md#a-picture-as-an-image).

## Bitmaps from memory

Row 0 is at the top of the image. Rows are tightly packed unless you pass a row stride in bytes:

```csharp
byte[] pixels = new byte[256 * 64 * 4]; // red, green, blue, alpha
var bitmap = new Bitmap(
    new Size32(256, 64),
    BitmapFormat.Rgba8Srgb,
    BitmapAlpha.Straight,
    pixels);
```

`Bitmap.Create` lets you write pixels directly without allocating your own array. For pixels that change, use a [`WritableBitmap`](live-images.md#pixels-that-change).

| `BitmapFormat` | A pixel |
| :--- | :--- |
| `Rgba8Srgb` | 4 bytes: red, green, blue, alpha. The default |
| `Bgra8Srgb` | 4 bytes: blue, green, red, alpha |
| `Gray8Srgb` | 1 byte, always opaque |
| `Rgba8DisplayP3` | 4 bytes, with the stronger colors of Display P3 |
| `Rgb10Srgb` | 10 bits for each color in a `uint`, always opaque |
| `RgbaF16Linear` | Four `Half` in linear light, for HDR and all colors |

`ConvertTo` gives a bitmap in another format.

### Choose the right alpha

Raw bytes do not tell whether color channels were premultiplied by alpha. Picking the wrong `BitmapAlpha` produces wrong edges with no exception:

| `BitmapAlpha` | Use it for |
| :--- | :--- |
| `Opaque` | Pixels without an alpha |
| `Straight` | PNG, `getImageData` of a browser, `Bgra32` of WPF, `kUnpremul` of Skia |
| `PremultipliedEncoded` | `Pbgra32` of WPF, `kPremul` of Skia, Cairo, and most others that say "premultiplied" |
| `PremultipliedLinear` | Colors that were multiplied by their alpha in linear light |

```csharp
// A surface of Cairo, whose rows have no gaps
var fromCairo = new Bitmap(
    size,
    BitmapFormat.Bgra8Srgb,
    BitmapAlpha.PremultipliedEncoded,
    pixels);

// And back
Bitmap forCairo = photo.ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded);
```

## Very large images

You can zoom into a scan or a map until you see each pixel. If an image is larger than a texture, the renderer keeps only the visible part on the GPU.

The first frame that shows all of it reads every pixel, and this can take many milliseconds. If the window must not wait, make a small copy on another thread, and draw it until you zoom in:

```csharp
var small = new PictureRecorder();
small.DrawImage(photo, new RectF64(0, 0, 3000, 3000));
Bitmap preview = small.ToBitmap(new Size32(3000, 3000));
```

For a file, ask for a [small version](image-files.md#thumbnails) when you load it.

## HDR photos

Phones store a normal photo and an HDR gain map in one file. `GainMapImage` shows the normal photo on standard screens and bright highlights on HDR screens:

```csharp
GainMapImage sunset = GainMapImage.Load("sunset.jpg");
recorder.DrawImage(sunset, new RectF64(0, 0, 400, 300));
recorder.DrawImage(sunset, new RectF64(420, 0, 820, 300), new ImageOptions { MaxHeadroom = 2 });
```

The second one is drawn as if the screen could show at most twice the light of white. Without the `Headroom` of the screen, both show the normal photo. [Wide gamut and HDR](rendering.md#wide-gamut-and-hdr) explains how to set it.

![Colors of Display P3 beside sRGB, gradients, light above normal white, and the triangles of three color spaces](../img/gallery/wide-gamut.png)
