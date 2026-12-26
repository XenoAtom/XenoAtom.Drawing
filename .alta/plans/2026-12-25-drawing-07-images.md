---
title: "Drawing 7: images"
status: done
created: 2026-12-25
summary: A Bitmap in memory, managed PNG and JPEG codecs without native code, a place for other formats, and drawing of images with mipmaps, filters and patterns.
---

# Drawing 7: images

Read [the overview](2026-12-25-drawing-00-overview.md) first. The codecs need plan 1 only and can start early. The drawing needs plan 4.

## The question: how do PNG and JPEG get in?

| Way | For | Against |
| :--- | :--- | :--- |
| Native libraries through XenoAtom.Interop (libpng, libjpeg-turbo) | Fast, complete | A native library per platform and format, and the classic place for security faults: an image is input from strangers |
| ImageSharp, SkiaSharp, Magick.NET | Complete | A license with conditions, or a large native library, in the foundation of a stack |
| The codecs of the operating system | Nothing to ship | Different on each system, none in Melody |
| **Own managed codecs for PNG and JPEG, and an interface for others** | No native code, memory safe, works with NativeAOT and in Melody. PNG is small: .NET has zlib. JPEG is well known, and SIMD makes it fast | Work, and tests against real files |

**Decision: own codecs for PNG and JPEG inside `XenoAtom.Drawing`, and a small interface `IBitmapCodec`** for WebP, AVIF and others, by an application or a later package. No fifth package.

## The types

| Type | Notes |
| :--- | :--- |
| `Bitmap` | Pixels in memory: size, format, kind of alpha. It never changes, so that a renderer can keep it on the GPU by identity. `Bitmap.Load(path)`, `Load(stream)`, `Decode(bytes)`, async forms, `Save`, `ConvertTo` |
| `WritableBitmap` | For programs that change pixels. A `Picture` that contains a `Bitmap` never changes, one that contains a live bitmap may. It has a revision, and knows which part changed since a revision, so that the GPU copy gets only that part and a partial redraw finds it. A frame that is still on its way keeps its pixels |
| `BitmapFormat` | RGBA and BGRA with 8 bits, gray 8, RGBA half float, RGB 10 bits. Each says whether it is sRGB or linear |
| `BitmapInfo` | Codec, size, orientation, color profile, without decoding the pixels |
| `ColorProfile` | What the numbers of a file mean: made of an ICC profile or of the numbers of `cICP` |
| `BitmapDecodeOptions` | Limits for width, height and memory, with safe defaults. A size to decode to: JPEG can decode at 1/2, 1/4 and 1/8 for thumbnails |
| Image source | What a picture refers to: a bitmap, a live bitmap, or something a renderer knows. A renderer that cannot draw a source says so before it draws |
| `ImagePattern` | An image that fills a shape, as a source for a paint: transform, tile modes (clamp, repeat, mirror, none), filter |

**Color.** The profile of the file decides. In a PNG, `cICP` wins over `iCCP`, then `sRGB`, then `gAMA` with `cHRM`; without any of them, gray and color are sRGB. The docs list which primaries and curves are supported. ICC profiles with a matrix and curves (Display P3, Adobe RGB) are converted to the working space in floats, and clipped only when the format of the bitmap needs it. A profile that cannot be converted, such as the tables of CMYK, is not silently treated as something else: `BitmapInfo` names it, and the option says whether to take the plain values or to refuse. EXIF orientation is applied by default.

**Filtering.** Pixels are decoded to linear light and multiplied by their alpha **before** they are filtered or made into mipmaps, or transparent neighbors leave dark edges. Pixel centers are at one half. A source rectangle never reads its neighbors: gutters in an atlas on every level, or clamping in the shader.

## Steps

