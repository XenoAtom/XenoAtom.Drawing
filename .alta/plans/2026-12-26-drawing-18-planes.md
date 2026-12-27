---
title: "Drawing 18: planes in space"
status: done
created: 2026-12-26
summary: Flat pictures with perspective, as in CSS transforms - turned cards, carousels, planes that are sorted by depth and cut each other. With a GPU and without.
---

# Drawing 18: planes in space

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). It needs the base and the pages with a matrix of [plan 12](2026-12-26-drawing-12-pages.md), and what [plan 13](2026-12-26-drawing-13-filters.md) says about the areas that a backdrop reads.

## The problem

`perspective` and `preserve-3d` are the only part of CSS that cannot be drawn with what we have. Our docs say today: draw into a texture, and turn that one in space yourself. A web engine cannot do this well, because the turned texture has to come back between two draws of the page, below clips and blend modes. Without a GPU it cannot do it at all.

Real scenes are rare: Chrome counts them on 0.8 % of the pages. But a page that has one is wrong without it.

## The types

```csharp
/// <summary>Starts a plane: what is drawn next is a flat picture, which is shown with perspective.</summary>
public RecordingScope Plane(in Matrix4x4F64 transform, in PlaneOptions options);

/// <summary>Starts a space: its planes are sorted by their depth, and cut each other.</summary>
public RecordingScope Space();

public readonly struct PlaneOptions
{
    public bool IsBackHidden { get; init; } // draws nothing if the back is in front (decided by the matrix of the plane alone, as in CSS)
}
```

- **The engine** multiplies the matrices of its elements and gives one for each plane. It decides what is flattened.
- **`Matrix4x4F64`** joins the values. .NET has this matrix only with `float`.
- **Without a `Space`**, planes are drawn in the order in which they were recorded. What lies in a space and in no plane is a plane that is not turned.

## How a plane is drawn

1. What lies behind the viewer is cut away, where $w \le 0$, and what lies outside of the target. This happens before the division by $w$, because close to the viewer nothing has a largest size.
2. In a space, planes that cross are cut into parts, and all parts are sorted from back to front.
3. The content is drawn once into a page. Chosen automatically, its scale goes in steps of $2^{1/4}$ above the largest scale on the screen (with 1 % room downwards, within a limit, and never depending on `Area`), so text stays calm while a plane turns and is rasterized again only when a step changes. An explicit `PlaneOptions.Scale` never changes. The renderer does not remember a scale across frames, because then a picture would look different after `Trim`.
4. The polygon of the plane is an ordinary path. Its paint reads the page with perspective.

So clips, blend modes and smooth edges work as they are. Only the paint is new, and it has a pipeline of its own.

**Only the outer edges of a plane are smooth.** Where a plane was cut, two smooth edges would let the background shine through. A path does not know which of its edges is a cut, so this is new: the polygon carries it, or the parts of a plane share their samples, as in a seamless layer. The first step decides between the two with a trial.

**Limits:** 256 planes are cut in one space. If there are more, they are only sorted, and `RenderResult` says so.

## Numbers

`Matrix4x4F64`, Apple M4 Pro (ARM64, .NET 11.0.100), nanoseconds per value over 1000 values (undisturbed: 0.4 other cores, 0.2 % GPU):

| Operation | `Matrix4x4F64` (`double`) | `Matrix4x4` (`float`) |
| :--- | ---: | ---: |
| Multiply | 4.48 ns | 2.73 ns |
| Invert (power-of-two row equilibration + `perm(\|A\|)` check + exponent-separated fallback) | 24.15 ns | 7.61 ns |
| Transform `PointF64` to `(X, Y, Z, W)` | 0.98 ns | — |

Machine code instructions (body only, excluding frame saves/restores; ARM64 from RyuJIT `FullOpts`, x64 from `ilc` NativeAOT 11.0 for Linux and Windows):

