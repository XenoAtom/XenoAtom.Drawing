---
title: "Drawing 7: images"
status: in-progress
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
- [ ] `doc/images.md` for the drawing of images, and its review.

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
| The budget is 256 MB. Over it, the textures that were not drawn for the longest time leave, but never those of the frame | A frame that needs more is drawn, and the next one is below the budget again |
| The cache does not keep a bitmap alive | It looks every 120 frames for the ones that are gone |
| An image that is larger than a texture can be becomes a smaller one, halved on the processor | It can still be drawn |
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
| `Clamp` uses the filter of the hardware. `Repeat`, `Mirror`, `None` and `Cubic` read the pixels one by one | An image in a shared texture cannot use the modes of a sampler |
| `Cubic` is the curve of Catmull and Rom, and `LinearMipmap` when the image gets smaller | It goes through the pixels, so an image with its own size does not change |
| Frames with paints have shaders of their own, with the array of textures. Frames with colors only keep theirs | Reading an array needs a feature of the device, and nobody else should pay for it |
| The array has at most 256 textures, or what the device allows. A frame with more is drawn with several draw calls, and a device without an index for each pixel has an array of one | Tests draw the same picture with arrays of 1, 2, 3 and 7, and on a device without the features |
| `TextureImage` in `XenoAtom.Drawing.Vulkan` is a texture of the application. A renderer that cannot read it draws its `Fallback`, or throws before it records anything | A disposed texture or one of another device is a fault of the program, not of the content |

**Tests.** `ExactImage` computes the color of each pixel with `double`, straight from the definitions. 1,360 random images, in all formats, filters and tile modes, with turned and scaled matrices, source rectangles and nine parts, are within 0.009 in linear light. Of that, 0.0045 is the rounding of a stored number, and the rest is the filter of the hardware, whose shares have 8 bits. An image with its own size keeps all its bytes.

## Not in this plan

Animated images, WebP, AVIF, GIF, HEIF, raw photos, editing.
