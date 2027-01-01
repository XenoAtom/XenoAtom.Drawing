# Planes in 3D

A `Plane` shows flat content in perspective. Draw the content around (0, 0):

```csharp
var turned = Matrix4x4F64.CreateRotationY(0.5)            // 1. turn around its own center
    * Matrix4x4F64.CreatePerspective(600)                 // 2. distance of the viewer: small = strong
    * Matrix4x4F64.CreateTranslation(200, 140, 0);        // 3. its place in the picture
using (recorder.Plane(turned))
{
    recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-80, -100, 80, 100), 12), Colors.SteelBlue);
}
```

The order of the three matters. x goes right, y down, z toward you. For 2D turns use `Matrix3x2F64`: it is faster and sharper.

## Flip a card

Each side is a plane that hides its back. The back side is turned by half a turn first:

```csharp
void DrawCard(double angle) // 0 shows the front, Math.PI the back
{
    var front = Matrix4x4F64.CreateRotationY(angle)
        * Matrix4x4F64.CreatePerspective(800)
        * Matrix4x4F64.CreateTranslation(200, 140, 0);
    var back = Matrix4x4F64.CreateRotationY(Math.PI) * front;
    var oneSided = new PlaneOptions { IsBackHidden = true };
    using (recorder.Plane(front, oneSided))
    {
        recorder.FillRect(new RectF64(-80, -100, 80, 100), Colors.SteelBlue);
    }
    using (recorder.Plane(back, oneSided))
    {
        recorder.FillRect(new RectF64(-80, -100, 80, 100), Colors.Goldenrod);
    }
}
```

## Several planes with depth

Planes are drawn in the order of the calls. Inside a `Space`, they are sorted by depth and cut where they cross:

```csharp
using (recorder.Space())
{
    for (var i = -2; i <= 2; i++) // a row of covers
    {
        var cover = Matrix4x4F64.CreateRotationY(-0.6 * i)
            * Matrix4x4F64.CreateTranslation(i * 90, 0, -60 * Math.Abs(i))
            * Matrix4x4F64.CreatePerspective(700)
            * Matrix4x4F64.CreateTranslation(300, 150, 0);
        using (recorder.Plane(cover))
        {
            recorder.DrawImage(photo, new RectF64(-70, -70, 70, 70));
        }
    }
}
```

- Only planes directly in the space count. Anything else in it lies at depth 0.
- A space cuts up to 256 planes.
- Blend modes, glass and clips in a plane see only this plane.
- Text has gray edges.

## Which point was hit?

There is no method for it. Invert the matrix, take two points of the ray of the mouse and cut it with z = 0:

```csharp
static bool TryGetLocal(in Matrix4x4F64 plane, PointF64 mouse, out PointF64 local)
{
    local = default;
    if (!plane.TryInvert(out var inverse))
    {
        return false;
    }
    var (x0, y0, z0, w0) = inverse.Transform(mouse.X, mouse.Y, 0);
    var (x1, y1, z1, w1) = inverse.Transform(mouse.X, mouse.Y, 1);
    double a = z0, b = z1 - z0;
    if (b == 0)
    {
        return false;
    }
    double t = -a / b;
    double w = w0 + t * (w1 - w0);
    local = new PointF64((x0 + t * (x1 - x0)) / w, (y0 + t * (y1 - y0)) / w);
    return w > 0;
}
```

From CSS: `transform: A B` is `B * A`, `perspective: d` is `CreatePerspective(d, origin)`, `backface-visibility: hidden` is `IsBackHidden`, and `transform-style: preserve-3d` is a `Space`.