- [x] `Bitmap`, the live form, their formats, and conversions between them with SIMD.
- [x] PNG: all color types and bit depths, interlaced, palette, transparency, `gAMA`, `sRGB`, `iCCP`, `cICP`. Writing with filters and compression levels. All files of PngSuite.
- [x] JPEG: baseline and progressive, all usual subsampling, restart intervals, gray, YCbCr, RGB, CMYK as Adobe writes it. Smooth upsampling of colors. Decoding at a smaller size. Writing baseline with a quality.
- [x] Limits and damaged files: a fuzzing test with random changes to valid files finds no crash, no hang and no large allocation.
- [x] `IBitmapCodec` and the choice of the codec by the first bytes.
- [x] Images on the GPU: upload without stopping a frame, mipmaps, small images in an atlas, large ones on their own, textures in one array so that many images need few draws. The number of textures per draw comes from the limits of the device (plan 3), and a device with few is tested. The shader writes `nonuniformEXT` around the index and around the `sampler2D`, and the array is no longer than needed: each texture in it costs about 7 ns per pass. A budget, with the rule of plan 4 for places that a recording still needs.
- [x] Filters: nearest, linear, linear with mipmaps, and a bicubic filter for enlarging. `DrawImage` with source and destination rectangles, images split in nine parts, `ImagePattern` for any shape, on the base for paints of plan 8.
- [x] A texture of the application (`XenoAtom.Graphics.Texture`) as an image source, for video or a 3D view, made by `XenoAtom.Drawing.Vulkan`. The docs say who owns it, when it may change, and what happens when the device is lost. The CPU renderer refuses it, unless it comes with a bitmap to use instead.
- [x] Benchmarks of the codecs against SkiaSharp and ImageSharp: numbers in this plan. The target is no more than twice the time of libjpeg-turbo in SkiaSharp.
- [x] `doc/images.md` for bitmaps, codecs and colors.
- [x] `doc/images.md` for the drawing of images, and its review.

## Tests

- PNG without color conversion: the raw samples are equal to those of PngSuite and of a second decoder, for each bit depth.
- Color conversion on its own, against computed values.
- JPEG: decoders may differ in the inverse transform and in how they enlarge colors. So compare with libjpeg-turbo in a fixed setting, with a tolerance for each kind of subsampling, and state it. A small set of files with a free license.
- Golden images for filters, tile modes and mipmaps. White next to transparent, neighbors in an atlas, a source rectangle inside of an image.

## What the first part decided

The first part is everything up to the codecs, without the GPU. Where it differs from the text above, this is why:

| Decision | Reason |
| :--- | :--- |
| A `Bitmap` has no color profile and no `Dispose`. Its pixels are sRGB, or linear light with the primaries of sRGB | `Color` has no color space either. A profile at each bitmap would ask every user of the pixels to look at it. The memory is managed, so a bitmap can be shared without an owner |
| `Premultiplied` means multiplied in linear light | The stack blends in linear light. Pixels that were multiplied after encoding would get wrong edges |
| `Rgb10Srgb` is always opaque | Two bits of alpha are of no use, and GPU formats with them are for screens |
| A profile that cannot be converted is refused by default, and `IgnoreUnsupportedProfile` takes the plain numbers | Wrong colors that nobody notices are worse than an exception with the name of the profile |
| A profile that fits sRGB at 8 and at 10 bits is sRGB, with the exact curve | The usual file has 1024 rounded points. It means sRGB, and its rounding would get into images with 16 bits. Real files are 0.1 steps of 10 bits away, and the limit is 0.45 |
| A damaged or truncated file gives an exception, never half of an image | One rule that is easy to test. libpng and libjpeg-turbo show what they have |
| `MaxMemory` counts the rows in work too, and no image is wider than $2^{25}$ pixels, whatever the options | A file with one very wide row could ask for gigabytes that nobody had counted |
| One exception, `BitmapDecodeException`, with a `BitmapDecodeError` | A program that opens files from strangers catches one type, and can still tell a limit from damage |
| JPEG writes only opaque bitmaps | Dropping an alpha without a word shows colors that nobody was meant to see |
| `BitmapDecodeOptions.CreateBitmap` for codecs of others | Orientation, profile, format and limits are the same work for every codec |
| ImageSharp is not in the benchmarks | Version 3.1.12 has known vulnerabilities, and later ones do not build without a license key. It was measured once, outside of the repository |

**The pixels of a JPEG** are those of libjpeg-turbo with its default settings, bit by bit. So there is no tolerance to state for a kind of subsampling. Not supported: 12 bits, arithmetic coding, lossless and hierarchical files. At most 256 scans, because each one goes over the whole image, and a small file can have very many. The slowest file for the default limits (13,300 × 13,300 gray pixels, 253 scans, 408 KB) takes 4.8 s.

