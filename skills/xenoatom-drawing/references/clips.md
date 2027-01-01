# Clips

Inside a `Clip`, only what lies in its shape shows. The scope ends with its `using`. Never call it without one.

```csharp
using (recorder.Clip(new RoundedRectF64(card, 16)))
{
    recorder.DrawImage(photo, card);
}
```

It takes a `RectF64`, a `RoundedRectF64`, a `GeometryPath` (with a `FillRule`) or a `PathBuilder`, and a matrix as the last argument.

- Nested clips show what is inside **all** of them.
- Several shapes in one clip show what is inside **any** of them:

```csharp
using (recorder.Clip([
    new(ring) { FillRule = FillRule.EvenOdd },
    new(leaf) { Transform = Matrix3x2F64.CreateTranslation(50, 0) },
]))
{
    recorder.FillRect(card, Colors.Teal);
}
```

- `ClipOut` hides what is **inside** the shape. Use it for a hole, or to keep a shadow from showing through a transparent card:

```csharp
using (recorder.ClipOut(card))
{
    recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.3), Blur = 12 });
}
recorder.FillRect(card, Colors.White.WithAlpha(0.8));
```

## Scroll

```csharp
using (recorder.Clip(field))
{
    recorder.Draw(list, Matrix3x2F64.CreateTranslation(field.Left, field.Top - scroll));
}
```

Round the offset to whole pixels of the screen, so that text stays calm and the GPU uses its work again: `Math.Round(scroll * scaleOfTheScreen) / scaleOfTheScreen`.

## By text

Add the letters to a path with `TextLayout.AddOutline(builder)`, and clip with the builder. To fill letters with a gradient or an image, a paint is simpler: see the skill `xenoatom-drawing-text`.

## What looks wrong

| You see | Cause and repair |
| :--- | :--- |
| A thin line of another color at a round corner | Each shape is cut by itself. Put a layer with `IsCutOnce = true` inside the clip |
| A soft edge is wanted | A clip has none. Use a mask, as in the skill `xenoatom-drawing-effects` |
| Jagged edges | The clip is in a `SharpEdges` scope |
| A blur ends at a hard edge | The clip cuts the blur. Make it larger |

A rectangular clip costs almost nothing. Put one around each layer, blur or blend mode, because it limits their size.
