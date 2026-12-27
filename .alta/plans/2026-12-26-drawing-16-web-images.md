---
title: "Drawing 16: images, animations and video of the web"
status: done
created: 2026-12-26
summary: A decoder that takes files in parts and gives several frames, an image whose content can be replaced, the formats GIF, APNG, WebP, BMP and ICO, all ICC profiles, and video frames in YUV.
---

# Drawing 16: images, animations and video of the web

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). Most of it needs no other plan, and touches the renderers little.

## The problem

- A codec takes one complete file and gives one bitmap. A page shows a file while it arrives, plays animations, and shows the part of a damaged file that is there.
- A picture holds the decoded pixels. An engine records a picture before the pixels exist, and gives memory back while the picture stays.
- [GIF is 17 % of the images of the web, WebP 12 %](https://almanac.httparchive.org/en/2024/media), and we read neither. ICO, AVIF and animated PNG are missing too.
- A frame of a video is three or two planes of YUV, and we take only RGB.

## The types

```csharp
public interface IBitmapCodec
{
    // What exists stays. A codec that only has Decode gets a decoder that waits for the whole file.
    BitmapDecoder CreateDecoder(in BitmapDecodeOptions options) => new WholeFileDecoder(this, options);
}

public abstract class BitmapDecoder : IDisposable
{
    public abstract BitmapDecodeStatus Update(ReadOnlyMemory<byte> data, bool isComplete);
    public abstract BitmapInfo? Info { get; }     // null: the header has not arrived
    public abstract Size32 DecodedSize { get; }   // for the options that ask for less
    public abstract int FrameCount { get; }       // those that are known so far
    public abstract int? LoopCount { get; }       // 0: for ever
    public abstract BitmapFrameInfo GetFrame(int index);  // how long, complete, needs an earlier one
    public abstract BitmapDecodeResult Decode(int frame, WritableBitmap target, CancellationToken cancellationToken);
}

public readonly struct BitmapDecodeResult
{
    public Rect32 Available { get; }              // has pixels to show, maybe as a preview
    public Rect32 Changed { get; }                // differs from the last call
    public bool IsFinal { get; }                  // the frame does not change any more
}

/// <summary>An image whose content can be replaced. The pictures that draw it stay the same.</summary>
public sealed class ImageSlot : ImageSource
{
    public ImageSlot(Size32 size);                 // never changes
    public ImageSource? Content { get; }           // null: draws nothing
    public void SetContent(ImageSource? content);
    public void SetContent(ImageSource? content, Rect32 validArea);
}
```

## Decisions

- **A preview is not final.** Interlaced PNG and progressive JPEG first show the whole image in low quality, and a turned photo grows by columns. So a decoder says what can be shown, what has changed, and whether it is final, in the coordinates of the turned bitmap. Only final pixels are those of the complete file.
- **`Update` takes what is new**, and keeps nothing of the memory of the caller after it returns.
- **The frames of a decoder are finished.** How GIF, APNG and WebP clear and blend their frames stays inside. The clock, very short times, and animations that run together belong to the engine.
- **The target belongs to the caller**, so an animation with two or three bitmaps allocates nothing.
- **The content of a slot can have another number of pixels than its size.** This is a smaller decode, a placeholder, or a video of another size. The renderer never calls back for pixels.
- **A slot follows the contract of [plan 12](2026-12-26-drawing-12-pages.md#decisions)** for its generation, its valid area, cycles and its memory. If the valid area gets smaller, the old one is drawn again too. An old content that was opaque never hides what is below a new one.
- **What reads a complete file stays as it is.** A damaged one throws, unless `BitmapDecodeOptions.AllowIncomplete` is set. An animated PNG gives its default image, which need not be a frame of the animation.
- **Managed decoders for GIF, APNG, BMP, ICO and WebP**, because a decoder reads files of strangers. AVIF and JPEG XL are [postponed](#postponed).
- **A video frame becomes an ordinary texture before the frame**, with a pass for each new frame of the video. Then corners, filters and opacity work as for each image, and no shader changes.

## Steps

- [x] **`ImageSlot`**, in both renderers, with the changed area for `RedrawHistory`. A slot gives the same pixels as its content. `TextureImage` gets `Invalidate()` and an option to count as changed only then, so a paused video does not draw all the time.
- [x] **Which images a frame used**, and how large. An engine decodes only those. `VisibleImages` says it before the frame.
- [x] **The decoder**, for PNG and JPEG first: files in parts, scans of a progressive JPEG, incomplete files. Each test file is cut at every length: nothing crashes, all final pixels are those of the whole file, and a preview stays in the area that it names.
- [x] **APNG, GIF, BMP, ICO and CUR.** Density and hot spot in `BitmapInfo`.
- [x] **WebP**, with loss, without loss, alpha and animation. libwebp is the exact reference. `Vector128` after the tests, and a benchmark beside libwebp.
- [x] **ICC profiles with tables, and CMYK**, turned into one grid when a file is decoded, and kept by the hash of the profile. lcms2 is the reference. HLG as in [CSS Color HDR](https://drafts.csswg.org/css-color-hdr-1/).
- [x] **Bitmaps with 8 bits in Display P3**, for the photos of phones. Half the memory of today's way with 16-bit floats.
- [x] **Images larger than a texture of the GPU** stay sharp when they are zoomed. Only the visible part goes to the GPU: [the design](#images-larger-than-a-texture).
- [x] **Video:** `VideoImage` with planes of 8, 10 and 12 bits, the matrices of BT.601, 709 and 2020, both ranges and the places of the chroma. The formulas of [H.273](https://www.itu.int/rec/T-REC-H.273) in `double` are the reference. `VideoConverter` is the same conversion for bitmaps, without a GPU.
- [x] **Speed of the converter without a GPU**, before the page of the Gallery. A frame of 1920 × 1080 pixels as NV12 took 1.20 ms on one thread, and 0.32 ms with vImage of macOS. [Where the factor of four comes from](#times): vImage does less, and whole numbers are faster than floats.
- [x] **[Previews without a GPU](#previews-without-a-gpu).** Make the levels of a very large bitmap directly from the original pixels.
- [x] **[Images that arrive and change](../../doc/gallery.md#images-that-arrive-and-change)** in the Gallery. JPEG rows fill three slots over small previews. Three shapes share one animated GIF, and a video plays in its own slot. The page records the picture once.
- [x] **[Scrolling through photos](#scrolling-through-photos).** A bitmap can take over a texture that leaves the cache in the same frame.
- [x] Limits for the frames of an animation together, and [a check with damaged files](#damaged-files) for each decoder, on ARM64 and x64.

**Tests** from [web-platform-tests](https://github.com/web-platform-tests/wpt) (`png`, `css-images`), PngSuite and the files of the reference decoders. The license of each set is read before a file comes into the repository.

**Zero allocations:** an animation in a slot, a video, and a decoder that goes from frame to frame.

## Images larger than a texture

Before this step, such an image was halved until it fit: 23,000 × 23,000 pixels become 11,500 × 11,500, which take 705 MB with their levels and are not sharp at their own size. This is nearly the largest image: a bitmap is one array, so it has 2.1 GB at most. Instead, the renderer for the GPU keeps **windows**. A window is a texture with a part of the image, halved as often as the draw needs it.

- **Which images:** those that are larger than the limit of the device in one direction, or that need more memory with all levels than the budget of the images, which is 256 MB. So 16,000 × 16,000 pixels, which take more than 1 GB today, get windows too. The rule only depends on the image and the settings.
- **Which draws:** `DrawImage`. A pattern and an image in nine parts read all of the image. If it is larger than a texture, they get [the small copy](#the-small-copy).
- **Which level:** the scale is how many pixels of the image are in one of the target. `ImageLevels` gives the level $L$, as for each image: $L = \lfloor \log_2(\text{scale}) - 0.5 \rfloor$, and at least 0. So one pixel of the target has at most $2^{1.5} = 2.83$ pixels of the level in each direction. A window has the level $L$. As soon as `LinearMipmap` or `Cubic` mixes it with $L + 1$, it also has the levels $L + 1$ and $L + 2$. With the last one, the window still serves a view just beyond the border to the next level. $L$ never depends on the windows that are there. A `Source` that is so narrow that no pixel of the level $L$ is completely in it stays at a larger level, as for each image. If that level is too wide or too high for a texture, the renderer halves the part alone. It never needs a row or column beside it.
- **When a window would be too large:** its limit is 3/4 of the budget, or what the view needs with 2 pixels of the image for each pixel of the target, if this is more. Both count all levels, and a margin of 1/16 of the view on each side. If the level $L$ needs more, the draw takes the next smaller copy.
  - Only the size of the target, the matrix and the format of the pixels count, for a view that is full of the image. The cache and the visible part do not, so the same view always looks the same.
  - Let $m$ be the scale at which the window reaches the limit, from 2 to 2.83. The level is then $\log_2(\text{scale} / m) + 1$, so the 0.5 above becomes smaller, down to 0. The levels fade as before, and no view is less sharp than today.
  - With 4 bytes for a pixel, a view of up to 3.7 million pixels never comes to the limit. For 3840 × 2160 pixels and more, $m$ is 2. The window has up to 220 MB for this view, and up to 392 MB for 5120 × 2880 pixels. That is more than the budget, as today for a frame that needs more at once.
  - The docs name the limit in one sentence, and also that a frame can need more than the budget.
- **When the device has no memory for a window**, the draw takes the next smaller copy, which needs a quarter. The frame reports `ReducedBy` with `Memory`, and the next one tries again. A `RedrawHistory` does not ask for this frame, because an idle window would then draw all the time while the memory is missing. The next change draws everything again, so that no part of an image looks different from the rest.
- **Which part:** what is visible in the target and the clip, rounded out to whole pixels and taken through the inverse matrix and cut at the `Source`, with two pixels of the level $L + 2$ around it for the filter. `RenderOptions.Area` does not count, so a frame that draws only a part finds the window of the last one.
- **What the window has.** For a moving view, the texture has room for the visible part and up to a quarter more on each side. Its edges are at multiples of $2^{L+2}$ pixels of the image, or where the image ends. It gets the part that the draw reads, and some of the margin. The rest is written when a draw comes to it. Recordings that are on their way never read these places, as in a texture that images share.
- **Small parts of a sheet.** A draw first looks for a window that already covers its pixels. For a source up to a quarter of the usual minimum window of 1,024 × 1,024 pixels at its level, a new window starts on a grid. The overlap is the next power of two that covers the longer side of the part, at least four pixels of the level. The part fits in the window where it begins, even across a grid line. A small clip of a large photo keeps the margin for scrolling.

### The same draw gives the same bits

It does not matter which windows an earlier frame has left, or where they begin. The promise of `RenderOptions.Area` depends on it.

- **The place in the image does not know the window.** Its float counts from a whole pixel of the level that the draw alone gives: the one at the corner (0, 0) of the target. The shader computes the place from there and rounds it to 1/256 of a pixel, as today. Only then it adds whole pixels, which lead into the window.
- **The shader mixes the four pixels itself**, as for a tiled image. The texture unit would get another float for each window, and can round it to the other side.
- **The paint does not grow.** The whole pixels go into `Place` and `Size`, which a window does not need. It is one of the rare paints, so the shader of the usual images stays as it is.
- **A pixel of a level is the mean of the same pixels of the image in each window**, because of the multiples of $2^{L+2}$. The processor makes all levels, in the same steps. The GPU would round the means in another way. It only copies pixels between windows with the same first level and the same number of levels.

### The small copy

The image, halved until it fits into a texture and takes at most a quarter of the budget with all its levels. 23,000 × 23,000 pixels become 2,875 × 2,875, which take 44 MB. It is made when a draw needs it for the first time, and is a page like others.

- **A small scale:** if $L$ is the level of the copy or a smaller one, the draw always uses the copy. So a view of the whole image reads its pixels once, and never again while the copy is there.
- **Patterns and nine parts** of an image that is larger than a texture.

An enlarged copy gives `ReducedBy` with `ImageSize`, if the image itself would look sharper. If the draw also needs a level smaller than the copy, because one side is much smaller than the other, it would do so with all of the image too. Then nothing is less sharp, and nothing is reported. An image that fits into a texture stays whole for patterns and nine parts, also above the budget: these pictures are sharp today, and nothing would be gained but memory.

### The cases

- **A smooth zoom.** The filter mixes the two levels around the scale. When the level changes, the new one starts with a share of zero. A slow zoom back and forth can use both levels of one window. A change of level can need a new window, which reads the visible pixels from the bitmap.
- **A scroll or a zoom out.** The GPU copies the overlap from one other texture with the same levels, even one that is about to leave the cache. The renderer picks the one that leaves the fewest pixels to read, counting changes of a `WritableBitmap`. It reads the new strips and the changes from the bitmap. If there is no such texture, it reads the whole part. It reads up to about 16 million extra pixels for the margin.
- **A fast scroll.** The renderer prepares the part before it draws the frame, never afterwards. A program that only draws when something changes would keep a less sharp frame. A program that prefers to show a smaller image first can prepare one [on another thread](../../doc/images.md#very-large-images).
- **The same image several times in one frame.** Each draw chooses its level and part independently, even in a partial redraw. It takes a window that has both, or gets a new one. A map and its overview have one window and the small copy. Many small parts that are near each other, such as the icons of one large image, share the smallest window of 1,024 × 1,024 pixels.
- **The edge of a window.** It is never in the view, because the window has everything that the filter reads for a visible pixel, also in the smaller level. The multiples of $2^{L+2}$ keep a pixel of a smaller level from being half outside. Where the image itself ends, its last pixels go on, as for each image. A blur reads pixels outside of the view. So "visible" are the bounds by which the renderer leaves out shapes, which have the reach of the blur in them.
- **A turned or skewed matrix.** The part is the rectangle around the four corners of the view in the image. For 16:9 and 45 degrees, this is 2.2 times the view. The scale is the larger one of the two directions, as for each image, so a side of the part has at most 2.83 times the diagonal of the view. For a target of 4,000 × 4,000 pixels, these are 16,000, which always fit into a texture of 16,384. A skewed view can have more. What does not fit gets the next level, and `ReducedBy`. `Linear` and `Nearest` read no smaller level, so they come to this when the whole image is shown small.
- **The budget.** Windows are pages like the other images. They count with all levels, the ones that were not drawn for the longest time leave first, and the ones of the frame stay. The small copy has the age of the image, so it leaves after the windows of a zoom. When a page stays in the cache without being drawn, it keeps its current texture. Other versions of a window or small copy leave as soon as the last recording releases them. The room for the margin gets smaller before a window takes more than a quarter of the budget, but not below 1/16 of the view on each side. Without it, each frame of a scroll or of a zoom out would need a new window. If there is not even memory for the small copy, the image is missing with `OmittedBy` and `Memory`, as today.
- **The renderer without a GPU** reads a bitmap where it is. The levels of a very large bitmap use the same squares as a GPU window, up to and including the small copy. The levels after it are ordinary halves of that copy. A paint has 16 bits for a place, so above 65,535 pixels in one direction the first level it can draw is already smaller. `ReducedBy` reports `ImageSize` if this costs detail.
- **For readers of a level, including HDR gain maps in plan 17**, call `ImagePyramid.Prepare(level, withNext, reducer)` before `GetLevel(level)`. Only that level and, with `withNext`, the following one are guaranteed to be ready. `ImageLevels` takes the number of levels with a partial last square from `ImagePlace.PartialLevels`.

### Pixels that change

- **`WritableBitmap`:** a window reads the changes that touch it, rounded to its multiples. It has two or three textures that take turns, as each image that changes. The small copy does the same. A pattern and the windows of the same bitmap read its pixels under one lock.
- **`ImageSlot`:** its content gets the windows. The window only reads valid pixels. If a smaller copy is needed and none of its pixels lies entirely inside the valid area, the slot is left out with `OmittedBy` and `ImageSize` in both renderers.

### How it is tested

The renderer gets a limit of 256 pixels and a small budget in the tests.

- **The same bits:** random draws with a renderer that has the windows of a scroll or a zoom, and with a new one. All bits are equal, in a target with 8 bits and in one with 32-bit floats. The same for a part of a frame beside the complete one.
- **The right picture:** random images, matrices, sources, clips and filters beside the picture that the whole texture gives, with a tolerance of one step of 255 and of one step in the share of the texture unit. The size of the image is a multiple of $2^{L+2}$. For other sizes, the levels of a whole image are stretched by less than one of their pixels, and the windows are not.
- **What a window does not have** is pink, and never seen.
- **A slow zoom over the border of two levels**, back and forth, also for a view that comes to the limit of a window. A window is made when the zoom begins and when it leaves the margin, and all other frames read no pixel of the image.
- **Without memory for a window**, with the failure that the tests can inject: the next smaller copy is drawn with `ReducedBy`, and the next frame has the sharp one. A `RedrawHistory` has no change until something else changes, and then all of the target is drawn again.
- **A zoom of 200 frames** into one pixel and back, and a scroll in both directions: how many windows there are, how many pixels are read in each frame and in all, and that a frame without a new window allocates nothing.
- **A caret of 2 × 20 pixels** on a page of 64 rows, each a picture of twelve pictures with a thumbnail and two bars. A partial frame skips the pictures of the rows it does not touch, also when the cache has a large image. With PGO off, building this frame took 30,479 instructions against 30,486 on `6338347a`. With PGO on it took 27,854 against 27,887.

### The five scenes

The change in the number of instructions against `6338347a` on an Apple M4 Pro. The Vulkan columns measure the work of the processor to build the frame. The CPU columns include drawing all pixels. The table compares medians of two runs with profile-guided optimization (PGO) off and five with it on, except for the longer check of `Moving shapes` below. No scene allocated more.

| Scene | Vulkan, PGO off | Vulkan, PGO on | CPU, PGO off | CPU, PGO on |
| --- | ---: | ---: | ---: | ---: |
| Dashboard | 0.000 % | -0.001 % | -0.001 % | -0.011 % |
| Map | -0.001 % | 0.000 % | 0.000 % | +0.002 % |
| Moving shapes | -0.001 % | +0.003 % | +0.001 % | -0.302 % |
| Board | -0.484 % | -0.498 % | +0.004 % | +0.005 % |
| Icons | +0.002 % | -0.292 % | +0.001 % | +0.078 % |

For `Moving shapes` on the CPU with PGO, the first five runs gave an increase of 0.415 %. This scene draws no images. The baseline alone ranged from 470.0 to 472.7 million instructions. In 20 more alternating runs per build, the difference went the other way. Over all 25 the median fell by 0.302 % and the mean by 0.098 %.

`Board` draws 2,000 images of 32 × 32 pixels. Each one needs only one paint. Only a draw that can use a smaller copy checks the page for one. Keeping `GpuImage.Create` separate lets the JIT inline the filter and flags on ARM64.

With the checks for changes to a slot and the release of old copies, building a Vulkan frame took the following numbers of instructions on the same Mac. Each column gives the median of four alternating runs with PGO off.

| Scene | `fcd69b7f` | With the checks | Change |
| --- | ---: | ---: | ---: |
| Dashboard | 3,001,770 | 3,001,758 | -0.0004 % |
| Moving shapes | 35,891,835 | 35,890,206.5 | -0.0045 % |
| Map | 16,937,914 | 16,937,744.5 | -0.0010 % |
| Board | 21,368,681 | 21,371,760 | +0.0144 % |
| Icons | 16,399,152.5 | 16,399,133.5 | -0.0001 % |

### Many small parts

An Apple M4 Pro drew 2,000 parts of 32 × 32 pixels at random places of a bitmap of 16,384 × 16,384 pixels. Each had a cell of 64 × 64 in a target of 3,200 × 2,560. The scales of the second case were uniform on a logarithmic scale. A gray bitmap and an RGBA bitmap both have four bytes per pixel in a texture. One whole level takes 1,073,741,824 bytes.

The table gives two runs after warm-up, up to the end of the work of the GPU. The first frame began after `Trim()`. The second drew the same parts. It could use fewer windows because a window with several levels also has the pixels of a part drawn earlier.

| Scale | Frame | Windows | Texture bytes | Gray (ms) | RGBA (ms) |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | First | 287 | 1,137,704,960 | 60.4 to 63.4 | 132.5 to 134.0 |
| 1 | Second | 287 | 1,137,704,960 | 1.95 to 1.98 | 1.83 to 1.85 |
| 1/8 to 2 | First | 451 | 2,186,821,632 | 307.3 to 308.0 | 357.3 to 359.2 |
| 1/8 to 2 | Second | 352 | 1,778,499,584 | 3.40 to 3.53 | 3.34 to 3.35 |

At scale 1, centering a window on each part that missed the cache took 428 windows and 1.67 levels of memory in the first frame. The grid takes 1.06 levels. At several scales the two figures are 2.60 and 2.04. Finding the windows on the grid took 0.51 to 0.80 ms of a frame. Finding overlaps to copy took another 0.60 to 1.65 ms in the first frame.

A scroll over the gray bitmap moved by 40 and 30 pixels in each of 200 frames. With both placements it used 19 textures and read 55,173,680 pixels. In 16 runs each, alternating between the two builds, median frame times ranged from 0.435 to 0.966 ms with centered windows and 0.434 to 0.958 ms with the grid. The view of a photo uses the same margins in both builds.

A narrow part that must be halved alone shares its window only with the same part. Drawing each of 2,000 rows of a bitmap 32,768 pixels wide separately needs 2,000 such windows of 8,192 × 1 pixels, or 65,536,000 bytes before the overhead of the textures. A test draws 2,000 rows as separate textures, checks each color and checks that all textures leave the cache after the bitmap is gone.

### Times with large images

Apple M4 Pro, .NET 11, up to eight threads. Each time is in milliseconds, from the start of the frame until the GPU finished, including the upload. The bitmap had 23,000 × 23,000 pixels, or 16,000 × 16,000 for half floats. After the first frame with the whole bitmap, each zoom and scroll had 200 frames. The table gives the longest frame of each. The scroll moved by 40 and 30 pixels of the target at each step.

| Bitmap | View | First | Zoom in | Zoom out | Scroll at 1 | Scroll at 1/2.7 |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: |
| 8 bits, opaque | 1920 × 1080 | 48.1 | 33.9 | 13.8 | 2.3 | 17.2 |
| 8 bits, opaque | 3840 × 2160 | 45.9 | 53.7 | 21.1 | 8.4 | 28.2 |
| 8 bits, alpha | 1920 × 1080 | 84.0 | 47.2 | 19.4 | 2.6 | 17.9 |
| 10 bits | 1920 × 1080 | 193.8 | 98.4 | 100.7 | 3.5 | 26.2 |
| Half floats | 1920 × 1080 | 105.8 | 87.4 | 40.4 | 6.5 | 33.4 |

For the first line, zooming in made three windows and read 357 million pixels. Zooming out made three more and read 259 million. The scroll at 1/2.7 read 138 million pixels in 55 frames. The median of the other 145 frames was 0.90 ms. A zoom back and forth by 5 % across the border of two levels made two windows in 200 frames. No frame reported a limit.

### Previews without a GPU

On an Apple M4 Pro with .NET 11, `PictureRecorder.ToBitmap` drew each square into an 8-bit preview of 3,000 × 3,000 pixels. Each run began with a fresh bitmap. The table gives the median of three runs after one warm-up, and the managed memory allocated by all threads during the draw. The comparison is with `f66dd420`.

| Source | Side | Before (ms) | After (ms) | Before (MB) | After (MB) |
| --- | ---: | ---: | ---: | ---: | ---: |
| 8 bits, opaque | 23,000 | 1,358 | 54 | 732 | 204 |
| 8 bits, straight alpha | 23,000 | 1,646 | 83 | 732 | 207 |
| 10 bits, opaque | 23,000 | 2,589 | 157 | 1,427 | 373 |
| Half floats, premultiplied | 16,000 | 1,504 | 101 | 678 | 682 |

The first call in a fresh process, with the opaque image, took 1,800 ms before and 377 ms after. The other formats followed in the same process.

For the first three images the draw reads levels 2 and 3. Skipping level 1 saves 529 MB for 8 bits and twice that for 10 bits. For the half floats the draw needs levels 1 and 2, so the workers cost another 4 MB. They read the original once for both levels. `Trim()` releases the workers and the copies of writable bitmaps. A `Bitmap` owns its levels and shares them across renderers.

**Pixels.** For 512 × 333 and 16,384 × 15, all 100 levels and all 32 pictures with the four formats and four filters were byte for byte the same as before. Each picture included a slot with an incomplete image and scales from 1 to 1/16.

- For very large images the sums use the original pixels, with the same rounding as the windows on the GPU. Rounding each intermediate level gave different colors. At 49,152 × 16 the largest difference in an 8-bit result was three steps.
- On odd sides the last square can be shorter. At 49,153 × 19 this changes which rows contribute to a pixel and can change a channel by the full range. At 65,537 × 5 even the largest drawable level is smaller than the image. A slot with rows 1 through 3 valid now has a whole pair of rows, 2 and 3, where the stretched copy had none.
- A partial slot needs a whole square inside both the source pixels and the valid area. Tiling one axis keeps the period on that axis and leaves the other one alone.
- At 65,535 × 32,768 a gray bitmap still fits in one array. Its first half would take 2,147,483,648 bytes as RGBA. The renderer keeps the original at full size and stores the direct reductions in one byte per pixel, with the same rounding as the red channel of the RGBA copy.
- Tests compare both levels with the bytes for upload, made together or in either order, with one or four threads. A write invalidates all levels and keeps their arrays. Another frame with the same needs allocates nothing.

**The five scenes.** The change in instructions against `f66dd420` with PGO off, over two alternating runs per build. No scene allocated more.

| Scene | Vulkan | CPU |
| --- | ---: | ---: |
| Dashboard | 0.000 % | +0.019 % |
| Moving shapes | 0.000 % | 0.000 % |
| Map | -0.001 % | 0.000 % |
| Board | +0.029 % | +0.015 % |
| Icons | +0.001 % | 0.000 % |

## Scrolling through photos

A frame that brings a photo into view often pushes another one out of the [image budget](../../doc/memory.md#what-is-kept). If their sizes, formats, alpha and levels match, the renderer can write the new pixels into the old texture. Only a whole, fixed bitmap on a page of its own can give or take a texture. No spare texture stays in the cache for a later frame.

A recording counts as a reader when it binds the texture. A command buffer that the program submits late, or can submit again, keeps its pixels. In a test with two targets, the window drew only the changed area and the other target submitted its frames late. The window saw 19 changes of owner in 100 frames. Both targets gave the same pixels as a complete redraw.

On an Apple M4 Pro with .NET 11 and PGO off, a list of 48 opaque RGBA8 photos showed three at a time, each 320 pixels wide. The cache held five. Each frame brought one photo back. After 144 warm-up frames, each run of 480 frames created 480 textures on `23d76268` and none with reuse.

Times in microseconds per frame, from recording the picture to the end of the command buffer, then including submission and the wait for the GPU. Each column gives the median of four alternating runs for each build. The bytes are managed allocations on the thread that draws.

| Photo | Levels | Texture | Record, median | Record, 95th percentile | With wait, median | With wait, 95th percentile | Bytes per frame |
| :--- | ---: | :--- | ---: | ---: | ---: | ---: | ---: |
| 400 × 200 | 1 | New | 109.3 | 150.7 | 317.5 | 375.6 | 1,104 |
| 400 × 200 | 1 | Reused | 87.1 | 110.3 | 289.8 | 333.9 | 0 |
| 960 × 640 | 10 | New | 251.9 | 293.3 | 445.5 | 728.3 | 2,976 |
| 960 × 640 | 10 | Reused | 173.4 | 207.9 | 360.8 | 555.6 | 0 |

Change in instructions against `23d76268` for the five scenes, with PGO off. The caret used 30,176 instructions instead of 30,175. Allocations were unchanged.

| Scene | Vulkan, building the frame | CPU, drawing the frame |
| :--- | ---: | ---: |
| Dashboard | -0.001 % | +0.010 % |
| Moving shapes | -0.001 % | 0.000 % |
| Map | 0.000 % | +0.029 % |
| Board | +0.006 % | +0.008 % |
| Icons | -0.001 % | +0.017 % |

## Postponed

**AVIF**, decided with the owner of the project on 2026-12-26. No managed decoder for AV1 is realistic, so it needs a native one such as dav1d. XenoAtom ships [no native builds of its own](2026-12-25-drawing-00-overview.md#decisions-they-share), and on that day no NuGet package had dav1d for all systems of the text package. If one appears, AVIF gets a package of its own, `XenoAtom.Drawing.Avif`, with the binding in XenoAtom.Interop and a managed reader for the container. JPEG XL can follow in the same way. Until then, a program registers its own `IBitmapCodec`.

## What the steps decided

| Decision | Reason |
| :--- | :--- |
| The decoder keeps the whole file, in memory of the pool | It can begin again for another target, and an animation goes back to its first frame. A file is much smaller than its pixels |
| Without `AllowIncomplete`, a decoder still shows the rows that have arrived. It throws when it finds the damage, or when the file ends too early | A program that wants a complete image or nothing asks for the final one |
| With `AllowIncomplete`, an image ends at the first damage. A JPEG does not go on at its next restart mark | The rows after it would be at a guessed place |
| A progressive JPEG shows a scan when all of it has arrived | Half of one has details in the upper part only, and each preview costs the time of the whole image |
| The decoder draws the frames into an image of its own with 8 bits, in the colors of the file, and copies what has changed into the target | Browsers mix frames so. The target can have any format, and two or three of them in turn cost only the changed pixels |
| `Bitmap.Decode` gives the first frame of a GIF, and the image of an APNG that programs without animations show | The file has this image for them |
| The first frame is shown while it arrives, a later one when it is there | A part of a later one would show two moments at once |
| A duration is the one of the file, also 0. The docs say that browsers show frames of 10 ms and less for 100 ms | The clock belongs to the caller |
| A GIF whose first frame is larger than its size gets the size of the frame. Its background color counts as transparent | Browsers do it |
| An icon file is one image, the one that `MinSize` chooses, and not several frames | A frame has a time, a size of an icon has none |
| The alpha of a BMP counts only if its header has a mask for it. 64 bits, Huffman codes, and a PNG or JPEG inside of a BMP are not supported | They can follow when somebody has such a file |
| The GIF files of [pygif](https://github.com/robert-ancell/pygif) and the BMP files of [bmpsuite](https://entropymine.com/jason/bmpsuite/) were compared outside of the repository. What differs: which files count as damaged, 1 of 255 in masks with more than 8 bits, and one file with a profile that its reference image does not use | Only the files of bmpsuite are in the public domain, so nine of them are in the tests |
| A frame of a WebP animation that is not inside of the image, or whose pixels have another size than it says, is damaged. The length in the header of the file only tells where an animation ends | libwebp does the same |
| A WebP without loss whose header says that it has no alpha is opaque, also where a pixel says otherwise | Chrome does it. libwebp gives the transparent pixel |
| If the alpha of a lossy WebP is damaged, `AllowIncomplete` shows the image without it | The colors are there |
| `MaxAnimationPixels` limits the pixels of all frames of an animation together, to 17 billion by default. No image of an animation can have more bytes than an array, 4 for each pixel | One call can need all frames before it, so a small file could take minutes |
| The orientation in the EXIF data of a WebP is ignored | It comes after the pixels, and Chrome ignores it too |
| The WebP files of [libwebp-test-data](https://chromium.googlesource.com/webm/libwebp-test-data) and 397 others, made by `cwebp` and `gif2webp` with many settings, were compared with libwebp 1.6.0 outside of the repository, at once and in parts. 528 of 529 give the same pixels, and the last one is that opaque pixel | The first ones have no license, so the tests have 60 files of our own photo |
| The tables of a profile become one grid from its channels to sRGB: 33 to 65 points a side for RGB, 17 to 23 for CMYK. The last four grids are kept | A color takes 16 to 22 ns, whatever the profile has. A grid takes 12 to 21 ms, once |
| If a profile has tables and a matrix, the tables count. The black point is not moved | The tables are the more exact ones. Skia, which Chrome uses, does not move it either |
| Between the points, the grid is not exact where a color is nearly 0 in sRGB, because the curve is the steepest there. Beside lcms2 with its exact way, a CMYK profile of macOS differs by 0.19 of 255 in the mean, and 0.2 % of the colors by more than 2 | The grids of lcms2 itself, its default, differ by 0.21, and 0.8 % |
| A frame reads each slot once, into a table that the renderer and `RedrawHistory` share. With `RenderOptions.History`, `Render` takes the table of the last `Update` | A frame never shows two contents, also when another thread replaces one between the two calls |
| The number of a slot only grows after somebody has read it, and each reader keeps the numbers that it has seen. The slot keeps no list of its changes | It need not know its readers. One that has missed a change draws the whole slot again |
| The content is asked when the lock of the slot is free again | Two threads that begin at two slots with each other inside would wait for ever |
| When the valid area of a slot changes, a bitmap that fits on every device keeps a strip redraw if the same levels and matrix still apply | Another row can break the alignment of the source with a level. A larger image can need another window. Either can change pixels far from the strip |
| A slot that contains itself draws nothing and counts as changed in each frame | Any other slot of the cycle can have ended it |
| A changed pixel at the border of an image also changes what a `Source` outside of the image shows, and one in a smaller copy changes all pixels that this copy gives. `RedrawHistory` missed both, also for a `WritableBitmap` | The review found it with random scenes |
| A usual image gets its paint as before. Only a slot with a part of its content changes the finished one | The other way cost the scene with the most images 0.26 % more instructions, this one 0.09 % |
| `BitmapInfo.BitmapFormat` and `VideoFormat.BitmapFormat` name the smallest format that keeps the colors: 8 bits of sRGB or Display P3 for a source with 8 bits whose colors fit, and half floats for everything else | More bits would show bands, and BT.2020, Adobe RGB and HDR would lose colors |
| The primaries of BT.601 count as those of sRGB there, but are converted exactly. What sRGB does not have is cut off | They reach outside of it by less than 7 % of the light of a primary |
| A color that goes through a curve or a matrix, or is multiplied by an alpha, has 16 bits until then | It is rounded to 8 bits only once |
| `VideoConverter` interpolates the color differences, though vImage does not and is faster | It is the better picture: without it, colored edges have steps of two pixels |
| Samples with 8 bits are converted with whole numbers of 32 bits, those with more bits with floats | The factors are rounded, which moves a color by 0.001 of a step at most, and by up to 0.02 with 12 bits. Whole numbers with 16 bits save 7 % more, but change 0.16 % of the numbers |
| For a profile that only has another curve than sRGB, a table has the result for each number with 16 bits. The code for all profiles fills it | The pixels are the same, and no color goes through floats |
| The picture is a part of the planes. The filter of the color differences never reads a sample that belongs to no visible pixel | Decoders give 1920 × 1088 pixels for 1920 × 1080, with anything in the last rows |
| A `VideoImage` is a slot whose content is the frame that it shows. `SetPlanes` never waits, and a recording keeps the frame that it has read | So it follows the contract of `ImageSlot` for threads, `RedrawHistory` and pictures, with the same table. The five scenes, which have no video, take the same number of instructions as before |
| Planes in memory are copied into one of a few buffers that come back. Planes that are textures are converted in each frame that draws them, because only the moment of the GPU counts for them | From frame to frame nothing is allocated. Nobody knows when the application writes to a texture, also not between two frames of the same recording |
| Each renderer converts a video for itself | Two windows with the same video are rare, and sharing would need an order between their commands |
| The smaller copies of a video are made only for the levels that a frame reads. `ImageLevels` gives them, as for each image. A later draw that needs more adds them to the same texture | A video at its own size costs one pass, and a small one does not flicker. No planes are converted twice |
| A video in another size or format is another `VideoImage`. An `ImageSlot` shows one after the other | The textures of a video never change their size |
| A video that is larger than a texture is not drawn, with `OmittedBy` and `Memory`, and the same goes for a plane in memory with more bytes than a shader can read. A profile with tables is refused | Decoders end at 8192 × 4320 pixels. Only with 10 bits and 4:4:4 does such a plane have more than the 128 MB that each device can read. No video has such a profile |
| The primaries belong to `BitmapFormat`, as `Rgba8DisplayP3`, and not to a property beside it | Code that compares two formats before it copies pixels is right without knowing of them |
| Textures and smaller copies keep the numbers of Display P3. Both renderers convert a color after the filter, in the code for rare paints | The primaries only change by a matrix in linear light, so the order does not matter, and 8 bits are enough. The five scenes take the same number of instructions with a GPU, and at most 0.03 % more without |
| A profile that differs from Display P3 only by its rounding counts as Display P3 | The numbers of the photos of phones stay as they are |
| `Rgba8DisplayP3` can be a target without a GPU. A PNG names its primaries in `cICP`, and a JPEG is always written in sRGB | Each program reads such a JPEG with the right colors |
| `VisibleImages` searches a picture before the frame. The renderers do not count what they draw | An engine wants to know it before its first frame, and also what is just outside of the view. With an `Area`, a renderer sees only a part |
| It goes by bounds. So it can list an image of which nobody sees anything, but never lacks one | The exact answer costs as much as the frame |
| It looks into a picture image, but gives a slot as it is, also an empty one | The program has to fill the slot. What it has put into it, it knows |

## Damaged files

The tests change and cut some files at random. A tool outside of the repository did it with many more, in a build of the library in which each file and each rented array lies directly at a page of memory that cannot be read or written. So one byte too far stops the process. The tool also checks that all arrays are given back, and that a file gives the same frames at once, in parts, and with stops after any byte.

| Format | ARM64, `Vector128` | ARM64, no SIMD | x64, AVX2 | x64, no AVX2 |
| :--- | ---: | ---: | ---: | ---: |
| JPEG | 89,601 | 29,771 | 5,182 | 4,895 |
| PNG | 71,485 | 41,557 | 2,561 | 2,549 |
| Animated PNG | 132,963 | 68,300 | 9,060 | 9,061 |
| GIF | 126,092 | 49,927 | 6,157 | 6,422 |
| WebP | 210,374 | 77,989 | 12,354 | 12,420 |
| BMP | 232,174 | 62,765 | 13,478 | 13,471 |
| ICO and CUR | 175,626 | 77,095 | 10,142 | 9,990 |
| ICC profiles | 218,657 | 21,288 | 7,774 | 8,104 |

- **What it found:** rows of a PNG that were lost before a damaged chunk, and frames of an animated PNG that were others in parts than at once. Both are corrected, and have a test. No decoder read or wrote outside of its memory in these runs. A review had found the one such fault before: a read behind the buffer in WebP without loss.
- **Whether it finds faults** was tested with planted ones, also in the vector code of ARM64 and of x64. One stayed hidden: the buffer of PNG has at least 64 KB, so the end of a small row is far from the page. With one row in each buffer, it was found, and the PNG formats ran again in this way without a fault: 112,000 files on ARM64 and 90,000 on x64.

## Times

Apple M4 Pro, .NET 11, one thread, in milliseconds. Images have 2048 × 1365 pixels. A file in parts comes in 32 KB each, and is shown after each one, in the same target.

| Task | Before | Now | In parts |
| :--- | ---: | ---: | ---: |
| Decode a JPEG | 4.42 to 4.53 | 4.35 to 4.39 | 4.65 to 4.74 |
| Decode a JPEG at 1/4 of its size | 2.29 to 2.31 | 2.24 to 2.30 | |
| Decode a PNG, photo | 15.98 to 16.11 | 15.96 to 16.31 | 16.27 to 16.65 |
| Decode a PNG, window | 2.74 to 2.77 | 2.69 to 2.72 | |

In parts, a JPEG allocates 21 KB and a PNG 1 KB for all of the file.

GIF and APNG did not change these times. An animation of 640 × 360 pixels, whose 10 frames are all shown once, takes these milliseconds. Skia plays no APNG.

| Task | GIF | GIF, Skia | APNG |
| :--- | ---: | ---: | ---: |
| A view that moves over a photo | 2.56 to 2.66 | 2.78 to 2.80 | 10.98 to 11.06 |
| A window of which a small part changes | 0.36 | 0.23 | 0.46 |

The APNG of the photo has 2.1 MB for what the GIF has in 0.3 MB. Inflating it takes 9.3 of the 11 ms, and the filters take most of the rest.

A decoder of a GIF allocates 35 KB, and one of an APNG 3 KB.

WebP beside Skia, which has libwebp, with the images of the first table. In parts, a file allocates 5 KB.

| Task | First version | Now | In parts | Skia |
| :--- | ---: | ---: | ---: | ---: |
| Decode a WebP | 10.94 | 6.68 | 6.55 | 5.17 to 5.23 |
| Decode a WebP without loss, photo | 35.12 | 35.28 | | 29.67 to 29.85 |
| Decode a WebP without loss, window | 2.55 | 2.59 | | 2.74 to 2.77 |

With loss, we take 1.28 times the time of libwebp. Most of the first version was waiting: on ARM64, a load through `Vector128.CreateScalarUnsafe` of an integer only sets a part of a register, so each load waited for what was in it before. `Vector128Helper.Load4Bytes` and `Load8Bytes` set all of it.

A JPEG with four inks and a CMYK profile, 2048 × 2048 pixels, takes 92 ms, and 131 ms with Skia. No pixel differs by more than 2 of 255. Without its profile, it takes 18 ms.

`VideoConverter` turns a frame of 1920 × 1080 pixels into these bitmaps, without allocations:

| Planes | Bitmap | Before | Now |
| :--- | :--- | ---: | ---: |
| NV12, BT.709 | 8 bits of sRGB | 1.21 | 0.98 |
| I420, BT.709 | 8 bits of sRGB | 1.20 | 0.97 |
| P010, BT.709 | 8 bits of sRGB | 1.24 | 1.27 |
| NV12, with the curve of BT.1886 | 8 bits of sRGB | 8.40 | 3.17 |
| P010, BT.2020 with PQ | Half floats | 8.61 | 8.83 |

The code for P010 is the same as before. Its times differ by up to 3 % from run to run.

vImage of macOS takes 0.32 ms for the first one, and we take 0.98 ms in the same program. The results differ by 2 of 255 at most, and by 0.035 on average. The factor has two reasons:

- **vImage does less.** It gives each block of 2 × 2 pixels one color difference, so most of a color is the same for four pixels. We interpolate, which needs 0.31 ms alone for loading, mixing and enlarging, and then calculate each pixel.
- **We calculate with more bits.** Whole numbers with 32 bits have replaced floats, which took 1.19 ms instead of 0.94 ms in an experiment. With 16 bits it would be 0.87 ms, but 0.16 % of the numbers would not be the nearest ones.

`VideoImage` on this GPU, with a new frame of the video in each frame. The planes come from memory or are textures already. The first two numbers are the time of the processor, and the third one is the time of the GPU:

| Video, at its own size | `SetPlanes` | `Render` and submit | GPU | The same with textures: processor, GPU |
| :--- | ---: | ---: | ---: | ---: |
| 1920 × 1080, NV12 | 0.07 | 0.11 | 0.10 | 0.03, 0.09 |
| 1920 × 1080, P010 with PQ | 0.16 | 0.25 | 0.17 | 0.03, 0.13 |
| 3840 × 2160, NV12 | 0.30 | 0.56 | 0.37 | 0.04, 0.32 |
| 3840 × 2160, P010 with PQ | 0.88 | 0.73 | 0.54 | 0.07, 0.45 |
| 7680 × 4320, P010 with PQ | 2.42 | 6.26 | 2.14 | 0.07, 1.51 |

- **At 0.3 of the size,** the GPU needs less than half of these times for 4K, although it makes the smaller copies.
- **Without a new frame,** nothing is converted: 1080p takes 0.03 ms of the processor.
- **Allocations:** none, except for 8K with 10 bits from memory. XenoAtom.Graphics keeps 64 MB of memory for uploads, and such a frame has 100 MB. So each one gets new memory, which is about 3 ms of the 6.26 ms, and 256 bytes for objects. A decoder for 8K gives textures.

`VisibleImages.Update` takes 1.8 µs for the scene `Web shop`, with 38 images in the window and in one more window below it. For `Page` and `Dashboard`, which have no images, it takes 12 ns. It allocates nothing.
