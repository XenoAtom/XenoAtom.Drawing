# Masks

A mask is a `DestinationIn` layer, drawn **last**, inside a group of its own:

```csharp
using (recorder.Clip(field))        // limits the layers
using (recorder.Layer(1))           // the mask counts only for this group
{
    recorder.Draw(list);
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
    {
        // Opaque stays, transparent disappears: the last 50 units fade out
        recorder.FillRect(field, new LinearGradient(
            new(0, field.Bottom - 50), new(0, field.Bottom), Colors.Black, Colors.Transparent));
    }
}
```

- Without the outer `Layer(1)` the mask removes everything that was drawn before, also outside of the list.
- Only the alpha of the mask counts. Its color does not matter.
- What the mask does not cover disappears too.

Fade at both ends, with one gradient:

```csharp
static LinearGradient FadeEnds(RectF64 area, double length) => new(
    area.TopLeft,
    area.BottomLeft,
    [
        new(0, Colors.Transparent),
        new(length / area.Height, Colors.Black),
        new(1 - length / area.Height, Colors.Black),
        new(1, Colors.Transparent),
    ]);
```

## By the brightness

In SVG (and with `mask-mode: luminance`) white shows and black hides. Add `IsLuminanceMask`:

```csharp
using (recorder.Layer(1))
{
    recorder.DrawImage(photo, card);
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, IsLuminanceMask = true }))
    {
        recorder.Draw(mask);
    }
}
```

## Other ways

| For | Simpler and faster |
| :--- | :--- |
| A hard edge: round corners, a star | `Clip` with the shape |
| A hole | `ClipOut`, or `ClearRect` |
| An image inside letters | Text with an `ImagePattern` as its paint |
| A photo with a soft edge all around | The mask is a shape in a layer with a `Blur` |
| The inverse of a mask | `DestinationOut` instead of `DestinationIn` |