**zlib.** `DeflateDecoder` of .NET 11 reads the chunks where they are. The checksum of zlib is computed with vectors by our own code: that of `ZLibStream` took 1.8 of the 4 ms for a screenshot.

**`XenoAtom.Collections`** holds the list of the parts of an ICC profile in a JPEG. The buffers of `FileContent` and `BitmapInfo` stay arrays, because an asynchronous read needs a `Memory<byte>`, which a list does not give.

### How it was checked

- PNG: of the 176 files of PngSuite, 162 give the samples of libpng, and the 14 damaged ones are refused. libpng reads 768 files of the encoder, with all formats, filters and four levels, and gets the same samples (with linear light, 0.1 % of them differ by one step of 65,535, at the middle between two).
- JPEG: 50 files at 4 scales have the hash of what libjpeg-turbo decodes. The encoder writes the same bytes as `cjpeg`.
- Colors: against the formulas in `double`, and against the colors of plan 1. The conversion of the ICC profiles that macOS has differs from SkiaSharp by one step of 255 at most. SkiaSharp ignores `cICP`, so that chunk has no second decoder.
- Damage: random changes to valid files, with a page behind the data that must not be read. In all, 41 million changed JPEG files and 68 million changed PNG files, some decoded and most refused, without another exception or a read behind the end. The slowest took 71 ms. The first runs found two faults in PNG, which have a test now. All code without bounds checks was also read once more, line by line, with the callers that check its lengths. This found nothing.
- Every test also runs without vectors. The CI runs them on x64 and ARM64.
- The orchestrator and a second model (codex) have reviewed the code. The second one proved 11 faults with tests, and all are fixed: copies of a reader or a writer that ended the change of somebody else, rounding at the middle between two numbers (10 bits, half floats, the alpha), a curve that fits sRGB only at 8 bits, a NaN as the alpha, wrong exceptions for strides and options, names of profiles, a sentence of the docs, and a test that could not fail.

### Numbers

Apple M4 Pro, .NET 11, one thread, images of 2048 × 1365 pixels. SkiaSharp 4.159 has libjpeg-turbo and libpng inside, ImageSharp is 3.1.12 with one thread. Milliseconds:

| Task | Here | SkiaSharp | Ratio | ImageSharp |
| :--- | ---: | ---: | ---: | ---: |
| Decode a JPEG | 4.5 | 3.3 | 1.37 | 12.0 |
| Decode a JPEG at 1/4 of its size | 2.3 | | | |
| Decode a JPEG with Display P3 to sRGB | 13.6 | 23.3 | 0.58 | |
| Decode a PNG, photo | 16.1 | 13.6 | 1.19 | 21.9 |
| Decode a PNG, screenshot | 2.8 | 3.6 | 0.77 | 2.6 |
| Encode a JPEG | 9.2 | 9.0 | 1.02 | 28.5 |
| Encode a PNG, photo | 149 | 416 | 0.36 | 704 |
| Encode a PNG, screenshot | 25 | 58 | 0.43 | 74 |
| `ConvertTo`, sRGB to half floats | 5.6 | 7.1 | 0.79 | |
| `ConvertTo`, half floats to sRGB | 6.2 | 7.8 | 0.79 | |

`CodecBenchmarks` and `BitmapColorBenchmarks` give the first two columns. The last one is the best of many runs in a loop, where our time for the screenshot was 2.2. The target, twice the time of SkiaSharp, is met everywhere.

Files: a JPEG of the photo has 255,536 bytes (SkiaSharp 231,721, with Huffman codes made for the file), a PNG 2,569,781 (2,552,999), and the window 174,859 (177,901).

- Real photos: 3072 × 2048 pixels without subsampling take 20.8 ms (SkiaSharp 21.0), a progressive file 76 ms (55).
- A decoded bitmap allocates its pixels and at most 23 KB. All other buffers come from the shared pool.
- Of the 4.5 ms for a JPEG, the bits take 1.6, the inverse transform 1.0, and enlarging and converting the colors 1.5. The transform took 1.7 before: both passes in one method had more variables than the JIT allows (512), so it kept all vectors in memory. Each pass is a method of its own now. The rest is spread over all instructions.
- Half floats are read two pixels at a time. Loading one pixel into a part of a register made each wait for the one before: 3.6 against 0.7 ns per pixel.