| Operation | ARM64 | x64 AVX2 | x64 AVX-512 | x64 without AVX |
| :--- | ---: | ---: | ---: | ---: |
| `Multiply4x4` | 88 (0 stack, 0 calls) | 92–94 (0 stack, 0 calls) | 92 (0 stack, 0 calls) | 130 (4 stack, 0 calls) |
| `TransformPoint4x4` | 19–20 (0 stack, 0 calls) | 19–21 (0 stack, 0 calls) | 19–21 (0 stack, 0 calls) | 25–27 (0 stack, 0 calls) |
| `IsIdentity4x4` | 27 (0 stack, 0 calls) | 25 (0 stack, 0 calls) | 23 (0 stack, 0 calls) | 31 (0 stack, 0 calls) |
| `IsFinite4x4` | 24 (0 stack, 0 calls) | 29 (0 stack, 0 calls) | 28 (0 stack, 0 calls) | 29 (0 stack, 0 calls) |
| `Equality4x4` | 29 (0 stack, 0 calls) | 27 (0 stack, 0 calls) | 28 (0 stack, 0 calls) | 35 (0 stack, 0 calls) |

`PlaneSpace.Build`, Apple M4 Pro (ARM64, .NET 11.0.100, undisturbed: 0.3 other cores, 0.2 % GPU):

| Case | Mean | Allocated |
| :--- | ---: | ---: |
| 10 crossing planes in perspective | 25.7 µs | 0 B |
| 129 pairwise-crossing planes (hits `MaxPieces` = 16,384) | 5.54 ms | 0 B |
| 256 mutually crossing planes (hits `MaxPieces` = 16,384) | 14.09 ms | 0 B |

Step (1) single-plane rendering (`PlaneStudy`, 1280 × 720, Apple M4 Pro, KosmicKrisp Vulkan):

| Case | GPU wall (ms) | GPU time (ms) | CopyTexture (ms) | Copy % | CPU 1T (ms) | CPU 8T (ms) | CPU B/frame |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 card 800×600 (shapes) | 0.451 | 0.130 | 0.011 | 8.5 % | 1.384 | 0.437 | 0 |
| 1 card 800×600 (with text) | 0.562 | 0.159 | 0.011 | 6.9 % | 3.633 | 0.728 | 0 |
| 20 cards 200×200 (shapes) | 2.660 | 1.123 | 0.036 | 3.2 % | 3.410 | 0.752 | 0 |
| 20 cards 200×200 (with text) | 2.942 | 1.242 | 0.036 | 2.9 % | 4.868 | 0.996 | 0 |
| Floor to horizon ($k=9$, 870×10377 → 1024×10752) | 4.828 | 1.516 | 0.046 | 3.1 % | 21.882 | 10.806 | 0 |

Step (1) non-plane overhead (`1c41ebfb` vs `248f58f1`, `DOTNET_TieredPGO=0`, `old / new / new / old`, undisturbed 0.4–0.6 cores):

| Scene | GPU `FrameBenchmarks` old → new (µs) | Delta | CPU `PixelStudy` 1T Same old → new (ms) | Delta |
| :--- | ---: | ---: | ---: | ---: |
| Dashboard | 29.99 → 29.97 | −0.07 % | 9.06 → 8.99 | −0.77 % |
| Moving shapes | 435.51 → 436.40 | +0.20 % | 22.21 → 22.92 | +3.20 % |
| Map | 182.18 → 181.61 | −0.31 % | 25.71 → 26.32 | +2.37 % |
| Icons | 156.49 → 157.39 | +0.57 % | 13.86 → 13.15 | −5.12 % |
| Board | 245.46 → 246.19 | +0.30 % | — | — |
| Editor / List / Page | 20.97→20.84 / 35.25→35.51 / 20.19→20.10 | −0.6 % / +0.7 % / −0.4 % | — | — |

Step (2) `Space()` rendering (`PlaneStudy spaces`, 3072 × 2048, all cards turning, Apple M4 Pro, KosmicKrisp Vulkan, undisturbed: 1.1 cores, 0.1 % GPU):

