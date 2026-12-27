---
title: "Drawing 18: planes in space"
status: in-progress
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
    public bool IsBackHidden { get; init; } // draws nothing if the back is in front
}
```

- **The engine** multiplies the matrices of its elements and gives one for each plane. It decides what is flattened.
- **`Matrix4x4F64`** joins the values. .NET has this matrix only with `float`.
- **Without a `Space`**, planes are drawn in the order in which they were recorded. What lies in a space and in no plane is a plane that is not turned.

## How a plane is drawn

1. What lies behind the viewer is cut away, where $w \le 0$, and what lies outside of the target. This happens before the division by $w$, because close to the viewer nothing has a largest size.
2. In a space, planes that cross are cut into parts, and all parts are sorted from back to front.
3. The content is drawn once into a page. Its scale is the largest that the plane has on the screen, within a limit, and never depends on `Area`. While a plane moves, a changing scale would make text tremble. So the caller can set the scale. The renderer does not remember one, because then a picture would look different after `Trim`.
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

## Steps

- [x] `Matrix4x4F64`, with the machine code and benchmarks as for the other values.
- [x] The exact reference: a ray for each of 16 × 16 samples of a pixel against all planes, in `double`.
- [ ] One plane, with a GPU: cut, page, paint. The derivatives come from the formula and not from neighbors, so parts of a frame give the same pixels.
- [x] The space: cut and sort. Planes in the same place keep their order. Random and degenerate planes never hang.
- [ ] The same without a GPU.
- [ ] The same frame drawn first, again, after `Trim` and in parts gives the same pixels.
- [ ] `Area`, `RedrawHistory`, `Bounds`, LCD text that is off in a plane, a plane inside of a layer and the other way round.
- [ ] A page of the Gallery, and cases of `css/css-transforms` of [web-platform-tests](https://github.com/web-platform-tests/wpt), written as calls.

**Zero allocations:** a card that turns, and a space with ten planes that cross.