## What the second part decided

The second part is images on the GPU. `ImageCache` decides which image is in which texture, and knows no object of the GPU. `ImageStore` has the textures, and `ImageWriter` lets compute shaders write them.

| Decision | Reason |
| :--- | :--- |
| Compute shaders convert the pixels and make the mipmaps, for every format. The processor only copies the bytes | The table below. They are as exact as the processor, and the fastest way in all but one case: with 4,096 × 4,096 pixels of 8 bits that need no conversion, the driver takes the same time within the spread. Its mipmaps are wrong where a size is odd |
| A texture has pixels that are multiplied by their alpha: 8 bits encoded for sRGB, or 16 bits in linear light for `Rgb10Srgb` and `RgbaF16Linear` | Filters then need no more work in the shader. Bitmaps that are opaque or `Premultiplied` keep their bytes |
| A level is half as large as the one before, rounded down, and a pixel is the mean of the area that it covers there | With an odd size, a pixel covers a bit more than two. Two pixels each would shift the image |
| The shader decodes sRGB itself when it makes a level | The texture unit of this Mac decodes with few bits, and dark colors were up to 0.7 steps of 255 away instead of 0.5 |
| Images up to 256 pixels share textures, which begin with 512 × 512 pixels and grow to 2048 × 2048. The smallest level has 4 to 7 pixels in the longer direction, and an image begins at a multiple of its size in this level | No two images have a pixel together in any level, so there are no gutters: the shader clamps |
| A place in a shared texture is written once. When less than a quarter of what was given is still in use, the texture leaves, and its images get a place in another one when they are drawn again | A recording that waits never sees other pixels. The library keeps a disposed texture alive as long as a recording needs it |
| A `WritableBitmap` has up to three textures that take turns, more only while recordings need them | A frame on its way keeps its pixels, and nobody waits for the GPU. Each texture gets what has changed since its own revision |
| `Render` locks a `WritableBitmap` only when its revision is new | It would otherwise wait for a thread that writes the next frame of a video, although the last one is on the GPU |
| The budget is 256 MB. Over it, the textures that were not drawn for the longest time leave, but never those of the frame | A frame that needs more is drawn, and the next one is below the budget again |
| The cache does not keep a bitmap alive | It looks every 120 frames for the ones that are gone |
| An image that is larger than a texture can be, or than 65,535 pixels, becomes a smaller one, halved on the processor | It can still be drawn. The shaders have two sizes in 32 bits |
| Without memory for its texture, an image is not drawn, and the next frame tries again | A frame without one image is better than none |

### Numbers of the upload

`dotnet run -c Release -- images`, Apple M4 Pro, median of 15 in ms from the call until the GPU is done, with all levels. The error is the largest one in all smaller levels, in steps of 255:

| Images | Format | Processor | Driver | Compute | Error: processor, driver, compute |
| :--- | :--- | ---: | ---: | ---: | :--- |
| 1,024 of 64 × 64 | `Rgba8Srgb`, opaque | 24.38 | 3.97 | 1.45 | 1.1, 1.0, 1.1 |
| 1,024 of 64 × 64 | `Rgba8Srgb`, straight | 34.28 | 14.18 | 1.38 | 1.0, 1.1, 1.0 |
| 1,024 of 64 × 64 | `Bgra8Srgb`, premultiplied | 26.08 | 4.59 | 1.38 | 1.0, 1.1, 1.0 |
| 1,024 of 64 × 64 | `Gray8Srgb`, opaque | 25.25 | 4.00 | 0.51 | 1.0, 0.9, 1.0 |
| 1,024 of 64 × 64 | `Rgb10Srgb`, opaque | 43.58 | 23.22 | 1.10 | 0.0, 0.0, 0.1 |
| 1,024 of 64 × 64 | `RgbaF16Linear`, straight | 34.90 | 14.93 | 1.41 | 0.1, 0.1, 0.2 |
| 1 of 2,047 × 1,365 | `Rgba8Srgb`, opaque | 8.71 | 1.25 | 0.60 | 1.0, 15.4, 1.0 |
| 1 of 2,047 × 1,365 | `Rgba8Srgb`, straight | 14.24 | 7.48 | 0.59 | 1.0, 108.0, 1.0 |
| 1 of 2,047 × 1,365 | `Bgra8Srgb`, premultiplied | 8.40 | 3.20 | 1.12 | 1.0, 108.0, 1.0 |
| 1 of 2,047 × 1,365 | `Gray8Srgb`, opaque | 8.31 | 2.00 | 0.54 | 1.0, 14.0, 1.0 |
| 1 of 2,047 × 1,365 | `Rgb10Srgb`, opaque | 22.68 | 14.98 | 0.81 | 0.1, 14.8, 0.4 |
| 1 of 2,047 × 1,365 | `RgbaF16Linear`, straight | 17.36 | 9.63 | 1.80 | 0.1, 107.4, 0.4 |
| 1 of 4,096 × 4,096 | `Rgba8Srgb`, opaque | 44.72 | 9.39 | 8.37 | not measured |
| 1 of 4,096 × 4,096 | `Rgba8Srgb`, straight | 79.85 | 43.86 | 9.70 | not measured |
| 1 of 4,096 × 4,096 | `Bgra8Srgb`, premultiplied | 44.55 | 7.94 | 9.83 | not measured |
| 1 of 4,096 × 4,096 | `Gray8Srgb`, opaque | 44.21 | 8.89 | 2.85 | not measured |
| 1 of 4,096 × 4,096 | `Rgb10Srgb`, opaque | 129.08 | 88.94 | 7.70 | not measured |
| 1 of 4,096 × 4,096 | `RgbaF16Linear`, straight | 98.03 | 56.99 | 13.45 | not measured |

"Processor" is one thread with the vectors of the library, "driver" converts on the processor and lets `vkCmdBlitImage` make the levels.

### Drawing

An image is one of the paints of plan 8: `GpuImage` has the 64 bytes of a `GpuPaint` and a place in the same buffer. So `DrawImage` is a rectangle with a paint, and `ImagePattern` works in every shape and stroke.

| Decision | Reason |
| :--- | :--- |
| `default(ImageOptions)` is the whole image, with an opacity of 1 and `LinearMipmap` | It is what almost everybody wants |
| The nine parts are one shape. The shader finds the part of each pixel | Nine rectangles would have seams, where the edges of two lie in one pixel. It takes 10 paints |
| `ImageOptions.Scale` says how many pixels are in a unit in the corners | An image for a display with a scale of 2 has corners with twice the pixels |
| The shader clamps to the pixels that a level may read. A pixel of a smaller level that has a part of a neighbor is not among them | No gutters, and a source rectangle never shows what is beside it. When a level has no such pixel, the one before is used |
| `Clamp` uses the filter of the hardware where all four pixels belong to the image, and reads the pixels one by one at its edge. The shader asks for it before the other modes, because almost every image only clamps. `Repeat`, `Mirror`, `None` and `Cubic` always do that | An image in a shared texture cannot use the modes of a sampler. At the edge, a sampler also reads the pixel beside the image, with a share of 0: Lavapipe made NaN of a NaN there |
| A new shared texture is cleared once, in all levels | Its memory can hold anything until an image is written. A texture with one image needs no clear, because the upload writes all of it |
| An image with its own size on whole pixels is read without a filter, which the processor decides for each image. Not with `Cubic` | It is the most common image of a user interface, and both linear filters give the same pixels. `Cubic` also cuts a color off at its alpha, which changes pixels that are brighter than it |
| `Cubic` is the curve of Catmull and Rom, and `LinearMipmap` when the image gets smaller | It goes through the pixels, so an image with its own size does not change |
| Frames with an image have shaders of their own, with the array of textures. Frames with colors or gradients keep theirs | Reading an array needs a feature of the device, and the code for images made a pixel of a gradient 3 to 10 % slower |
| The first frame only waits for the pipelines that it needs. Another thread creates the others at once | All three sets one after the other made the first frame of a process 56 ms longer. Created later, they would stop an animation |
| Attributes in the source say what is inlined into the loop over the commands. What is rare or large is a call, and so is the loop itself | The JIT only inlines so much into a method, and decided anew with each change of the loop. With images or gradients in it, it no longer inlined the method for shapes, and frames without any image took 15 to 30 % longer |
| A frame without a clip in tiles asks one counter, not each clip. The common formula has a way of its own, and its memory is not cleared before it is computed | The clips by a path made each shape 5 to 7 % more expensive, also in frames without such a clip |
| One check in front of all that is not a plain shape drops what is outside of the window. Paths have their own in the loop, whose bounds the search for their tiles uses again | Of a map or a long page, most is not visible, and the methods behind the check are large. With one check for all, the bounds of each visible path were moved to pixels twice |
| The array has at most 256 textures, or what the device allows. A frame with more is drawn with several draw calls, and a device without an index for each pixel has an array of one | Tests draw the same picture with arrays of 1, 2, 3 and 7, and on a device without the features |
| `TextureImage` in `XenoAtom.Drawing.Vulkan` is a texture of the application. A renderer that cannot read it draws its `Fallback`, or throws before it records anything | A disposed texture or one of another device is a fault of the program, not of the content |

