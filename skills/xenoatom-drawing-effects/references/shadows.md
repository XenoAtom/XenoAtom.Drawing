# Shadows

## Of a box

```csharp
var button = new RoundedRectF64(card, 8);
recorder.DrawShadow(button, new Shadow { Color = Colors.Black.WithAlpha(0.12), Offset = new(0, 8), Blur = 24 }); // wide and light
recorder.DrawShadow(button, new Shadow { Color = Colors.Black.WithAlpha(0.20), Offset = new(0, 1), Blur = 3 });  // narrow
recorder.FillRoundedRect(button, Colors.White);
```

| `Shadow` | |
| :--- | :--- |
| `Color` | **Set it.** The default is transparent |
| `Offset` | A `SizeF64` |
| `Blur` | The same number as in `box-shadow` of CSS |
| `Spread` | Larger than the shape, or smaller with a negative number |
| `IsInner` | Falls into the shape. Draw it **after** the shape |

```csharp
// A pressed field
recorder.FillRect(field, Colors.White);
recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3), Offset = new(0, 1), Blur = 4, IsInner = true });
```

The cost hardly depends on the blur. Use it for each card, button and menu. A circle is a rounded rectangle whose radius is half of its side.

The shadow also lies below the shape. If the shape is transparent, keep it out:

```csharp
var pane = new RoundedRectF64(card, 12);
using (recorder.ClipOut(pane))
{
    recorder.DrawShadow(pane, new Shadow { Color = Colors.Black.WithAlpha(0.3), Blur = 20 });
}
recorder.FillRoundedRect(pane, Colors.White.WithAlpha(0.5));
```

## Of any shape, text or picture

```csharp
private static readonly DropShadowFilter s_shadow = new(offset: new SizeF64(0, 3), blur: 6, Colors.Black.WithAlpha(0.5));

void DrawWithShadow()
{
    using (recorder.Layer(new LayerOptions { Filter = s_shadow }))
    {
        recorder.Fill(heart, Colors.Crimson);
        layout.Draw(recorder, card.TopLeft);
    }
}
```

The blur is again twice the standard deviation: `drop-shadow(0 2px 3px)` of CSS has a blur of 6 here. Shapes in one layer share one shadow. Each in its own layer casts a shadow on the others.

## Glow

- **Outer:** a `DropShadowFilter` without an offset and with a bright color. Chain two of different sizes for neon.
- **Around a box:** `DrawShadow` with `Spread`, without an offset.
- **Inner:** `IsInner` with a bright color.

```csharp
var small = new DropShadowFilter(SizeF64.Zero, 6, Colors.Cyan);
var neon = new DropShadowFilter(SizeF64.Zero, 30, Colors.DeepSkyBlue) { Input = small }; // keep it
using (recorder.Layer(new LayerOptions { Filter = neon }))
{
    recorder.Stroke(heart, new Stroke(3), Colors.White);
}
```
