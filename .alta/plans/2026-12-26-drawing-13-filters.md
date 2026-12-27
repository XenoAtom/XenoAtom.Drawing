---
title: "Drawing 13: filters and backdrops of the web"
status: done
created: 2026-12-26
summary: A graph of filters with a color space for each step, all functions of CSS and all primitives of SVG, and a backdrop that is one group with its element. With a GPU and without.
---

# Drawing 13: filters and backdrops of the web

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). It needs the base of [plan 12](2026-12-26-drawing-12-pages.md) with all its tests, and its layers with a matrix.

## The problem

A layer has one blur, one matrix and one tint, in this order, in the numbers that the frame mixes. For a web engine this is wrong or slow in these cases:

| Case | What happens today |
| :--- | :--- |
| CSS filters work in sRGB, SVG filters in linear light by default, on the same page | One `BlendSpace` for a frame cannot say this |
| `drop-shadow()` | Its content is drawn twice, and $2^n$ times for $n$ of them in a chain |
| `brightness(2) brightness(0.5)` | Gives the original back. The specification limits each step to 0 to 1 |
| `backdrop-filter` on a dialog that fades in | `DrawBackdrop` changes the pixels before the element is there, so its opacity cannot apply to both |
| `stdDeviation="8 0"` | The renderer can do it, the API cannot say it |
| `feFlood`, `feTurbulence`, `feTile` and others | Missing |

`filter` is in the style sheets of 56 % of the page loads in Chrome, and `backdrop-filter` in 40 %. This counts what a sheet contains and not what is drawn, so it is an upper limit.

## The types

```csharp
// Closed, and never changed once it is made, as PaintSource. Equal if it is the same object.
public abstract class LayerFilter
{
    public static LayerFilter Source { get; }   // what the layer drew, or what lies below it for a backdrop
    public RectF64? Region { get; init; }       // cuts the result, in units of the layer
    public BlendSpace? Space { get; init; }     // null: the numbers of the frame
}

public readonly struct LayerOptions
{
    public LayerFilter? Filter { get; init; }
    public LayerFilter? BackdropFilter { get; init; }    // its Source is what lies below the layer
    public RoundedRectF64? BackdropArea { get; init; }   // cuts what it reads, and its result
    public bool IsOpenToBackdrops { get; init; }         // a backdrop in this layer also sees what lies below the layer
}
```

Each kind of step is a sealed class. One that reads a picture has an `Input`, which is `Source` if it is not set. Properties have the defaults of SVG, and a test compares them with a table of the specification.

| Class | Constructor | Properties | SVG and CSS |
| :--- | :--- | :--- | :--- |
| `CropFilter` | `(RectF64 region)` | `Input` | the filter region that cuts `SourceGraphic` |
| `BlurFilter` | `(double blur)`, `(SizeF64 blur)` | `Input`, `Edges` | `feGaussianBlur`, `blur()` |
| `DropShadowFilter` | `(SizeF64 offset, double blur, Color color)`, and with `SizeF64 blur` | `Input` | `feDropShadow`, `drop-shadow()` |
| `ColorMatrixFilter` | `(in ColorMatrix matrix)` | `Input` | `feColorMatrix`, eight functions of CSS |
| `ColorCurveFilter` | `()` | `Input`, `Red`, `Green`, `Blue`, `Alpha` | `feComponentTransfer` |
| `OffsetFilter` | `(SizeF64 offset)` | `Input` | `feOffset` |
| `FloodFilter` | `(Color color)` | | `feFlood` |
| `MergeFilter` | `(params ReadOnlySpan<LayerFilter> inputs)`, the lowest first | | `feMerge` |
| `BlendFilter` | `(BlendMode mode, LayerFilter below)` | `Input` | `feBlend`, and `feComposite` but for `arithmetic` |
| `ArithmeticFilter` | `(double k1, double k2, double k3, double k4, LayerFilter below)` | `Input` | `feComposite` with `arithmetic` |
| `MorphologyFilter` | `(SizeF64 radius)` | `Input`, `IsDilation` | `feMorphology` |
| `NoiseFilter` | `(SizeF64 frequency)` | `OctaveCount`, `Seed`, `IsFractal`, `IsStitched` | `feTurbulence` |
| `DisplacementFilter` | `(LayerFilter map, double scale)` | `Input`, `ChannelX`, `ChannelY` | `feDisplacementMap` |
| `ConvolutionFilter` | `(int columns, int rows, params ReadOnlySpan<double> kernel)` | `Input`, `Divisor`, `Bias`, `Target`, `Edges`, `PreservesAlpha` | `feConvolveMatrix` |
| `TileFilter` | `()` | `Input` | `feTile` |
| `PictureFilter` | `(Picture picture)` | | `feImage` |
| `DiffuseLightFilter`, `SpecularLightFilter` | `(LightSource light)` | `Input`, `Color`, `SurfaceScale`, `Strength`, and `Exponent` for the second | `feDiffuseLighting`, `feSpecularLighting` |