**Tests.** `ExactImage` computes the color of each pixel with `double`, straight from the definitions. 1,360 random images, in all formats, filters and tile modes, with turned and scaled matrices, source rectangles and nine parts, are within 0.009 in linear light. Of that, 0.0045 is the rounding of a stored number, and the rest is the filter of the hardware, whose shares have 8 bits. An image with its own size keeps all its bytes.

### Numbers of the drawing

Apple M4 Pro, 3072 × 2048 pixels, against `main` without images. Other programs were running, with a load of 4 to 6.

| What | Before | With images |
| :--- | ---: | ---: |
| A pixel of a color | 0.023 ns | 0.023 ns |
| A pixel of a gradient, the best of 3 runs for each of 12 kinds | 0.040 to 0.086 ns | 0.040 to 0.085 ns |
| Creating a renderer, 5 runs | 22 to 24 ms | 26 to 40 ms |
| Its first frame, with a gradient, 5 runs | 76 to 79 ms | 60 to 108 ms, 3 of them up to 65 |

A frame with 5,000 draws of 500 icons of 64 × 64 pixels takes 0.5 to 0.6 ms of the processor, with the recording, and 1.6 to 7.3 ms of the GPU, whose clock changes when it has little to do. The first frame of a process with an image takes 112 to 119 ms.

The time of the GPU for images of several sizes, in ms, 2 runs. The first column is the state before the edges were read pixel by pixel, which could give a wrong color there. A part of the gain comes from plan 8, whose shader ends early for a pixel that is completely inside.

| What | Filter of the hardware everywhere | Edges by pixel | Clamping asked first | A kind of its own for one pixel |
| :--- | ---: | ---: | ---: | ---: |
| 5,000 icons at their own size | 1.58, 1.68 | 1.35, 1.63 | 1.13, 1.13 | 0.87, 0.87 |
| 200 images of 300 × 300 at their own size | 1.40, 1.40 | 1.23, 1.22 | 1.10, 1.10 | 0.96, 0.92 |
| The same, 1.5 times as large | 2.96, 2.96 | 2.77, 2.76 | 2.68, 2.68 | 2.86, 2.86 |
| The same, 0.4 times as large | 1.38, 1.38 | 1.60, 1.60 | 1.45, 1.45 | 1.67, 1.67 |
| 1.5 times as large, with `Cubic` | 8.15, 8.15 | 8.10, 8.10 | 7.37, 7.37 | 8.20, 8.19 |

The third column is what the shader does. The last one would make images at their own size another 13 to 23 % faster, but all others 7 to 15 % slower than now, so it was left out.

**The loop over the commands** (`FrameBuilder.Add`). Time alone cannot decide a difference of 5 %: the same program took 475 µs in one process and 543 in another. So the instructions of a frame were counted (`proc_pid_rusage` of macOS), each scene in a process of its own, because the profile of one scene shapes the code of the next. `FrameBenchmarks.Build`, against the state before the clips by a path (`36687b0`):

| Scene | With the clips | Now | With the clips, no profile | Now, no profile |
| :--- | ---: | ---: | ---: | ---: |
| Dashboard | +5.4 % | −1.4 to −1.3 % | +7.5 % | 0.0 % |
| Moving shapes | +5.2 % | −1.5 to −1.1 % | +6.7 % | +0.1 % |
| Map | +4.9 % | −20.7 to −20.4 % | +5.9 % | −17.2 % |
| Board | +6.2 % | −3.6 to −3.5 % | +6.1 % | −1.3 % |
| Icons | +4.8 % | +3.0 % | +4.3 % | +6.6 % |

