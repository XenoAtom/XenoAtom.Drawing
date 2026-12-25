# Effects: shadows

## Shadows of rectangles

`DrawShadow` draws the shadow of a rectangle, with or without round corners, as `box-shadow` of CSS does. The rectangle itself is drawn after it:

```csharp
var card = new RoundedRectF64(new RectF64(20, 20, 220, 120), 8);
recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25f), Offset = new SizeF64(0, 4), Blur = 16 });
recorder.FillRoundedRect(card, Colors.White);
```

- **`Blur`** is twice the standard deviation of a normal distribution, as in CSS. The color fades from about this length inside of the edge to this length outside. With 0, the shadow has a sharp edge.
- **`Spread`** makes the shadow larger than the shape, or smaller with a negative number.
- **`IsInner`** lets the shadow fall into the shape, as `inset` of CSS. Draw it after the shape: `recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3f), Offset = new SizeF64(0, 1), Blur = 4, IsInner = true })`.
- **A shape can have several shadows.** Interfaces often use a wide and light one with a narrow one, which looks more like a real light.
- **A matrix changes the whole shadow**, with its blur and its offset. In a picture that is drawn twice as large, the shadow is twice as soft.
- **The shadow is also there where the shape hides it.** A card that is transparent needs a [`ClipOut`](drawing.md#clips) around its shadow.

A shadow needs no layer and no texture. Each pixel gets its color from a formula, which takes the same time for a large blur and for a small one. The middle of a shadow that is much larger than its blur has one color, and is as fast as a rectangle.

**How exact it is:** a pixel differs from the real blur by less than one step of 255, except for a few beside long and thin corners, where it can be one and a half. A shadow ends at 3 standard deviations, which is 1.5 times its `Blur`, where 0.2 % of it is left. As a gradient, a shadow has a fine pattern on targets with 8 and 10 bits, so that it shows [no bands](paints.md#no-bands).

**What draws nothing:** a shadow with a length that is infinite or `NaN`, one with a transparent color, and the shadow of an empty rectangle. With a negative `Spread` that leaves nothing of the shape, there is no shadow. If a positive one leaves nothing of the hole into which an inner shadow falls, the shadow is everywhere in the shape.
