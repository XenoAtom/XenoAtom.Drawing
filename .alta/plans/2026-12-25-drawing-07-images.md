---
title: "Drawing 7: images"
status: draft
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
| `BitmapBuilder` or a writable form | For programs that make pixels. Says which part changed, so that the GPU copy is updated in place |
| `BitmapFormat` | RGBA and BGRA with 8 bits, gray 8, RGBA half float, RGB 10 bits. Each says whether it is sRGB or linear |
| `BitmapInfo` | Size, format, orientation, without decoding the pixels |
| `DecodeOptions` | Limits for width, height and memory, with safe defaults. A size to decode to: JPEG can decode at 1/2, 1/4 and 1/8 for thumbnails |
| `ImagePaint` | An image as a paint: transform, tile modes (clamp, repeat, mirror, none), filter |

Color: the profile of the file decides. sRGB and gray are direct. ICC profiles with a matrix and curves (Display P3, Adobe RGB) are converted to the working space. Others are taken as sRGB, and `BitmapInfo` says so. EXIF orientation is applied by default.

## Steps

- [ ] `Bitmap`, its formats, and conversions between them with SIMD.
- [ ] PNG: all color types and bit depths, interlaced, palette, transparency, `gAMA`, `sRGB`, `iCCP`, `cICP`. Writing with filters and compression levels. All files of PngSuite.
- [ ] JPEG: baseline and progressive, all usual subsampling, restart intervals, gray, YCbCr, RGB, CMYK as Adobe writes it. Smooth upsampling of colors. Decoding at a smaller size. Writing baseline with a quality.
- [ ] Limits and damaged files: a fuzzing test with random changes to valid files finds no crash, no hang and no large allocation.
- [ ] `IBitmapCodec` and the choice of the codec by the first bytes.
- [ ] Images on the GPU: upload without stopping a frame, mipmaps made in linear light, small images in an atlas, large ones on their own, textures in one array so that many images need one draw. A budget.
- [ ] Filters: nearest, linear, linear with mipmaps, and a bicubic filter for enlarging. `DrawImage` with source and destination rectangles, images split in nine parts, `ImagePaint` for any shape.
- [ ] A texture of the application (`XenoAtom.Graphics.Texture`) as an image, for video or a 3D view, in `XenoAtom.Drawing.Vulkan` only.
- [ ] Benchmarks of the codecs against SkiaSharp and ImageSharp: numbers in this plan. The target is no more than twice the time of libjpeg-turbo in SkiaSharp.
- [ ] `doc/images.md`, and the review.

## Tests

Decoded pixels against SkiaSharp: equal for PNG, within 2 of 255 for JPEG. Files of all kinds from PngSuite and a small set of JPEG files with a free license. Golden images for filters, tile modes and mipmaps.

## Not in this plan

Animated images, WebP, AVIF, GIF, HEIF, raw photos, editing.
