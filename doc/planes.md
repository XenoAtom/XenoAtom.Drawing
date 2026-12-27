# Planes in space

A plane draws a flat picture with perspective. A space sorts its planes by depth and cuts them where they cross. Both give the same result with the GPU and without one.

![Two UI cards and a translucent glass ribbon crossing in perspective, a five-card cover carousel sorted by depth, and a double-sided card showing its front and back](img/gallery/planes.png)

## One plane

Use `Plane` when a card, a cover or a surface needs perspective (`Matrix4x4F64`). For plain moves, turns and scales, a 2D [`Matrix3x2F64`](primitives.md#matrices) keeps edges and text sharp with no extra page.

```csharp
var turned = Matrix4x4F64.CreateRotationY(0.5)
    * Matrix4x4F64.CreatePerspective(600)
    * Matrix4x4F64.CreateTranslation(200, 140, 0);

using (recorder.Plane(turned))
{
    recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-80, -100, 80, 100), 12), Colors.SteelBlue);
    recorder.FillRect(new RectF64(-60, -60, 60, -40), Colors.White);
}
```

- **Coordinates on the plane lie at $z = 0$.** In picture space, $+x$ goes right, $+y$ goes down and $+z$ comes toward the viewer: larger $z / w$ is nearer, as in CSS.
- **Matrices multiply left to right:** `first * second` applies `first` first. Put `CreatePerspective(distance)` after the 3D rotations, and the screen translation last.
- **`Plane(planeTransform, options, transform)`** applies a 2D matrix after the projection.
- **Without perspective and without `Scale`, there is no page.** A plane whose $w$ is constant ($M_{14} = M_{24} = 0$, $M_{44} > 0$) draws directly as a sharp layer.

| `PlaneOptions` | What it does |
| :--- | :--- |
| `IsBackHidden` | Draws nothing when the back face of the plane faces the viewer. Decided by the matrix of the plane alone, as in CSS: a mirrored picture shows the same sides |
| `Scale` | Fixes the resolution of the plane's page in pixels per local unit, instead of choosing it automatically |

## A space with crossing planes

Outside of a space, planes are drawn in recording order. Put them in `Space()` when they must be sorted by depth or when two planes cross each other:

```csharp
var left = Matrix4x4F64.CreateRotationY(0.6)
    * Matrix4x4F64.CreatePerspective(500)
    * Matrix4x4F64.CreateTranslation(160, 120, 0);
var right = Matrix4x4F64.CreateRotationY(-0.6)
    * Matrix4x4F64.CreatePerspective(500)
    * Matrix4x4F64.CreateTranslation(160, 120, 0);

using (recorder.Space())
{
    using (recorder.Plane(left))
    {
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-70, -50, 70, 50), 10), Colors.Crimson);
    }
    using (recorder.Plane(right))
    {
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-70, -50, 70, 50), 10), Colors.RoyalBlue);
    }
}
```

- **`Space(transform)`** moves, scales or turns the whole space with a 2D matrix.
- **Only direct `Plane` children are tilted in the space.** Shapes, text, images, `Layer`, `Draw(Picture)` and a nested `Space` recorded directly in a space flatten into implicit flat planes at $z = 0$.
- **A `Clip` inside a space** cuts the planes and flat shapes recorded inside it. A `Clip` around the space cuts the finished result.
- **Coplanar planes** keep their recording order.

### Edges along a cut

Where planes do not cross, each plane is drawn directly with smooth outer edges. Where planes cross, the touching group shares 16 coverage samples per pixel (as in [`IsSeamless`](layers.md#shapes-that-share-an-edge)):

- **Outer edges stay smooth.**
- **Cut edges meet exactly.** Neighboring pieces partition the 16 samples of each pixel with no gap, no background leak and no double-blended seam on translucent planes.
- **A flat plane in a cut group** keeps target-aligned pixels on its page, so away from the cut it matches an ordinary layer bit for bit.

## Isolation, text and redraws

- **Each plane isolates its content.** Blend modes and backdrops inside a plane only see what is drawn on that plane (as in a CSS stacking context and backdrop root).
- **Text in a plane or space is always grayscale**, never LCD subpixel text, so letters stay calm while cards turn.
- **Automatic scale moves in steps.** Without an explicit `PlaneOptions.Scale`, the renderer chooses a page scale in steps of $2^{1/4}$ above the largest screen scale of the plane. While a turning card stays on one step, its page size and glyph tiles stay cached.
- **The look never depends on `Area` or `Trim`.** A partial frame and a frame after `Trim` choose the same page scale and the same cut pieces as a complete frame.
- **Partial redraws:** in [`RedrawHistory`](redraw.md), changing only what is inside one plane redraws that plane alone. Adding, removing or moving any plane in a space redraws the whole space, because cuts and depth order connect its planes.

## Mapping CSS 3D transforms

| CSS | Here |
| :--- | :--- |
| `perspective: d` with `perspective-origin: (ox, oy)` | `CreateTranslation(-ox, -oy, 0) * CreatePerspective(d) * CreateTranslation(ox, oy, 0)` |
| `transform: A B` (applied right to left) | `B * A` in `Matrix4x4F64` (applied left to right) |
| `transform-style: preserve-3d` | `recorder.Space()` around the elements of one 3D rendering context, each drawn in a `Plane` with its accumulated 4×4 matrix |
| `transform-style: flat` (or a grouping property such as `opacity` or `filter`) | End the `Space`, or record inside a `Layer` or a nested `Plane` so its children flatten |
| `backface-visibility: hidden` | `new PlaneOptions { IsBackHidden = true }` |

## Limits

- **Cuts in one space:** up to 256 planes are cut, producing at most 16,384 pieces. Beyond that, planes are sorted by depth without cutting and `RenderResult.ReducedBy` has `RenderLimitKinds.Planes`.
- **Page size and memory:** each plane's page is capped by the device's texture limit and the shared layer-pixel budget. A reduced page scale sets `RenderResult.ReducedBy` to `RenderLimitKinds.ImageSize`; an omitted page or cut group sets `RenderResult.OmittedBy` to `RenderLimitKinds.LayerPixels`.
- **Behind the viewer:** geometry with $w \le 0$ is clipped before projection. A matrix with `NaN` or infinity draws nothing.
- **Reading a picture:** [`Picture.Read()`](reading.md) reads standalone `Plane` scopes, and throws `NotSupportedException` when a picture contains a `Space`.
