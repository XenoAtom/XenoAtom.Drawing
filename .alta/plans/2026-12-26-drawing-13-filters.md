---
title: "Drawing 13: filters and backdrops of the web"
status: ready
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
// Closed, and never changed once it is made, as PaintSource. A picture keeps the reference.
public abstract class LayerFilter
{
    public static LayerFilter Source { get; }      // what the layer drew
    public static LayerFilter SourceAlpha { get; } // its alpha, in black
    public LayerFilter Input { get; init; }        // Source if it is not set
    public RectF64? Region { get; init; }          // cuts the result, in units of the layer
    public BlendSpace? Space { get; init; }        // null: the numbers of the frame
}

public readonly struct LayerOptions
{
    public LayerFilter? Filter { get; init; }
    public LayerFilter? Backdrop { get; init; }          // its Source is what lies below the layer
    public RoundedRectF64? BackdropArea { get; init; }   // cuts what it reads, and its result
}
```

## Decisions

- **`Blur`, `ColorMatrix` and `TintColor` stay** as the short form of the most common graph. An animated blur then allocates nothing. Both forms at once throw an `ArgumentException`. `DrawBackdrop` stays in the same sense, for a backdrop without a group.
- **Colors are cut to 0 to 1 after each step of a filter**, as the specification says. The short form does not do this, and its docs say so.
- **Steps that change single colors have no pass of their own.** Matrices, tables, offsets, floods and the change of the space become a list that one draw runs for each pixel, also at the end of a blur.
- **An offset is not such a step:** by a part of a pixel it reads neighbors, and it cannot change places with a cut or a table. If it is whole, it only moves the place where the next step reads.
- **New shaders are made when they are first needed**: about three, for single points, neighbors and noise. If a long list of steps is faster in two draws, it gets two. The shaders of shapes, text and images do not change.
- **Four areas are kept apart:** what a backdrop reads, the edge where a blur mirrors, the region that cuts one step, and the clip of the result. Each step knows how far it reads backwards, and how far a change reaches forwards.
- **A graph stays, its numbers can move.** A transition changes a blur, a contrast and an offset in each frame. A graph can name such numbers, and the recorder copies their values with the layer. So no new graph is made, and an older recording keeps its values.
- **A step is a result of `LayerPlan`** (plan 12): `TryBeginResult` with the results that it reads, `Read` before each draw that shows one, `EndResult`. The plan finds pages that no step shares with what it reads, so a graph names no groups of its own.
- **A draw has at most `ImageArray.MaxTextures` images**, which `ImageBatches` binds together. A device without arrays has one, and a step with two inputs is still one draw: its second input then has a binding of its own, `_convertLayout` at set 2, as the copies of blend modes have today. A test runs all steps with `maxTextures: 1`. A merge of more inputs than a draw can read becomes several draws.
- **The time of a filter does not depend on the pixels.** Otherwise a page could measure what it must not read. So the code without a GPU has no shortcut for transparent or equal pixels inside of a filter.
- **At most 256 steps and 1,024 inputs** in a graph and 32 × 32 values in a convolution, checked when the graph is made and not in a frame. The steps run one after the other and are not layers in each other, whose limit is 64. Each one is computed once, also with many readers. The memory that counts is that of the results that live at the same time.
- **The engine** resolves names, units, percentages and default regions, and inputs that a page must not read.

## Steps

- [ ] The types with their moving numbers, their equality, `RedrawHistory`, and how far each step reads around a pixel.
- [ ] Chains: steps that change colors in one draw, with their space and the cut to 0 to 1. The matrices of all CSS functions, with the numbers of the specification.
- [ ] A drop shadow that draws its content once. Two lengths of a blur, and its edges: none, clamp, mirror, repeat.
- [ ] Regions, offset, flood, merge, blend, composite with `arithmetic`, tables and powers. With these, nearly all filters of real pages work.
- [ ] The backdrop as part of a layer: opacity, mask, clip and blend mode apply to the backdrop and the element once. The blur mirrors at the border, which is a choice. A backdrop without a group effect costs what it costs today. Panels share one copy only if nothing that one of them reads was drawn between them. What a rotated layer reads outside of its border can move into it.
- [ ] The rest: morphology, noise, displacement, tile, a picture as an input, convolution, light. Each is rare, but an engine with SVG that ignores one draws something wrong without a word.
- [ ] All of it without a GPU, with threads and `Vector128`.
- [ ] A way to create the pipelines before the first frame that needs them.
- [ ] The limits: the memory of all results that live at the same time, and a smaller scale for a layer that is too large, which `RenderResult` reports. Lengths and places of the filter stay the same then. Tests: a chain of 200 steps, and one result that is read many times.
- [ ] The matrices of the short form keep their numbers. `CreateSaturation` differs from `saturate()` of CSS in the last digits, so the CSS one is new.

**Tests.** The formulas of the specification in `double` are the reference, and the C program of the specification for the noise. The files of resvg that are left out today because of a filter agree. Cases for regions, edges and spaces come from `css/filter-effects` of [web-platform-tests](https://github.com/web-platform-tests/wpt), written as calls of our API.

**Zero allocations:** a graph that stays, on content that changes in each frame, and an animated blur of the short form.