- `ColorCurve` and `LightSource` are structs, `ColorChannel` is an enum. `ColorMatrix.AlphaOnly` gives the alpha of any step, in black.
- `Space` has no effect in `CropFilter`, `OffsetFilter`, `TileFilter`, `FloodFilter` and `PictureFilter`. For `DisplacementFilter` it is the space of the map only.
- **Edges are an `ImageTile`**: `None` for a blur, `Clamp` for a convolution. The edge is around the area of the input: its `Region`, or the one that a step without neighbors has from its own input. The source of a backdrop has the `BackdropArea`. So one graph serves panels of all sizes. `TileFilter` repeats the same area.
- `kernelUnitLength` is left out: the specification calls it deprecated.

**Numbers that move.** The step is the name of its numbers, and the recorder copies them:

```csharp
using (recorder.Layer(new LayerOptions { Filter = contrast }, [new(blur, 32 * t), new(contrast, ColorMatrix.CreateContrast(1 + t))])) { … }
```

`FilterChange` has a constructor for each kind of step with numbers, and one for the `Region` of any step. Not in it: kinds, inputs, `Space`, `Edges`, tables, curves and kernels. The last change of a number counts, and a step that is in both graphs changes in both.

**Pipelines:** `Task VulkanRenderer.PrepareAsync(Picture picture)`, called on the thread that renders, creates what the first frame with a picture needs: for its layers, filters, blend modes, backdrops and videos. The target is the one of the last frame. An overload takes the `OutputDescription` and the `RenderOptions` of a first frame. `Dispose` waits for it. A failure of the device is in the task, and does not stop a later frame.

## Decisions

- **`Blur`, `ColorMatrix` and `TintColor` stay** as the short form of the most common graph. An animated blur then allocates nothing. Both forms at once throw an `ArgumentException`. `DrawBackdrop` stays in the same sense, for a backdrop without a group.
- **A step cuts the colors that it calculates itself to 0 to 1:** matrix, curves, `arithmetic`, convolution, light and blend. Source, blur, offset, crop, merge, tile, morphology, displacement and the picture of a shadow keep what they get, so a photo in Display P3 is not duller below a shadow. For colors of sRGB this gives the pixels of the specification. The short form cuts nothing, and its docs say so.
- **The filtered backdrop is the first thing in its layer.** So `Filter`, `Opacity`, `BlendMode`, a mask in the layer and the clip around it apply to it and to the content once. In a seamless layer it has the samples of this layer, so a background with the same border hides it completely. `BackdropFilter` without a `BackdropArea` throws, and an area without a filter has no effect.
- **`IsOpenToBackdrops`** is for `isolation: isolate` and round corners with `overflow: hidden`, which are layers for us but do not end what a backdrop sees. It counts only in a layer without an opacity, a filter, a backdrop filter and a blend mode.
- **If a number is not finite, nothing of the layer is drawn**, as in the short form.
- **Steps that change single colors have no pass of their own.** Matrices, tables, offsets, floods and the change of the space become a list that one draw runs for each pixel, also at the end of a blur.
- **An offset is not such a step:** by a part of a pixel it reads neighbors, and it cannot change places with a cut or a table. If it is whole, it only moves the place where the next step reads.
- **New shaders are made when they are first needed**: about three, for single points, neighbors and noise. If a long list of steps is faster in two draws, it gets two. The shaders of shapes, text and images do not change.
- **Four areas are kept apart:** what a backdrop reads, the edge where a blur mirrors, the region that cuts one step, and the clip of the result. Each step knows how far it reads backwards, and how far a change reaches forwards.
- **A graph stays, its numbers can move.** A transition changes a blur, a contrast and an offset in each frame. The recorder copies the changed values with the layer. So no new graph is made, and an older recording keeps its values.
- **A step is a result of `LayerPlan`** (plan 12): `TryBeginResult` with the results that it reads, `Read` before each draw that shows one, `EndResult`. The plan finds pages that no step shares with what it reads, so a graph names no groups of its own.
- **A draw has at most `ImageArray.MaxTextures` images**, which `ImageBatches` binds together. A device without arrays has one, and a step with two inputs is still one draw: its second input then has a binding of its own, `_convertLayout` at set 2, as the copies of blend modes have today. A test runs all steps with `maxTextures: 1`. A merge of more inputs than a draw can read becomes several draws.
- **The time of a filter does not depend on the pixels.** Otherwise a page could measure what it must not read. So the code without a GPU has no shortcut for transparent or equal pixels inside of a filter.
- **At most 256 steps and 1,024 inputs** in a graph and 32 × 32 values in a convolution, checked when the graph is made and not in a frame. Radius, octaves and the length of a table have limits too, so that none of them can stop a frame. The steps run one after the other and are not layers in each other, whose limit is 64. Each one is computed once, also with many readers. The memory that counts is that of the results that live at the same time.
- **The engine** resolves names, units, percentages and default regions, and inputs that a page must not read.

