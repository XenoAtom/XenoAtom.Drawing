# Drawing without a GPU

`XenoAtom.Drawing` can draw a `Picture` itself, into memory: for files, servers, tools, tests, and windows on a computer without Vulkan. It needs no driver and no native library, and the pixels are [nearly the same](#what-is-different-from-the-gpu) as with the [GPU](vulkan.md). See [Drawing](drawing.md) for how to make a picture. All pictures of the [gallery](gallery.md) come from this renderer, such as this one:

![A music player with a cover of paper lanterns over a lake, a list of songs on glass, and the wave of the song](img/gallery/music-player.png)

## A picture in a file

`ToBitmap` of a picture or a recorder draws into a new [`Bitmap`](images.md), which can be saved:

```csharp
var twice = new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(2) };
picture.ToBitmap(new(1280, 720), twice).Save("picture.png");
```

Without a `Background`, the file is transparent where the picture draws nothing. The [`RenderOptions`](rendering.md#options) are the ones of the other renderer.

## Many frames

For more than one picture, keep a `BitmapRenderer`. After the first frames, it allocates nothing any more. There is nothing to dispose.

```csharp
var renderer = new BitmapRenderer();
var target = new WritableBitmap(new Size32(1280, 720), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
var recorder = new PictureRecorder();

// For each frame
recorder.Clear();
DrawFrame(recorder);
renderer.Render(target, recorder, new RenderOptions { Background = Colors.White });
```

The target is a [`WritableBitmap`](images.md#pixels-that-change), or a `BitmapSpan` over memory of somebody else, such as the pixels of a window, a video frame, or a file that is mapped into memory. All formats of a `BitmapSpan` can be drawn into, also the ones with half floats or with a stride. The pixels of a window with transparency are `Bgra8Srgb` with [`PremultipliedEncoded`](images.md#pixels-of-other-libraries), and without it `Opaque`.

- **With a `Background`,** all pixels of the target are written, or of the `Area`, and none is read. So do not clear the target before.
- **Without one,** the picture is drawn over what is there. Pixels that it does not touch are neither read nor written.
- **With an `Area`,** only its pixels are written, and they are the ones of a complete frame. A [`RedrawHistory`](redraw.md) finds what has changed. A new bitmap is transparent outside of the area.

A picture can be drawn into a bitmap that it shows: the renderer copies the pixels of each `WritableBitmap` that have changed before it draws anything, also of one that cannot be seen. Only one thread at a time can use a renderer.

## Threads

If a picture takes longer than about a tenth of a millisecond, threads of the thread pool help the one that calls. None stays alive for this, and their number does not change a single bit.

**On a server that draws many pictures at the same time, set `MaxThreads` to 1.** Then each picture takes one thread, and all of them together take the least time:

```csharp
var renderer = new BitmapRenderer { MaxThreads = 1 };
```

## What makes it fast

1. **A `Background`,** or a first shape that fills the target with one color. What lies below something opaque is not drawn.
2. **A renderer that stays.** It keeps the images of small glyphs, and its memory. An object that is drawn again, such as a `Bitmap`, keeps the smaller copies of itself.
3. **`BlendSpace.EncodedSrgb`,** if its colors are fine for you. Colors are blended in linear light by default, which takes up to 30 % more time. Text costs the same. Scaled images take longer with it, because they are always mixed in linear light.
4. **Text over one color.** Its pixels are looked up in a table. Text over a gradient or an image takes several times as long.
5. **An image with `BitmapAlpha.Opaque` at its own size, on whole pixels,** such as a frame of a video. Where nothing is drawn over it, its pixels are only copied, if it has the format of the target or only red and blue in the other order. Over one color, it can also have an opacity, such as a photo that fades in: with 8 bits for each color, its pixels are then looked up.
6. **`BitmapAlpha.Opaque` for a scaled image** too. With an alpha, it takes 30 to 40 % longer. Below 0.71 of its size, two [copies](images.md#smaller-copies) of an image are mixed, which takes about 1.5 times as long as at 0.8. At exactly 1/2 or 1/4, on whole pixels, one copy is enough, and it takes less than half the time of the mix. A copied image, as in the point before, is 6 to 20 times as fast as an opaque one that is scaled.

A path is cut into cells again in each frame, also if the same object comes back. So, unlike with the GPU, a list that scrolls by parts of a pixel takes no more time. Its text looks better [with whole pixels](text.md#text-that-scrolls), though.

## Memory and limits

The names in brackets are the kinds of limits in the [`RenderResult`](rendering.md#when-something-is-missing) of a frame that lacks something.

- **A frame** takes about 1 GB at most, plus up to 512 MB of blur pixels. When the array for blurs grows, the old and new arrays can briefly take up to 1 GB together. A picture that needs more space than the frame allows is drawn in parts, with the same pixels, but slower. Before it divides a part, the renderer asks if smaller ones need less. If they do not, or after 64 parts, what does not fit is left out: the last ones of more than a million shapes that all cover the window, for example (`Shapes`), or of many planes or backdrops above each other (`LayerPixels`).
- **What a renderer keeps** for the next frame is in [Memory](memory.md#what-is-kept).
- **A picture** is drawn up to its first 4,194,304 commands (`Shapes`). A `PictureImage` that only comes after them is missing too, because the renderer draws the images first. What is in more than 64 clips or 64 layers is not drawn (`Nesting`).
- **An image** has up to 65,535 pixels in one direction. A larger one is drawn from a smaller copy, and is less sharp (`ImageSize`). For a [preview of a very large bitmap](images.md#very-large-images) the renderer can skip the levels between the bitmap and the ones the draw reads.
- **A [`PictureImage`](images.md#a-picture-as-an-image)** has up to 16,777,216 pixels, and 65,535 in one direction. A larger one is drawn with fewer (`ImageSize`).
- **All blurs of a picture** can read 256 times as many pixels as the target has, or 67,108,864 if this is more. A pixel of a [`ConvolutionFilter`](effects.md#several-steps) with more than 64 factors counts once for every 64 of them. The layers and backdrops after that are left out (`LayerPixels`).

The time has no limit of its own: it grows with the pixels that all shapes cover together, and a small picture can draw others very often. So draw the [pictures of strangers](rendering.md#pictures-of-strangers) with a limit for their work (`Work`).

With either kind of target and a picture or recorder, `BitmapRenderer.Render` takes an optional `CancellationToken` after `RenderOptions`. Pass one to stop a frame that takes too long.

```csharp
var renderer = new BitmapRenderer();
using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromMilliseconds(50));
var options = new RenderOptions { Background = Colors.White };
try
{
    renderer.Render(target, picture, options, stop.Token);
}
catch (OperationCanceledException error) when (error.CancellationToken == stop.Token)
{
    // Do not show the frame or call history.EndFrame(result).
}
```

The renderer checks the token during preparation and drawing. Code you supply, such as a glyph source or codec, can run to completion. The timeout is no guarantee of when the call returns.

An already cancelled token changes nothing. Otherwise the area can have both old and new pixels. When the exception reaches you, all workers have stopped writing and you can use the renderer again. A [redraw history](redraw.md) keeps the changes until `EndFrame`. Draw the same area again with its background and the same inputs. Without a background, restore the original pixels first. With `ContinuesTarget`, discard the canvas. [DrawingSurface.Render](surfaces.md) takes no token on either renderer. For cancellable drawing, use a separate bitmap.

## What is different from the GPU

Both renderers use the same formulas, and tests compare them. The CPU always computes with floats, and rounds once, at the end. A target with 8 bits on the GPU rounds after each shape. Next to a target with floats, a pixel differs by 1 of 255 at most, except here:

- **Where contours of a path overlap,** where the edge of a shape meets the one of a clip, and in a seamless layer, 16 samples decide. In a few pixels, up to three of them can be on the other side of an edge.
- **Where an image is enlarged, reduced or turned,** a place that is nearly in the middle between two others can be rounded to the other one, in about one of 20,000 pixels.
- **A blend mode or a backdrop in a seamless layer** ends the shared samples only in the cells of 16 × 16 pixels that it touches. The GPU ends them in the whole layer, so there can be a seam there between a shape before it and one after it.
- **Colors that are brighter than white** are limited to the largest number of a target with half floats, 65,504. The GPU does this after each shape, and here it is done once for the finished pixel. So a half-transparent shape over such a color can look different.
- **Limits:** on the GPU, each step of a blur counts as one of the 64 layers. Here it does not.
- **An image that only the GPU can read,** a `TextureImage`, is replaced by its `Fallback`. If it has none, `Render` throws a `NotSupportedException` before it changes a pixel.
- **Gain maps and HDR roll-off** use the same formulas and level selection as the GPU. On an Apple M4 Pro, re-applying a 4000 × 3000 gain-map photo at 1:1 when `Headroom` moves takes about 7 ms on 8 threads (58 ms on 1 thread) with zero managed allocations.

In targets with 8 and 10 bits, gradients and shadows have a [pattern against bands](paints.md#no-bands), the same one with both renderers. Where several of them lie over each other, it adds up. In a picture with many shadows, both renderers are up to 3 steps of 255 away from the exact color, and up to 2 from each other.
