---
title: "Drawing 12: pictures that become pixels of their own"
status: ready
created: 2026-12-26
summary: The part of the renderer that patterns, animated content, exact filters and perspective all need - content drawn into pixels with a size, a scale and a matrix of its own, read by one or several others, and kept while it does not change.
---

# Drawing 12: pictures that become pixels of their own

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web).

## The problem

Today, a finished layer has the pixels of the target: its page is as large as the target, is read at the same place, and has exactly one reader. This is the fast way, and it stays the way of plain layers. But these features all need content with a size and a scale of its own:

| Feature | What it needs |
| :--- | :--- |
| Tiles of gradients, SVG patterns, `border-image` of a gradient, an SVG file as a background | A picture that is drawn once and read many times. Today, tiles of 4 × 4 pixels on a full screen are 129,600 draws |
| Content that grows or turns in an animation | Pixels that stay while the matrix changes. Today, all its paths and glyphs are prepared again in each frame |
| Filters of rotated content (plan 13) | A layer in the axes of its element |
| Filters with several inputs (plan 13) | A result with several readers |
| Perspective (plan 18) | A flat picture that is read with another matrix |

They are built once, below all of them, in both renderers.

## The types

```csharp
/// <summary>A picture as an image. A renderer draws it once into pixels, and keeps them.</summary>
public sealed class PictureImage : ImageSource
{
    public PictureImage(Picture picture, RectF64 area, Size32 size);
}

public RecordingScope Layer(in LayerOptions options, in Matrix3x2F64 transform);
```

- **`PictureImage` works where a `Bitmap` works**: `DrawImage`, patterns, nine parts, masks. The caller chooses the size, because only the caller knows the scale of the screen and whether an animation runs.
- **A layer with a matrix** has its content, its blur and its filter in its own units. With only a scale and a move, it is drawn as today, pixel for pixel. With a rotation or a skew, and a filter that depends on the axes, the finished layer is drawn once as an image. Otherwise it is drawn as today too.

## Decisions

- **Kept pixels never come from the commands of the caller.** A recording can be submitted late, twice or never, as [our docs promise](../../doc/vulkan.md). So the renderer draws them with commands of its own, which go to the GPU at once, like its tiles and images.
- **A picture that shows a `TextureImage` cannot be kept.** Its pixels are the ones of the moment when the GPU runs. It is drawn again in each frame.
- **Memory:** the pixels count in the budget of the images. A page takes its size from its content, and has a limit: above it, the scale gets smaller, and the content is not left out.
- **The shaders of shapes, text and images do not change.** The result is read like an image. Text in it is gray, and its small letters are fitted to the pixels of the image.

## Steps

- [ ] **Several readers.** `LayerPlan` gives each layer one reader. Then the level of a layer is its longest way to the target, and its page is free after the last reader. All pictures stay equal, and no frame needs more passes, pages or instructions.
- [ ] **Pages with a size and a scale of their own**, filled by commands of the renderer. Their visible part is found from the clip through the matrix.
- [ ] **`PictureImage`** with the GPU: one pass at the first use, then an image. Its smaller copies are made like those of images. A test draws the same picture directly and through an image with one pixel for each pixel: they are equal.
- [ ] **The same without a GPU**, with the surfaces that blurs use.
- [ ] **A layer with a matrix.** The case of resvg that is up to 11 of 255 off, a blur on a rotated shape, agrees.
- [ ] **Content that moves.** A benchmark: a page of text and shapes that grows and turns in each frame, prepared again as today, and as a `PictureImage`. The docs say when which one is better.
- [ ] **`LayerOptions.Mask`:** one paint whose alpha multiplies the finished layer, for a list that fades out at its end. Today it takes two layers. Only if a benchmark shows the gain.
- [ ] **Several windows with one renderer.** The caches count the calls of `Render`, so a window that plays a video takes the tiles of a quiet one away after two seconds. An age for each target replaces it, built on `FrameClock`.
- [ ] **A `PictureImage` with a `BlendSpace` of its own**, if it is simple: a page that mixes sRGB numbers inside of a GUI that mixes light.
- [ ] The SVG test draws patterns in this way, without its limit of 10,000 tiles.
- [ ] `Area`, `RedrawHistory`, `Trim`, a lost device, the long run and the limits know the new objects.

**Zero allocations:** a frame with tiles, a kept picture whose matrix changes, and a layer with a matrix, after the first frames.