| Space case (3072 × 2048, all cards turning) | GPU wall (ms) | GPU time (ms) | CPU 1T (ms) | CPU 8T (ms) |
| :--- | ---: | ---: | ---: | ---: |
| 10 cards 600×400 crossing | 14.942 | 3.552 | 53.168 | 11.212 |
| 10 cards 600×400 no contact | 1.571 | 0.637 | 34.189 | 6.654 |
| 100 cards 200×150 no contact | 9.348 | 7.362 | 42.400 | 16.408 |

GPU breakdown of the 100 cards (with per-page hardware timestamps): page render passes 47 %, `CopyPageWithPadding` 26 %, mipmap levels 24 %, main pass 3 %.

On Windows, the GPU takes for the same scenes:

| Scene, all cards turning | RTX 4070 | RX 7600 XT |
| :--- | ---: | ---: |
| 10 cards 600×400 crossing | 0.607 ms | 1.893 ms |
| 10 cards 600×400 no contact | 0.352 ms | 0.546 ms |
| 100 cards 200×150 no contact | 0.986 ms | 2.601 ms |

The 100 cards have 1.25 times the pixels of the ten without contact. So about half of their time on the RTX 4070, and three quarters on the RX 7600 XT, is for the passes and not for the pixels. Several pages in one pass would save most of it. At 2.6 ms for a hundred cards that all turn, that is not needed for 1.0.0, and [the known issues](../../doc/known-issues.md#what-can-be-added) have it.
Batching several pages into one render pass is deferred until desktop Windows numbers are available, as Metal/KosmicKrisp per-pass overhead is much higher than desktop GPUs.

Automatic scale steps ($2^{1/4}$, 1 % room downwards) on 10 turning crossing cards (`PlaneStudy steps`, 3072 × 2048, 40 frames): continuous automatic scale was `11.226 / 14.713 ms` GPU wall (`3.619 / 5.578 ms` GPU time, `3.68M` page px/frame); stepped automatic scale is `2.939 ms` GPU wall / `1.719 ms` GPU time on the 37 unchanged-step frames (`0` new glyph atlas slots, `0` restarts) and `3.223 ms` med / `3.318 ms` max (`1.952 ms` GPU time, `6` new atlas slots) on the 3 step-changed frames (`4.48M` page px/frame, +21.7 %), matching explicit `Scale = 1.5` (`4.067 ms` before / `1.787 ms` after TieredPGO, `5.48M` page px/frame). Thin-shape 20-angle error vs `PlaneReference` improved from `0.00573 / 0.3445` (GPU) to `0.00350 / 0.2846`.

T-junction background-leak measurement (16×16-ray `PlaneReference`, opaque planes over pure green background):
- 16 random 3–8 opaque plane components (75,127 fully covered pixels): GPU `0` leaked (`0.0000 %`, max leak `0.00000`), CPU `0` leaked (`0.0000 %`, max leak `0.00000`).
- 32 exposed 3-plane T-junction angles (103,600 fully covered pixels): GPU `0` leaked (`0.0000 %`, max leak `0.00000`), CPU `0` leaked (`0.0000 %`, max leak `0.00000`).

## Steps

- [x] `Matrix4x4F64`, with the machine code and benchmarks as for the other values.
- [x] The exact reference: a ray for each of 16 × 16 samples of a pixel against all planes, in `double`.
- [x] One plane, with a GPU: cut, page, paint. The derivatives come from the formula and not from neighbors, so parts of a frame give the same pixels.
- [x] The space: cut and sort. Planes in the same place keep their order. Random and degenerate planes never hang.
- [x] The same without a GPU.
- [x] The same frame drawn first, again, after `Trim` and in parts gives the same pixels.
- [x] `Area`, `RedrawHistory`, `Bounds`, LCD text that is off in a plane, a plane inside of a layer and the other way round.
- [x] A page of the Gallery, and cases of `css/css-transforms` of [web-platform-tests](https://github.com/web-platform-tests/wpt), written as calls.

**Zero allocations:** a card that turns, and a space with ten planes that cross (verified 0 B/frame in steady state on both GPU and CPU).
