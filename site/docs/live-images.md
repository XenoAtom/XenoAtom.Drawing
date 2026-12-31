---
title: Images that change
---
# Images that change

Show a video, a plot, an animation or an image that is still loading, without recording the picture again.

| For | Use |
| :--- | :--- |
| Pixels that your program writes | [`WritableBitmap`](#pixels-that-change) |
| An image that comes later, or is replaced | [`ImageSlot`](#replace-an-image) |
| A video | [`VideoImage`](#video) |
| A drawing that you use as an image | [`PictureImage`](#a-picture-as-an-image) |
| A 3D view | [`TextureImage`](vulkan.md#textures-of-your-program) |
| A canvas that keeps what you drew | [`DrawingSurface`](surfaces.md) |

![Three photos at different stages of loading, a van on a mountain road at sunset, and the same little house in three shapes](../img/gallery/live-images.png)

## Pixels that change

A `Picture` never changes, but the pixels of a `WritableBitmap` in it can. Each frame shows the ones of the moment:

```csharp
var plot = new WritableBitmap(new Size32(640, 480), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
recorder.DrawImage(plot, new RectF64(0, 0, 640, 480));

using (var writer = plot.LockWrite(new Rect32(100, 50, 140, 60)))
{
    for (var y = 0; y < writer.Area.Height; y++)
    {
        writer.GetRow(y).Fill(255);
    }
}
```

- **Lock only the area that changes.** Only this area is copied to the GPU and drawn again.
- **End the lock before you draw.** A renderer on another thread waits for it, and one on the same thread throws an exception.
- **If you already have the pixels,** `Write` copies them in one call.
- **`Snapshot`** gives a `Bitmap` of this moment.
- **Without a GPU,** `BitmapRenderer` keeps its own copy of each `WritableBitmap` by default so other threads wait only for the copy. Set [`ReadsWritableBitmapsDirectly`](cpu.md#reading-writable-bitmaps-directly) to read the pixels directly under the bitmap's exclusive lock and skip the second copy. A renderer on the GPU always uploads to its own texture.

## Replace an image

An `ImageSlot` is a place for an image. Record it once, and change its content as often as you want:

```csharp
var slot = new ImageSlot(new Size32(4000, 3000)); // the size of the photo
recorder.DrawImage(slot, new RectF64(0, 0, 400, 300)); // draws nothing yet

slot.SetContent(thumbnail);
slot.SetContent(photo); // later, when it is there
```

- **The content can be any image,** also a video or another slot. `null` draws nothing.
- **Any thread can set it.** One frame never shows two contents.
- **The size stays.** Content with another size is stretched to it.
- **Tell the window to draw** when [another thread sets it](redraw.md#images-that-another-thread-replaces).

A slot can also show a screen capture through a `TextureImage` from [Vulkan](vulkan.md#textures-of-your-program) or [Metal](metal.md#video).

### Show an image while it loads

A [`BitmapDecoder`](image-files.md#files-that-arrive-in-parts) knows which pixels it already has. The slot can show only those pixels:

```csharp
BitmapDecodeResult result = decoder.Decode(0, target);
slot.SetContent(target, result.Available);
```

A [pattern](images.md#patterns) or an image in [nine parts](images.md#buttons-and-bubbles) waits for all pixels.

### Play an animation

Decode into two bitmaps alternately, so one thread decodes the next frame while the renderer draws the current one:

```csharp
WritableBitmap[] targets = [decoder.CreateTarget(), decoder.CreateTarget()];

// When it is time for a frame
void ShowFrame(int frame)
{
    decoder.Decode(frame, targets[frame % 2]);
    slot.SetContent(targets[frame % 2]);
}
```

## Load only what is visible

A page can have hundreds of images. `VisibleImages` lists the ones that can be seen, and how many pixels each one covers:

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
    // Decode the file of this slot on another thread, with this MinSize
    var minSize = new Size32((int)Math.Ceiling(pixels.Width), (int)Math.Ceiling(pixels.Height));
}
```

It needs no renderer, so you can ask before the first frame. It can list an image that lies behind another shape. If the picture is too large to look at all of it, `IsComplete` is `false`.

## Video

A video decoder gives planes with brightness and color (YUV). A `VideoImage` takes them as they are, and the GPU converts them:

```csharp
var video = new VideoImage(new Size32(1920, 1080), new VideoFormat());
recorder.DrawImage(video, new RectF64(0, 0, 640, 360));

// For each frame of the video: two planes with 1920 bytes in a row, as in NV12
video.SetPlanes(new VideoPlanes(planeY, 1920, planeUV, 1920));
```

- **Any thread can call `SetPlanes`.** It copies the planes and does not wait for the GPU.
- **For planes that are on the GPU already,** call `SetTextures`. It copies nothing. Use a texture again only after the next call, and when the GPU has finished the frames that show it.
- **For a video with an alpha,** set `HasAlpha`, and pass the plane as `Alpha`. If the decoder has multiplied the colors by it, also set `IsAlphaPremultiplied`.

### Frames of a hardware decoder

On Windows, a decoder gives Direct3D 11 textures. The renderer can read one that is shared with a keyed mutex and an NT handle. If yours are not, let Direct3D copy the frame to such a texture. Nothing goes through the memory of the CPU:

```csharp
// Once for each texture of the decoder. P010 is the format for 10 bits
using var decoded = device.ImportTexture(
    TextureDescription.Texture2D(1920, 1080, 1, 1, PixelFormat.NV12, TextureUsage.Sampled),
    TextureImportDescription.FromD3D11Texture(sharedHandle));
using var y = device.CreatePlaneView(decoded, 0);
using var uv = device.CreatePlaneView(decoded, 1);

// When the decoder has written a frame and released the mutex with the key 0
var video = new VideoImage(new Size32(1920, 1080), new VideoFormat());
video.SetTextures(new VideoTextures(y, uv));

// Each time you draw the video, also when its frame is still the same
device.Submit(new SubmitDescription
{
    CommandBuffers = [commands],
    Swapchain = swapchain,
    AcquiredTextures =
        [ExternalTextureTransfer.AcquireKeyed(decoded, 0, TimeSpan.FromMilliseconds(100))],
    ReleasedTextures = [ExternalTextureTransfer.ReleaseKeyed(decoded, 0)],
});
```

- **Acquire the texture in the submission that has the commands of the renderer,** and release it there. The renderer reads it nowhere else.
- **Ask first whether the GPU can do it,** with `device.Adapter.TryGetExternalTextureProperties`. If not, copy the planes to memory and call `SetPlanes`.
- **On Linux,** import the planes with `TextureImportDescription.FromDmaBuf`.
- **On macOS,** the `VideoImage` of `XenoAtom.Drawing.Metal` shows a [`CVPixelBuffer`](metal.md#video). With Vulkan, lock it and pass its planes to `SetPlanes`.

### The format of a video

The defaults are right for usual HD video. Set what your decoder tells you:

| `VideoFormat` | Meaning | Default |
| :--- | :--- | :--- |
| `Matrix` | BT.709, BT.601 or BT.2020 | `Bt709` |
| `Subsampling` | How many pixels share one color | `Chroma420` |
| `ChromaPosition` | Where the color samples are | `Left` |
| `IsFullRange` | Black is 0 instead of 16 | `false` |
| `BitDepth`, `UsesUpperBits` | 8, 10 or 12 bits. P010 uses the upper bits | 8 |
| `IsAlphaPremultiplied` | The colors are multiplied by the alpha, as macOS does | `false` |
| `Profile` | The colors, such as `ColorProfile.FromCicp(9, 16)` for HDR | sRGB |
| `PeakLuminance` | The brightest light of an HDR video | Depends on the profile |

### Video without a GPU

A `VideoConverter` turns each frame into a bitmap:

```csharp
var converter = new VideoConverter(new Size32(1920, 1080), new VideoFormat());
var frame = new WritableBitmap(
    converter.Size,
    converter.Format.BitmapFormat,
    BitmapAlpha.Opaque);
recorder.DrawImage(frame, new RectF64(0, 0, 640, 360));

// For each frame of the video
converter.Convert(new VideoPlanes(planeY, 1920, planeUV, 1920), frame);
```

Decoders often give 1088 rows for a video with 1080. Tell the converter which area is visible:

```csharp
var cropped = new VideoConverter(
    new Size32(1920, 1088),
    Rect32.FromSize(0, 0, 1920, 1080),
    new VideoFormat());
```

## A picture as an image

A `PictureImage` is a [`Picture`](drawing.md#pictures) that is drawn once, and then used like a bitmap:

```csharp
// A tile of 16 × 16 units, with 32 × 32 pixels for a screen with a scale of 2
var tile = new PictureImage(picture, new RectF64(0, 0, 16, 16), new Size32(32, 32));
recorder.FillRect(new RectF64(0, 0, 800, 600), new ImagePattern(tile)
{
    TileX = ImageTile.Repeat,
    TileY = ImageTile.Repeat,
    Transform = Matrix3x2F64.CreateScale(0.5), // a pixel of the tile is half a unit
});
```

Use `PictureImage` for repeating tiles, complex rotating shapes or expensive static filters. For static content, `recorder.Draw(picture)` is simpler and keeps text sharper.

- **You choose the number of pixels.** Take as many as the image covers on the screen. Above 16,777,216 pixels, the renderer uses fewer.
- **Reuse the object.** The renderer caches its pixels by reference, like a `Bitmap`.
- **It is drawn again** when an image in it or an option of the frame changes, or when the renderer needed its memory.
- **It renders on a transparent background.** Blend modes and glass in it do not see what is below.
- **It can have its own `BlendSpace`,** for example for a web page in a program that mixes linear light.
