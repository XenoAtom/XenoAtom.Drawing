---
title: Planes in 3D
---
# Planes in 3D

A plane draws flat content in 3D perspective, such as a turning card, a tilted cover or a web page with 3D transforms.

```csharp
var turned = Matrix4x4F64.CreateRotationY(0.5)
    * Matrix4x4F64.CreatePerspective(600)
    * Matrix4x4F64.CreateTranslation(200, 140, 0);

using (recorder.Plane(turned))
{
    recorder.FillRoundedRect(
        new RoundedRectF64(new RectF64(-80, -100, 80, 100), 12),
        Colors.SteelBlue);
    recorder.FillRect(new RectF64(-60, -60, 60, -40), Colors.White);
}
```

![Two cards and a ribbon of glass that cross in perspective, five covers in a row, and a card with a front and a back](../img/gallery/planes.png)

Everything that a recorder draws can be in a plane: shapes, text, images and layers.

## The matrix

Read it from left to right. The first matrix is applied first:

1. **Turn the card** around its own center, so draw it around (0, 0).
2. **Add the perspective.** The number is the distance of the viewer. A small one gives a strong effect.
3. **Move the card** to its place in the picture.

The x axis goes to the right, y goes down, and z comes toward you.

For 2D moves, rotations and scaling, use [`Matrix3x2F64`](primitives.md) instead. It is faster and sharper.

## Planes that cross

Planes are drawn in the order in which you record them. Put them into a `Space` to sort them by depth. Planes that cross are cut where they meet:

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
        recorder.FillRoundedRect(
            new RoundedRectF64(new RectF64(-70, -50, 70, 50), 10),
            Colors.Crimson);
    }
    using (recorder.Plane(right))
    {
        recorder.FillRoundedRect(
            new RoundedRectF64(new RectF64(-70, -50, 70, 50), 10),
            Colors.RoyalBlue);
    }
}
```

- **Only planes directly in the space are tilted.** Anything else in it lies flat, at a depth of 0.
- **Planes at the same depth** keep their order.
- **A clip around the space** cuts the finished picture. A clip in it cuts the planes that it contains.

## The back of a card

A plane shows its content from both sides, mirrored from behind. For a card with two faces, draw two planes, and hide the back of each one:

```csharp
var front = Matrix4x4F64.CreateRotationY(2.5)
    * Matrix4x4F64.CreatePerspective(600)
    * Matrix4x4F64.CreateTranslation(200, 140, 0);
var back = Matrix4x4F64.CreateRotationY(Math.PI) * front;
var options = new PlaneOptions { IsBackHidden = true };

using (recorder.Plane(front, options))
{
    recorder.FillRect(new RectF64(-80, -100, 80, 100), Colors.SteelBlue);
}
using (recorder.Plane(back, options))
{
    recorder.FillRect(new RectF64(-80, -100, 80, 100), Colors.Goldenrod);
}
```

## Good to know

- **A plane with perspective is drawn into an image first.** The image then gets its place in 3D. Its resolution fits the screen, and changes only in steps while the plane turns. `PlaneOptions.Scale` sets a fixed one.
- **A flat plane outside a `Space` needs no image,** unless you set a `Scale`. It is as sharp as a shape with a matrix.
- **Text in a plane has gray edges,** never the colored ones for LCD screens.
- **Blend modes and glass in a plane** only see this plane.
- **A change in one plane** draws only this plane again, if you use a [redraw history](redraw.md). When a plane moves, its whole space is drawn again.
- **A space cuts up to 256 planes.** With more, it sorts them without cutting, and the [result](rendering.md#when-something-is-missing) says so.

## From CSS

| CSS | Here |
| :--- | :--- |
| `perspective: d` with an origin | `CreateTranslation(-x, -y, 0) * CreatePerspective(d) * CreateTranslation(x, y, 0)` |
| `transform: A B` | `B * A`, because CSS applies the last one first |
| `transform-style: preserve-3d` | A `Space` with a `Plane` for each element, and its whole matrix |
| `transform-style: flat` | A `Plane` in a `Plane` |
| `backface-visibility: hidden` | `PlaneOptions.IsBackHidden` |