Each change of the loop is counted with these five scenes, with and without a profile. Icons is 5,000 small paths that are all visible, so no check can save anything there. The other four did not show that it had become slower.

The times of the same benchmark in µs, 2 runs, each scene in a process of its own and nothing else measured beside it:

| Scene | Before the clips | With the clips | Now | Before, no profile | With the clips, no profile | Now, no profile |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 29.3–29.7 | 31.2–31.7 | 28.1–28.3 | 34.3 | 36.6 | 31.5–31.8 |
| Moving shapes | 416–429 | 428 | 405–406 | 497–498 | 507–511 | 494–497 |
| Map | 328–445 | 319–326 | 219–223 | 317–319 | 325–326 | 237–240 |
| Board | 247–248 | 268–270 | 216–221 | 252–254 | 266–267 | 243–245 |
| Icons | 228–229 | 208 | 252–264 | 229–231 | 229–271 | 257–258 |

With NativeAOT, 10,000 moving shapes take 0.46 instead of 0.54 ms, measured before the clips came.

**The scenes of plan 4, which have no image.** Time of the processor for a frame in ms, before the images (`abf8a05`) and with images, text, clips and layers (`f62ccaa`). Each scene in a process of its own, only our renderer, 3 rounds. A range is the medians of the rounds.

| Scene | Same picture | Scrolled | Changed | Same picture, no profile | Scrolled, no profile | Changed, no profile |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dashboard | 0.06 → 0.05–0.06 | 0.06 → 0.05–0.06 | 0.26–0.27 → 0.25–0.26 | 0.07 → 0.06 | 0.07 → 0.06 | 0.29–0.30 → 0.27–0.28 |
| List | 0.05–0.06 → 0.06 | 0.06 → 0.06 | 0.13 → 0.13–0.14 | 0.06–0.07 → 0.06 | 0.06–0.07 → 0.06 | 0.14–0.16 → 0.15 |
| Icons | 0.23–0.27 → 0.30–0.31 | 0.24–0.25 → 0.29–0.30 | 0.97–0.99 → 1.06–1.10 | 0.33–0.34 → 0.29–0.31 | 0.29–0.33 → 0.28–0.29 | 1.14–1.17 → 1.10–1.13 |
| Map | 0.35–0.39 → 0.35–0.38 | 0.40–0.44 → 0.34–0.41 | 1.35–1.37 → 1.32–1.33 | 0.49–0.51 → 0.37–0.39 | 0.52–0.53 → 0.42–0.45 | 1.55–1.57 → 1.41–1.44 |
| Moving shapes | 0.47 → 0.48 | 0.65 → 0.68–0.69 | 1.06–1.08 → 1.02–1.03 | 0.65 → 0.56 | 0.87–0.90 → 0.82 | 1.26–1.32 → 1.16–1.18 |

Without a profile, as with NativeAOT, no scene is slower, and most are faster. With a profile, two are:

- Moving shapes that scroll take 0.68 to 0.69 instead of 0.65 ms.
- Icons takes 0.30 to 0.31 instead of 0.23 to 0.27 ms for the same picture, and about 10 % longer when everything changes.

**Icons.** A frame needs 12 % more instructions than before the images with a profile, and 1.4 % more without. Before the images, the JIT put all the code for paths into the loop when it had a profile. Now each visible path costs a call, the check against the window, the questions about clips and the clipping of its color. This code stays out of the loop, because that keeps plain shapes fast.

The instructions do not explain the time. Moving the bounds only once saved 9 % of them with a profile, but the scene did not get faster. `FrameBenchmarks.Build` takes 10 to 16 % longer than before the clips with a profile, for 3 % more instructions, and 11 to 12 % longer without, for 6.6 % more. One program also took 229 µs in one process and 271 in another, because the stack was at another place. [Plan 10](2026-12-25-drawing-10-ready.md#many-small-paths) says where the cycles go.

## Not in this plan

Animated images, WebP, AVIF, GIF, HEIF, raw photos, editing.
