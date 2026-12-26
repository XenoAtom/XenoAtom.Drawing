---
title: "Drawing 16: images, animations and video of the web"
status: in-progress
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
- [ ] **Which images a frame used**, and how large, if an option asks for it. An engine decodes only those.
- [x] **The decoder**, for PNG and JPEG first: files in parts, scans of a progressive JPEG, incomplete files. Each test file is cut at every length: nothing crashes, all final pixels are those of the whole file, and a preview stays in the area that it names.
- [x] **APNG, GIF, BMP, ICO and CUR.** Density and hot spot in `BitmapInfo`.
- [x] **WebP**, with loss, without loss, alpha and animation. libwebp is the exact reference. `Vector128` after the tests, and a benchmark beside libwebp.
- [x] **ICC profiles with tables, and CMYK**, turned into one grid when a file is decoded, and kept by the hash of the profile. lcms2 is the reference. HLG as in [CSS Color HDR](https://drafts.csswg.org/css-color-hdr-1/).
- [ ] **Bitmaps with 8 bits in Display P3**, for the photos of phones. Half the memory of today's way with 16-bit floats.
- [ ] **Images larger than a texture of the GPU** are reduced today, and then stay sharp when they are zoomed. Only the visible part goes to the GPU: [the design](#images-larger-than-a-texture).
- [ ] **Video:** `VideoImage` with planes of 8, 10 and 12 bits, the matrices of BT.601, 709 and 2020, both ranges and the places of the chroma. The formulas of [H.273](https://www.itu.int/rec/T-REC-H.273) in `double` are the reference. The same conversion for bitmaps, without a GPU.
- [ ] **A page of the Gallery for images that arrive and change:** a slot while its file arrives, an animation and a video in a slot. It comes last, because each picture of the docs goes into the history once.
- [ ] Limits for the frames of an animation together, and a fuzzer for each new decoder.

**Tests** from [web-platform-tests](https://github.com/web-platform-tests/wpt) (`png`, `css-images`), PngSuite and the files of the reference decoders. The license of each set is read before a file comes into the repository.

**Zero allocations:** an animation in a slot, a video, and a decoder that goes from frame to frame.

## Images larger than a texture

Today such an image is halved until it fits: 30,000 × 20,000 pixels become 15,000 × 10,000, which take 800 MB with their levels and are not sharp at their own size. Instead, the renderer for the GPU keeps **windows**. A window is a texture with a part of the image, halved as often as the draw needs it.

- **Which draws:** `DrawImage` with an image that is larger than the limit of the device in one direction. A pattern and an image in nine parts keep the smaller copy of today, with `ReducedBy` and `ImageSize`.
- **Which level:** the scale is how many pixels of the image are in one of the target. With $L = \lfloor \log_2(\text{scale}) \rfloor$, and 0 for an enlarged image, a window has the level $L$, and the level $L + 1$ that `LinearMipmap` and `Cubic` mix with it. $L$ never depends on the windows that are there. So the same draw gives the same pixels, whatever was drawn before.
- **Which part:** what is visible in the target and the clip, taken through the inverse matrix and cut at the `Source`, with two pixels of the level $L + 1$ around it for the filter. `RenderOptions.Area` does not count, so a frame that draws only a part finds the window of the last one.
- **What the window has:** this part and a quarter more on each side, and at least 1,024 × 1,024 pixels. Its edges are at multiples of $2^{L+1}$ pixels of the image. So a pixel of a level is the mean of the same pixels in each window, and nobody sees that one window follows another.
- **What it is for the rest of the renderer:** an image of its own. The command gets a `Source` that is moved by the origin of the window. Neither the shader nor the paints change, and all other images pay one comparison.

### The cases

- **A smooth zoom, from the whole image to one pixel.** The filter mixes the two levels around the scale. Where $L$ becomes smaller by one, the new level has a share of 0 and grows from there, so the sharpness never jumps. A new window is needed for each halving of the scale when zooming in, and at most two for each doubling when zooming out, because the visible part then leaves the margin. For 30,000 pixels in a view of 1,920, these are four windows until each pixel has its own size, and none after that. The windows of other levels stay as long as there is memory, so zooming back and forth makes no new ones.
- **A fast scroll beyond the margin.** No frame is drawn without its window: it is made before the frame, like the texture of each other image. The new window takes what the old one of its level has, by a copy on the GPU, and only reads the rest from the bitmap. Such a frame takes longer, and this step measures how much. For a view of 1920 × 1080 at the size of the pixels, the whole window is 2880 × 1620 pixels, or 19 MB. A less sharp picture first and a sharp one later is not an option: a program that only draws when something changes would keep the first one. An engine that wants it shows a smaller decode in an `ImageSlot`, and replaces it.
- **The same image several times in one frame.** Each draw takes a window that has its level and its part, or gets a new one. A map and its overview have two. Many small parts that are near each other, such as the icons of one large image, share the smallest window of 1,024 × 1,024 pixels. A frame makes at most 16 windows of an image. The other draws use the smaller copy, and the frame says `ReducedBy`.
- **The edge of a window.** It is never in the view, because the window has everything that the filter reads for a visible pixel, also in the smaller level. The multiples of $2^{L+1}$ keep a pixel of a smaller level from being half outside. Where the image itself ends, its last pixels go on, as for each image. A blur reads pixels outside of the view. So "visible" are the bounds by which the renderer leaves out shapes, which have the reach of the blur in them.
- **A turned or skewed matrix.** The part is the rectangle around the four corners of the view in the image. For 16:9 and 45 degrees, this is 2.2 times the view. The scale is the larger one of the two directions, as for each image, so a side of the window has at most twice the width and the height of the view together. A target of 4,000 × 4,000 pixels always fits into a texture of 16,384. What does not fit gets the next level, and `ReducedBy`. `Linear` and `Nearest` read no smaller level, so they come to this when the whole image is shown small.
- **The budget.** Windows are pages like the other images. They count with both levels, the ones that were not drawn for the longest time leave first, and the ones of the frame stay. The view above needs 23 MB at the size of the pixels, and up to 93 MB just below the scale of 2. The margin gets smaller before a window takes more than a quarter of the budget of 256 MB. Without memory, the image is missing with `OmittedBy` and `Memory`, as today.
- **The renderer without a GPU** needs no windows. It reads the pixels of the bitmap where they are, so such an image is sharp today. Its limit is 65,535 pixels in one direction, because a paint has 16 bits for a place. Above it, the image is halved, and nobody is told: this step adds `ReducedBy`.

### Pixels that change

- **`WritableBitmap`:** a window reads the changes that touch it, rounded to its multiples. It has two or three textures that take turns, as each image that changes.
- **`ImageSlot`:** its content gets the windows. The valid area is cut at the window.

### How it is tested

- The renderer gets a limit of 256 pixels in the tests. Random images, matrices, sources, clips and filters are compared with the picture that the usual limit gives. The pixels are equal at level 0, and differ by one step of 255 at most in the others, if the size of the image is a multiple of $2^{L+1}$. For other sizes, the levels of a whole image are stretched by less than one of their pixels, and the windows are not.
- What a window does not fill is pink, and never seen.
- A zoom of 200 frames into one pixel and back, and a scroll in both directions: how many windows there are, how many pixels are read, and that a frame without a new window allocates nothing.
- The five scenes: the count of the instructions does not change by more than 0.1 %.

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
| A slot that contains itself draws nothing and counts as changed in each frame | Any other slot of the cycle can have ended it |
| A changed pixel at the border of an image also changes what a `Source` outside of the image shows, and one in a smaller copy changes all pixels that this copy gives. `RedrawHistory` missed both, also for a `WritableBitmap` | The review found it with random scenes |
| A usual image gets its paint as before. Only a slot with a part of its content changes the finished one | The other way cost the scene with the most images 0.26 % more instructions, this one 0.09 % |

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

| Task | Now | In parts | Skia |
| :--- | ---: | ---: | ---: |
| Decode a WebP | 10.94 | 11.23 | 5.17 |
| Decode a WebP without loss, photo | 35.12 | | 29.67 |
| Decode a WebP without loss, window | 2.55 | | 2.74 |

With loss, we take twice the time of libwebp. The rest of its loops can follow: the filter over columns, and the average predictors.

A JPEG with four inks and a CMYK profile, 2048 × 2048 pixels, takes 92 ms, and 131 ms with Skia. No pixel differs by more than 2 of 255. Without its profile, it takes 18 ms.
