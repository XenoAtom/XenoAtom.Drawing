# Images

`XenoAtom.Drawing` reads PNG, JPEG, WebP, GIF, BMP and ICO, writes PNG and JPEG, and draws images in any shape.

```csharp
Bitmap photo = Bitmap.Load("photo.jpg");
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240));
photo.Save("photo.png"); // the extension chooses the format
```

| Type | What it is |
| :--- | :--- |
| `Bitmap` | Pixels that never change. All threads can use it, and there is nothing to dispose |
| `WritableBitmap` | [Pixels that change](#pixels-that-change): a video, a plot, or what a program paints itself |
| `ImageSlot` | [An image whose content is replaced](#images-that-are-replaced): one that is still loading, or an animation |
| `PictureImage` | [A picture that is drawn once](#a-picture-as-an-image), and then used as pixels: a tile, or something large that turns |
| `TextureImage` | [A texture on the GPU](vulkan.md#textures-of-the-application), such as a 3D view |
| `VideoImage` | [A video](#video), whose frames the GPU converts |
| `GainMapImage` | [A photo with a gain map](#gain-maps-and-hdr-roll-off): one file that shows SDR on normal screens and HDR when the display has headroom |

**Keep the `Bitmap` that you draw again.** A renderer copies its pixels to the GPU once, and finds them by the object. [Image files](image-files.md) has more about loading and saving: thumbnails, animations, limits, color profiles and other formats.

## Drawing

```csharp
// One picture of a sheet
recorder.DrawImage(sheet, new RectF64(10, 10, 42, 42), new ImageOptions { Source = new RectF64(64, 0, 96, 32) });

// Turned, and then also half transparent
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240), Matrix3x2F64.CreateRotation(0.1));
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240), new ImageOptions { Opacity = 0.5 }, Matrix3x2F64.CreateRotation(0.1));

// An icon in the color of the text
recorder.DrawImage(icon, new RectF64(50, 10, 82, 42), new ImageOptions { TintColor = Colors.Teal });

// With round corners
using (recorder.Clip(new RoundedRectF64(new RectF64(0, 0, 320, 240), 12)))
{
    recorder.DrawImage(photo, new RectF64(0, 0, 320, 240));
}
```

![The frames of a GIF, photos that are transparent, turned and cut out, a small cat with three filters, bubbles in nine parts, and a computed fractal](img/gallery/images.png)

The image is stretched to the destination, so give both the same proportions.

| `ImageOptions` | Meaning | Default |
| :--- | :--- | :--- |
| `Source` | The part to draw, in pixels of the image. Nothing beside it gets into the picture. Outside of the image, its border goes on | The whole image |
| `ReadsBesideSource` | Whether the filter may read the pixels around `Source`, as `drawImage` of a canvas does. Several parts that together show one image need it, or there can be lines between them | `false` |
| `Filter` | How [pixels are mixed](#filters) | `LinearMipmap` |
| `Opacity` | What the alpha is multiplied with, from 0 to 1 | 1 |
| `TintColor` | One color for all pixels. Only their alpha stays: an icon in the color of the text beside it | They keep their colors |
| `NineSliceCenter` | The middle of an image in [nine parts](#nine-parts) | Not split |
| `NineSlicePixelsPerUnit` | How many pixels of the image are in one unit of the destination, in the corners of nine parts | 1 |
| `MaxHeadroom` | Limits the display headroom for a [gain map or HDR image](#gain-maps-and-hdr-roll-off). Only lowers it; never raises above `Output.Headroom` | None |

### Filters

| `ImageFilter` | For | When the image gets smaller |
| :--- | :--- | :--- |
| `LinearMipmap` | Everything. The default | [Smaller copies](#smaller-copies) of the image are used, so nothing flickers. If only one direction gets smaller, the other one gets softer too |
| `Linear` | An image that is a bit smaller and must stay sharp | Below half of the size, pixels are skipped, and fine lines get holes |
| `Nearest` | Looking at pixels. At a scale such as 2.5, they have different sizes | Pixels are skipped |
| `Pixelated` | Pixel art, as `image-rendering: pixelated` in CSS. Each axis of the image grows to the nearest whole multiple, then scales with `Linear`, even when turned | Like `LinearMipmap` if neither axis grows to a multiple |
| `Cubic` | Enlarging: sharper than `Linear`. At an edge, it can be a bit brighter or darker than the pixels | The same as `LinearMipmap` |

An image that is drawn with its size on whole pixels of the target keeps every pixel, with each filter. This is also the fastest way to draw one. Pixels are mixed in linear light and multiplied by their alpha, so a transparent pixel leaves no dark edge. For linear filtering, the position is rounded to the nearest 1/256 of a pixel before the four neighbors are mixed.

### Smaller copies

Down to 0.71 of its size, an image is read alone. Below that, `LinearMipmap` mixes two of the image, its copy at 1/2, the one at 1/4 and so on: the two around the size whose pixels are 1.4 times as fine as those of the target.

- **They are made for the first draw that reads them.** All levels together need about a third more memory for most formats. An ordinary image that is never drawn below 0.71 of its size has none.
- **Text and photos stay sharp.** Very fine and regular lines, such as a fabric or a fence in a photo, can show a weak pattern that is not in the image.
- **At exactly 1/2, 1/4 and so on,** on whole pixels, only the copy of this size is read. Each pixel is then the mean of the ones that it covers. Without a GPU, this takes about half the time.

### Very large images

You can zoom into a scan or a map until you see each pixel. If the image is larger than a texture, or needs more than 256 MB with its smaller copies, `DrawImage` puts only the visible part on the GPU. It keeps a margin around it. When you scroll, the next part takes the pixels that it can from the last one.

**The first frame can take time.** To show the whole image, the renderer reads every pixel. On an Apple M4 Pro, a square of 23,000 × 23,000 pixels in a window of 1920 × 1080 took 48 ms with 8 bits per channel and no alpha, 84 ms with alpha, and 194 ms with 10 bits. This includes the upload and the work of the GPU.

**If the window must not wait,** prepare a small copy on another thread. For a JPEG or an icon, ask for a [`MinSize`](image-files.md) when you load it. For a bitmap that you have already, here is how to make a copy of the square above:

```csharp
var small = new PictureRecorder();
small.DrawImage(photo, new RectF64(0, 0, 3000, 3000));
Bitmap preview = small.ToBitmap(new(3000, 3000));
```

Draw `preview` until the picture needs more than 3000 pixels across, then draw `photo`. After warm-up, making this 8-bit preview on the same Mac took 54 ms and allocated 204 MB for the opaque image above. With 10 bits in the original it took 157 ms and allocated 373 MB. The first call in a fresh process took 377 ms for the opaque image.

- **At small sizes,** the renderer keeps a small copy of the whole image. It keeps it while you zoom in, so that zooming out needs no new copy.
- **On a screen from 3840 × 2160 pixels,** the [copy at 1/2](#smaller-copies) is read alone from 0.5 of the size and not from 0.35, because the part would need too much memory. A frame that still needs more than 256 MB gets it.
- **`Linear` and `Nearest`** also read a smaller copy, if the part that they need would take too much memory. So they skip fewer pixels than with a usual image.
- **Each part keeps its detail** when the same frame shows other parts of the image. Nearby parts can share a texture.
- **[Patterns](#patterns-and-images-in-other-shapes) and [nine parts](#nine-parts)** read all of the image. If it is larger than a texture can be, they are drawn from the small copy.
- **Without a GPU,** the renderer reads the original pixels directly to make the levels a preview needs. This applies when a side exceeds 16,384 pixels or the image with its levels would take more than 256 MB on a GPU. A zoom can still take time when it first needs a sharper level.
- **At the edge of a very large image,** the last square of a level can have fewer columns or rows. The other squares keep their size. A pattern still repeats at the width and height of the image.

The [`RenderResult`](rendering.md#when-something-is-missing) has `ImageSize` in `ReducedBy` if an image is less sharp because of its size. When the renderer needs a smaller copy but no pixel of it lies entirely in the valid area of a slot, it leaves the slot out and reports `ImageSize` in `OmittedBy`.

### Nine parts

A button or a frame of any size can come from one small image. `NineSliceCenter` is the part of the image that stretches, and the corners around it keep their size:

![A small image of a button, and the same drawn wide and high with round corners that stay the same](img/nine-parts.png)

```csharp
// 64 × 64 pixels for a display with a scale of 2. The corners have 16 pixels, which are 8 units.
recorder.DrawImage(button, new RectF64(20, 60, 180, 100), new ImageOptions { NineSliceCenter = new RectF64(16, 16, 48, 48), NineSlicePixelsPerUnit = 2 });
```

- A pixel of a corner is one unit of the destination, unless `NineSlicePixelsPerUnit` says something else.
- The parts between the corners stretch along their side, and the middle in both directions.
- If the destination is too small for the corners, all of them shrink by the same factor until they fit.
- `NineSliceCenter` can touch a side of the image. Then there are no corners at this side.

### Patterns, and images in other shapes

An `ImagePattern` is a [paint](paints.md). It fills any shape, any stroke and any text with an image:

```csharp
// Paper that repeats
recorder.FillRect(new RectF64(0, 0, 800, 600), new ImagePattern(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });

// A photo of 400 × 400 pixels in a circle of 100 units
recorder.FillEllipse(new RectF64(20, 20, 120, 120), new ImagePattern(photo)
{
    Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, 400, 400), new RectF64(20, 20, 120, 120)),
});
```

**A pixel of the image is one unit of the shape, and the image begins at the origin and not at the shape.** `Transform` changes both.

`Source` takes a part of the image, and only this part repeats. It stays where it is in the image, so `CreateFromRects` with the same rectangle brings it to a place. This is the upper edge of a `border-image` of CSS, whose slices have 30 pixels:

```csharp
// border: 15px solid; border-image: url(frame.png) 30 repeat;
var slice = new RectF64(30, 0, 60, 30);
recorder.FillRect(new RectF64(15, 0, 385, 15), new ImagePattern(frame)
{
    Source = slice,
    TileX = ImageTile.Repeat,
    Transform = Matrix3x2F64.CreateFromRects(slice, new RectF64(15, 0, 30, 15)),
});
```

The edges of a tile go to the nearest edges between pixels. A very small tile still shows the pixel it covers most. A tile of a `Bitmap` has smaller copies of its own. Other sources keep a larger copy if the next one would read across the edge. `MaxHeadroom` caps the display headroom of a gain map or HDR image in the pattern, in the same way as on `ImageOptions`.

| `ImageTile` | What is outside of the image, or of its `Source` |
| :--- | :--- |
| `Clamp` | Its border goes on. The default |
| `Repeat` | The image starts again |
| `Mirror` | It starts again, and every second one is mirrored |
| `None` | Nothing |

![The same small image with Clamp, Repeat, Mirror and None](img/tiles.png)

### Gain maps and HDR roll-off

A `GainMapImage` carries a base bitmap, a grayscale or 3-channel gain map, and `GainMapMetadata` (ISO/IEC 21496-1 or Ultra HDR XMP). It works anywhere a `Bitmap` does:

```csharp
GainMapImage hdrPhoto = GainMapImage.Load("sunset.jpg");
recorder.DrawImage(hdrPhoto, new RectF64(0, 0, 400, 300));
recorder.DrawImage(hdrPhoto, new RectF64(420, 0, 820, 300), new ImageOptions { MaxHeadroom = 2 });
```

- **Effective headroom and `MaxHeadroom`.** A `GainMapImage` uses `min(Output.Headroom ?? BaseHeadroom, MaxHeadroom ?? ∞)` (an `OutputCurve.Srgb` target caps `Output.Headroom` at 1). Without `Output.Headroom`, `Base` is drawn directly at no extra cost unless `MaxHeadroom` lowers an HDR base below `BaseHeadroom`. `MaxHeadroom` only lowers from what is shown without it; it changes nothing for images without a gain map or a known peak luminance, and nothing inside a `PictureImage`, whose draws have their own.
- **Non-color map data.** Gain map bytes hold encoded logarithms, not colors. They bypass sRGB decoding and color profiles, and their smaller copies average the raw map values directly.
- **Smaller copies.** A smaller copy is made of the base and of the map, each for itself, so a light of one pixel can become darker than the same photo that was made smaller after the gain.
- **HDR bitmaps and videos.** A `Bitmap` with `PeakLuminance` (from PNG `cLLI`/`mDCV`, set at construction on a `RgbaF16Linear` bitmap, or changed without copying pixels via `Bitmap.WithPeakLuminance`) and an HDR `VideoImage` (PQ or HLG, with optional `VideoFormat.PeakLuminance`) roll off highlights smoothly in Rec. 2020 linear light when `Output.Headroom` or `MaxHeadroom` is below their peak. At `Headroom = 1`, PQ white (1.0) maps to 0.875 so highlights above white stay distinct. Without `Headroom` (and without `MaxHeadroom`), pixels draw unchanged. A `WritableBitmap` keeps `PeakLuminance` for `Snapshot` and `ToBitmap`, but is not rolled off when drawn directly: draw the `Bitmap` from `ToBitmap()` if roll-off is needed.

### What draws nothing

- In `DrawImage`, a source, a center or a destination that is empty, or has a number that is infinite or `NaN`. This includes a center completely outside of the source.
- An `Opacity` that is not finite or not above 0, and so for `NineSlicePixelsPerUnit` if there is a `NineSliceCenter`.
- A `TintColor` without an alpha, or with a number that is not finite.
- An `ImagePattern` whose `Source` has a `NaN` or misses the image. The source is cut to the image, so one that goes to infinity on all sides shows the whole image.
- An `ImagePattern` or a call with a matrix that is not finite.

## Pixels

A bitmap can also come from memory. The first row is the top of the image, and rows follow each other without a gap, unless you say how many bytes one has:

```csharp
byte[] pixels = new byte[256 * 64 * 4]; // red, green, blue, alpha
var fromMemory = new Bitmap(new Size32(256, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels);

// Without an array of your own
var size = new Size32(256, 64);
Bitmap ramp = Bitmap.Create(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, size, static (pixels, size) =>
{
    for (var i = 0; i < pixels.Length; i++)
    {
        pixels[i] = (byte)(i % size.Width);
    }
});
```

| `BitmapFormat` | A pixel | Light |
| :--- | :--- | :--- |
| `Rgba8Srgb` | 4 bytes: red, green, blue, alpha. The default | sRGB |
| `Bgra8Srgb` | 4 bytes: blue, green, red, alpha | sRGB |
| `Gray8Srgb` | 1 byte, always opaque | sRGB |
| `Rgb10Srgb` | A `uint`: 10 bits each for red, green and blue, from low to high. The top two bits are set. Always opaque | sRGB |
| `RgbaF16Linear` | Four `Half`. Keeps colors that sRGB does not have, below 0 and above 1 | Linear |
| `Rgba8DisplayP3` | 4 bytes: red, green, blue, alpha, with the primaries of Display P3. Its colors are stronger than those of sRGB | sRGB |

| `BitmapAlpha` | What the alpha means |
| :--- | :--- |
| `Opaque` | There is none: all pixels have the full alpha |
| `Straight` | The colors are not multiplied by it. PNG files have this |
| `PremultipliedLinear` | The colors were multiplied by it **in linear light**, and then encoded |
| `PremultipliedEncoded` | The colors were multiplied by it **after they were encoded**. [Skia, WPF and Cairo](#pixels-of-other-libraries), windows with transparency and the canvas of a browser mean this with "premultiplied" |

With `PremultipliedEncoded`, an encoded channel above the alpha counts as the alpha. In `RgbaF16Linear` the two products are the same. Converting between them keeps every bit, even for light added at zero alpha.

A `Half` that is `NaN` is drawn as 0, and an infinite one as 65,504, the largest `Half`, with its sign. An alpha is limited to 0 to 1. The pixels of a `TextureImage` are taken as they are.

`ConvertTo` gives a bitmap in another format. It clips colors that the format does not have, and gray is the luminance. The same color has other numbers in `Rgba8DisplayP3` than in `Rgba8Srgb`, so convert such a bitmap, and never only its bytes. An alpha is never lost silently: say `BitmapAlpha.Opaque` to drop it.

**The largest bitmap** has 2,147,483,591 bytes, like each array of bytes in .NET. With 4 bytes for a pixel, this is enough for 23,170 × 23,170 pixels. A bitmap with more throws an `ArgumentException`, and a file with more gives a `BitmapDecodeException`.

### Pixels of other libraries

Skia, WPF, Cairo and many others multiply the numbers that are already encoded. Half transparent white is 128 there, and 188 in a bitmap that is `PremultipliedLinear`. The bytes do not say which one they are, so a wrong value gives wrong colors, and no exception:

| Library | Format | Here |
| :--- | :--- | :--- |
| Skia | `kPremul_SkAlphaType`, `kUnpremul_SkAlphaType` | `PremultipliedEncoded`, `Straight` |
| WPF | `PixelFormats.Pbgra32`, `PixelFormats.Bgra32` | `Bgra8Srgb` with `PremultipliedEncoded`, `Straight` |
| Cairo | `CAIRO_FORMAT_ARGB32`, on a processor that stores the low byte first | `Bgra8Srgb` with `PremultipliedEncoded` |
| Canvas of a browser | The pixels of `getImageData`, a texture of WebGL with `premultipliedAlpha` | `Straight`, `PremultipliedEncoded` |

```csharp
// A surface of Cairo, whose rows have no gaps
var fromCairo = new Bitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded, pixels);

// And back
Bitmap forCairo = photo.ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded);
```

A renderer without a GPU can also [draw into such pixels](cpu.md), for example into the memory of a window with transparency.

## Pixels that change

```csharp
var plot = new WritableBitmap(new Size32(640, 480), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

using (var writer = plot.LockWrite(new Rect32(100, 50, 140, 60)))
{
    for (var y = 0; y < writer.Area.Height; y++)
    {
        writer.GetRow(y).Fill(255);
    }
}
```

- **Give the area that changes.** Only this area is copied to the GPU and drawn again.
- **The bitmap is locked until the end of `using`**, also for a thread that draws it. So keep it short, and do not use a row after that.
- If you already have the pixels, `Write` copies them in one call, and there is no lock to end.
- In a bitmap that is `Opaque`, write the full alpha, and set the top two bits of `Rgb10Srgb`.
- `Snapshot` gives a `Bitmap` of this moment. It shares the pixels until the next write. A `Write` that replaces all pixels can skip the copy. `ToBitmap` makes a copy at once.

### Pictures with a `WritableBitmap`

A `Picture` never changes, but the pixels of a `WritableBitmap` in it can. They are the ones that the bitmap has when a renderer draws the picture. So the same picture shows a new frame of a video, without being recorded again.

`Render` reads the bitmap if its pixels have changed since the last frame. Then it waits while another thread writes, and throws an `InvalidOperationException` if its own thread still reads or writes the bitmap.

### Video

The decoder of a video gives one plane with the brightness of all pixels, and one or two smaller ones with the differences of the colors (YUV). With a GPU, a `VideoImage` takes them as they are. The picture that draws it is recorded once:

```csharp
var video = new VideoImage(new Size32(1920, 1080), new VideoFormat());
recorder.DrawImage(video, new RectF64(0, 0, 640, 360));

// For each frame of the video: planes with a stride of 1920 bytes, as in NV12
video.SetPlanes(new VideoPlanes(planeY, 1920, planeUV, 1920));
```

- **Any thread can call `SetPlanes`.** It copies the planes and never waits for the GPU. A frame of a renderer shows the last ones.
- **Planes that are already on the GPU** are not copied: give them with `SetTextures(VideoTextures)`. For these textures, the rules are those of a [`TextureImage`](vulkan.md#textures-of-the-application).
- **A hardware decoder on macOS** gives an `IOSurface`, and the CPU can read its planes. Call `IOSurfaceLock` for reading, take each plane with `IOSurfaceGetBaseAddressOfPlane` and `IOSurfaceGetBytesPerRowOfPlane`, call `SetPlanes`, and unlock the surface.
- **A small view of a large video does not flicker.** The renderer makes the smaller copies that this view needs, and none for a video at its own size.
- **`HasAlpha`** is for a video with an alpha. Without it, the video hides what is below it.

**A program without a GPU** uses a `VideoConverter`, which turns a frame into the pixels of a bitmap with the same colors. A renderer without a GPU draws only the `Fallback` of a `VideoImage`.

```csharp
var converter = new VideoConverter(new Size32(1920, 1080), new VideoFormat());
var frame = new WritableBitmap(converter.Size, converter.Format.BitmapFormat, BitmapAlpha.Opaque);
recorder.DrawImage(frame, new RectF64(0, 0, 640, 360));

// For each frame of the video
converter.Convert(new VideoPlanes(planeY, 1920, planeUV, 1920), frame);
```

The `VideoFormat` says what the numbers mean. Its default is usual video with 8 bits. A decoder tells what is different:

| `VideoFormat` | Meaning | Default |
| :--- | :--- | :--- |
| `Matrix` | How the brightness and the differences were made: BT.709, BT.601, BT.2020, or not at all | `Bt709` |
| `Subsampling` | One sample of the differences for 2 × 2 pixels, for two of them, or for each one | `Chroma420` |
| `ChromaPosition` | Where these samples are | `Left` |
| `IsFullRange` | Black is 0 and white is 255, instead of 16 and 235 | `false` |
| `BitDepth` | 8, 10 or 12 bits. With more than 8, a sample has two bytes | 8 |
| `UsesUpperBits` | The samples are in the upper bits of the two bytes, as in P010 | `false` |
| `Profile` | The primaries and the curve, such as `ColorProfile.FromCicp(9, 16)` for HDR | sRGB, as players show usual video |
| `PeakLuminance` | Peak luminance of HDR video in cd/m², used for [highlight roll-off](#gain-maps-and-hdr-roll-off) | None: 10,000 for PQ, 766 for HLG |

`BitmapFormat` tells which bitmap keeps the colors, and a `VideoImage` chooses in the same way. Usual video fits into 8 bits of sRGB, and video with 8 bits in Display P3 into `Rgba8DisplayP3`. Video with more bits, with more colors such as BT.2020, and HDR need half floats. You can choose any other format, but it may show bands or clip colors.

**The planes can be larger than the picture.** Many decoders give 1920 × 1088 pixels for a picture of 1920 × 1080, with anything in the last rows. Tell the converter which area is visible:

```csharp
var cropped = new VideoConverter(new Size32(1920, 1088), Rect32.FromSize(0, 0, 1920, 1080), new VideoFormat());
```

**A video can have an alpha**, as WebM on the web. Give its plane as `Alpha` and `StrideAlpha` of the `VideoPlanes`, and take a bitmap with `BitmapAlpha.Straight`. An opaque bitmap ignores it.

Keep the `VideoImage` or the converter for the whole video, so that a frame allocates nothing. If the size or the format changes in the middle of a stream, create another `VideoImage`, or another converter and bitmap. In an [`ImageSlot`](#images-that-are-replaced), the picture stays the same.

### Reading the changes

A program that keeps its own copy of the pixels asks what has changed:

```csharp
long revision = 0;
using (var reader = plot.LockRead())
{
    Rect32 changed = reader.GetChangesSince(revision); // the whole bitmap for 0 or a revision that is too old
    revision = reader.Revision;
    for (var y = changed.Top; y < changed.Bottom; y++)
    {
        ReadOnlySpan<byte> row = reader.GetRow(y); // all pixels of the row, also the ones beside the area
    }
}
```

## Images that are replaced

An `ImageSlot` is an image that gets its content later, and as often as you want. The picture that draws it is recorded once:

```csharp
var slot = new ImageSlot(new Size32(4000, 3000)); // the size of the photo
recorder.DrawImage(slot, new RectF64(0, 0, 400, 300)); // draws nothing yet

slot.SetContent(thumbnail);
slot.SetContent(photo); // later, when it is there
```

- **Its size never changes.** The picture sees only this size, for example in `Source` and in a pattern. A content with another size is stretched to it.
- **Every image can be the content:** a `Bitmap`, a `WritableBitmap`, a `PictureImage`, a texture, a video, or another slot. `null` draws nothing, and so does a slot that contains itself. The [`RenderResult`](rendering.md#when-something-is-missing) then has `Nesting`.
- **Any thread can call `SetContent`.** A renderer reads each slot once for a frame, so a frame never shows two contents.
- **A [`RedrawHistory`](redraw.md) finds the pixels that change.** If another thread sets the content, see [Images that another thread replaces](redraw.md#images-that-another-thread-replaces).

### Showing an image while it arrives

A [`BitmapDecoder`](image-files.md#files-that-arrive-in-parts) says which pixels it already has. The slot shows only these:

```csharp
BitmapDecodeResult result = decoder.Decode(0, target);
slot.SetContent(target, result.Available);
```

The filter and the smaller copies only use pixels inside this area.

When new rows arrive, `RedrawHistory` keeps the redraw to a strip around them for a bitmap up to 4,096 pixels on each side if the draw is outside a filter layer and the new rows change neither the mapping of pixels nor the levels it reads. A larger bitmap can need another window, so the whole draw counts as changed.

**A pattern and an image in nine parts need all pixels,** and draw nothing before. To show them while they arrive, use a bitmap with an alpha, which is transparent where nothing was decoded, and leave the area out: `slot.SetContent(target)`.

### Showing an animation

Decode the frames into two bitmaps in turns, and give the slot the one that is ready. So another thread can decode the next frame while a renderer reads this one:

```csharp
WritableBitmap[] targets = [decoder.CreateTarget(), decoder.CreateTarget()];

// When it is time for a frame
void ShowFrame(int frame)
{
    decoder.Decode(frame, targets[frame % 2]);
    slot.SetContent(targets[frame % 2]);
}
```

## Loading only what is visible

A page can have hundreds of images. `VisibleImages` says which of them can be seen, and how many pixels each one covers. So a program loads only these, and in the size that is needed:

```csharp
var images = new VisibleImages(); // keep it, then it allocates nothing

// The window, and 500 pixels below it, which come into view soon
images.Update(recorder, new Rect32(0, 0, size.Width, size.Height + 500), options.Transform);
foreach (VisibleImage visible in images.Items)
{
    if (visible.Image is ImageSlot slot && slot.GetContent(out _) is null)
    {
        LoadLater(slot, visible.Size);
    }
}

void LoadLater(ImageSlot slot, SizeF64 pixels)
{
    // Decode the file of this slot, and give the slot the bitmap. A JPEG needs less time and memory with a MinSize.
    var minSize = new Size32((int)Math.Ceiling(pixels.Width), (int)Math.Ceiling(pixels.Height));
}
```

- **It needs no renderer.** So you can ask before the first frame, and for pixels outside of the window.
- **It lists too much rather than too little.** It looks at the bounds of shapes, clips and layers, and also finds an image that lies behind another shape. One with an opacity of 0 is not listed.
- **An image is listed once,** with the largest size that it has somewhere. For a slot, `Image` is the slot itself.
- **`IsComplete` is `false`** for a picture with millions of commands or a very deep one. Then an image can be missing in the list.

## A picture as an image

A `PictureImage` is a [`Picture`](drawing.md) that a renderer draws once, and then uses as an image. It works everywhere where a `Bitmap` does:

```csharp
// A tile of 16 × 16 units. It has 32 × 32 pixels, for a screen with a scale of 2.
var tile = new PictureImage(picture, new RectF64(0, 0, 16, 16), new Size32(32, 32));
recorder.FillRect(new RectF64(0, 0, 800, 600), new ImagePattern(tile)
{
    TileX = ImageTile.Repeat,
    TileY = ImageTile.Repeat,
    Transform = Matrix3x2F64.CreateScale(0.5), // a pixel of the tile is half a unit
});
```

Use it for:

- **a tile** that is repeated many times,
- **something large with many shapes that grows or turns:** its pixels stay, and only the image moves ([times](performance.md#content-that-moves)),
- **a drawing that is shown in many places,** such as an icon.

Something that is drawn once and does not move needs none: `recorder.Draw(picture)` does less work, and its text is sharper.

- **You choose the size.** For sharp edges, the image has as many pixels as it covers on the screen. While it grows in an animation, it gets softer, so make a new one at the end.
- **It is drawn when a frame needs it.** One that nobody can see costs nothing, and all small ones of a frame are drawn together.
- **If something in it changes, it is drawn again:** a `WritableBitmap`, the content of an `ImageSlot`, or another `PictureImage`. One with a [texture of the application](vulkan.md#textures-of-the-application) in it is drawn in each frame, unless this is a renderer without a GPU, which draws the `Fallback`.
- **If another thread writes a `WritableBitmap` in it while a frame begins,** the image can show the old pixels in this frame. The next frame has the new ones.
- **It is kept by the object,** as a `Bitmap` is. So keep the `PictureImage`, and not only its picture.
- **It takes 8 bytes for each pixel,** and a third more if it is drawn so small that it needs [smaller copies](#smaller-copies). [Memory](memory.md#what-is-kept) says when they go.
- **With more than 16,777,216 pixels,** or more than the device can draw in one direction, it is drawn with fewer. The [`RenderResult`](rendering.md#when-something-is-missing) then has `ImageSize`.
- **If one contains itself,** also through other images, it draws nothing, and the result has `Nesting`.

### The difference to drawing the picture

The picture is alone on a transparent ground, and is then drawn as one image:

- A [blend mode](layers.md#blend-modes) or a [backdrop](effects.md#frosted-glass) in it does not see what is below the image.
- What is outside of its area is cut.
- Text has gray edges, also with a `SubpixelOrder`, and [small text](rendering.md#small-text) is fitted to the pixels of the image.
- Where the image is not on whole pixels of the target, or has another size, its pixels are [mixed](#filters).

If none of this is the case, both look the same.

The [`BlendSpace`](rendering.md#colors) and the options for text are those of the frame. When two windows of one renderer have different ones, the image is drawn again whenever the other window was drawn before. An image can also have a `BlendSpace` of its own, for a web page in a program that mixes linear light:

```csharp
var page = new PictureImage(picture, new RectF64(0, 0, 800, 600), new Size32(800, 600)) { BlendSpace = BlendSpace.EncodedSrgb };
```