## Steps

- [x] The types with their moving numbers, their equality, `RedrawHistory`, and how far each step reads around a pixel.
- [x] Chains: steps that change colors in one draw, with their space and the cut to 0 to 1.
  - The five scenes, which have no filter, need between 0.006 % less and 0.023 % more instructions.
- [x] A drop shadow that draws its content once. Two lengths of a blur.
- [x] The edges of a blur: none, clamp, mirror, repeat.
- [x] Regions, offset, flood, merge, blend, composite with `arithmetic`, tables and powers. With these, nearly all filters of real pages work.
  - The five scenes, which have no filter, need between 0.03 % and 0.75 % less instructions: the check that leaves out what is outside of the window became shorter. No picture of the Gallery changes.
  - Two regions that share no place leave nothing, also if both touch the same pixel.
  - What a step shows beside its bounds ends after four pixels, in a full frame and in a part of it.
- [x] The backdrop as part of a layer: opacity, mask, clip and blend mode apply to the backdrop and the element once. The blur mirrors at the border, which is a choice. A backdrop without a group effect costs what it costs today. Panels share one copy only if nothing that one of them reads was drawn between them. What a rotated layer reads outside of its border can move into it.
  - The five scenes have no such layer. They need between 0.019 % less and 0.011 % more instructions, and no picture of the Gallery changes.
  - With `ContinuesTarget`, the backdrop of a layer at the root sees the old pixels, as `DrawBackdrop` does.
- [x] `IsOpenToBackdrops`.
  - The five scenes have no such layer. They need between 0.011 % less and 0.003 % more instructions, and no picture of the Gallery changes.
- [x] The rest: morphology, noise, displacement, tile, a picture as an input, convolution, light. Each is rare, but an engine with SVG that ignores one draws something wrong without a word.
  - The five scenes, which have no filter, need between 0.005 % less and 0.005 % more instructions, and no picture of the Gallery changes.
  - A region does not end what a backdrop in a picture of the filter reads, and neither does the area of a `BackdropFilter`. All pictures of such a filter then have the same pixels, also what is beside the region or the area.
  - A picture in a filter shows all that one in the layer shows, also planes, and images that change while the picture stays. It keeps its own edges in a scope with sharp ones.
  - With pictures, and with the planes, canvases and sharp edges that they can have, the five scenes need between 0.003 % less and 0.012 % more instructions, and no picture of the Gallery changes.
  - The noise is the one of browsers. They keep the long directions of its table, which the current text of the specification leaves out.
  - The bias of a convolution is the one of browsers too. They do not multiply it by the alpha, as the formula of the specification does.
  - On an Apple M4 Pro, 16 layers of 3072 × 2048 pixels with a table of 32 × 32 took 2.06 s, and 5.9 s without a GPU. With 8 × 8 they took 157 ms and 525 ms. So a pass with more than 64 factors counts its reads for `LayerPixels`: its pixels, times the factors divided by 64. With a GPU, a frame then has three such layers, by these numbers about 0.4 s. Without one it has 15, by these numbers about 5.5 s, and 250 with a table of 8 × 8, about 8 s.
- [x] All of it without a GPU, with threads and `Vector128`.
  - Random graphs of all steps give the same pixels with 1, 2, 5 and 16 threads, and the CI runs all tests without AVX2 and without SIMD.
- [x] `PrepareAsync`.
  - It takes a picture and not a filter, because a page can need pipelines of several features at once, and only the renderer knows which. Its time on the thread that renders, on an Apple M4 Pro with 800 × 600 pixels, without a cache of pipelines:

    | First use | Without it | After it |
    |---|---|---|
    | A layer with a filter in linear light, in a program that draws already | 97 to 119 ms | 12 to 24 ms |
    | A blend mode, in such a program | 88 to 170 ms | 6 to 9 ms |
    | A filter or a blend mode in the very first frame, with the overload | 173 to 199 ms | 35 to 63 ms |

  - The rest of the time has no pipeline in it, which a test checks. The test also has planes, and the last pass for a screen with PQ or Display P3.
- [x] The limits: the memory of all results that live at the same time, and a smaller scale for a layer that is too large, which `RenderResult` reports. Lengths and places of the filter stay the same then. Tests: a chain of 200 steps, and one result that is read many times.
- [x] The matrices of all functions of CSS in `ColorMatrix`: `CreateContrast`, `CreateGrayscale`, `CreateHueRotation(degrees)`, `CreateInversion` and `CreateSepia` are new, and `CreateSaturation` gets the numbers of the specification.

**Tests.** The formulas of the specification in `double` are the reference, and the C program of the specification for the noise, without the change that no browser has. The files of resvg that are left out today because of a filter agree. Cases for regions, edges and spaces come from `css/filter-effects` of [web-platform-tests](https://github.com/web-platform-tests/wpt), written as calls of our API.

**Zero allocations:** a graph that stays, on content that changes in each frame, a graph whose numbers change in each frame, and an animated blur of the short form.
