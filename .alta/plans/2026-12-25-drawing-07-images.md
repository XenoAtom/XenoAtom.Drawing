---
title: "Drawing 7: images"
status: approved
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
| `Bitmap` | Pixels in memory: size, stride, format, kind of alpha, color profile. Immutable once shared, so that a renderer can keep it on the GPU by identity. `Bitmap.Load(path)`, `Load(stream)`, `Decode(bytes)`, async forms, `Save` |
| `LiveBitmap` or a better name | For programs that change pixels. A `Picture` that contains a `Bitmap` never changes, one that contains a live bitmap may. It has a revision, and knows which part changed since a revision, so that the GPU copy gets only that part and a partial redraw finds it. A frame that is still on its way keeps its pixels |
| `BitmapFormat` | RGBA and BGRA with 8 bits, gray 8, RGBA half float, RGB 10 bits. Each says whether it is sRGB or linear |
| `BitmapInfo` | Size, format, orientation, without decoding the pixels |
| `DecodeOptions` | Limits for width, height and memory, with safe defaults. A size to decode to: JPEG can decode at 1/2, 1/4 and 1/8 for thumbnails |
| Image source | What a picture refers to: a bitmap, a live bitmap, or something a renderer knows. A renderer that cannot draw a source says so before it draws |
| `ImagePaint` | An image as a paint: transform, tile modes (clamp, repeat, mirror, none), filter |

**Color.** The profile of the file decides. In a PNG, `cICP` wins over `iCCP`, then `sRGB`, then `gAMA` with `cHRM`; without any of them, gray and color are sRGB. The docs list which primaries and curves are supported. ICC profiles with a matrix and curves (Display P3, Adobe RGB) are converted to the working space in floats, and clipped only when the format of the bitmap needs it. A profile that cannot be converted, such as the tables of CMYK, is not silently treated as something else: `BitmapInfo` names it, and the option says whether to take the plain values or to refuse. EXIF orientation is applied by default.

**Filtering.** Pixels are decoded to linear light and multiplied by their alpha **before** they are filtered or made into mipmaps, or transparent neighbors leave dark edges. Pixel centers are at one half. A source rectangle never reads its neighbors: gutters in an atlas on every level, or clamping in the shader.

## Steps

- [ ] `Bitmap`, the live form, their formats, and conversions between them with SIMD.
- [ ] PNG: all color types and bit depths, interlaced, palette, transparency, `gAMA`, `sRGB`, `iCCP`, `cICP`. Writing with filters and compression levels. All files of PngSuite.
- [ ] JPEG: baseline and progressive, all usual subsampling, restart intervals, gray, YCbCr, RGB, CMYK as Adobe writes it. Smooth upsampling of colors. Decoding at a smaller size. Writing baseline with a quality.
- [ ] Limits and damaged files: a fuzzing test with random changes to valid files finds no crash, no hang and no large allocation.
- [ ] `IBitmapCodec` and the choice of the codec by the first bytes.
- [ ] Images on the GPU: upload without stopping a frame, mipmaps, small images in an atlas, large ones on their own, textures in one array so that many images need few draws. The number of textures per draw comes from the limits of the device (plan 3), and a device with few is tested. The shader writes `nonuniformEXT` around the index and around the `sampler2D`, and the array is no longer than needed: each texture in it costs about 7 ns per pass. A budget, with the rule of plan 4 for places that a recording still needs.
- [ ] Filters: nearest, linear, linear with mipmaps, and a bicubic filter for enlarging. `DrawImage` with source and destination rectangles, images split in nine parts, `ImagePaint` for any shape.
- [ ] A texture of the application (`XenoAtom.Graphics.Texture`) as an image source, for video or a 3D view, made by `XenoAtom.Drawing.Vulkan`. The docs say who owns it, when it may change, and what happens when the device is lost. The CPU renderer refuses it, unless it comes with a bitmap to use instead.
- [ ] Benchmarks of the codecs against SkiaSharp and ImageSharp: numbers in this plan. The target is no more than twice the time of libjpeg-turbo in SkiaSharp.
- [ ] `doc/images.md`, and the review.

## Tests

- PNG without color conversion: the raw samples are equal to those of PngSuite and of a second decoder, for each bit depth.
- Color conversion on its own, against computed values.
- JPEG: decoders may differ in the inverse transform and in how they enlarge colors. So compare with libjpeg-turbo in a fixed setting, with a tolerance for each kind of subsampling, and state it. A small set of files with a free license.
- Golden images for filters, tile modes and mipmaps. White next to transparent, neighbors in an atlas, a source rectangle inside of an image.

## Not in this plan

Animated images, WebP, AVIF, GIF, HEIF, raw photos, editing.
