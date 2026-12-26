# Effects: shadows, blur and colors

- **A rectangle has a [shadow by a formula](#shadows-of-rectangles)**, which is fast.
- **A [layer](layers.md) has options that change its finished picture**: first its [`Blur`](#blur), then its [`ColorMatrix`](#other-colors), and then its [`TintColor`](#shadows-of-any-shape).
- **A [backdrop](#frosted-glass) changes what is below it**, as frosted glass does.

![A card with a shadow, a blurred heart, frosted glass over two circles and a line, a star with a shadow, and two icons beside the same ones with weak colors](img/effects.png)

## Shadows of rectangles

`DrawShadow` draws the shadow of a rectangle, with or without round corners, as `box-shadow` of CSS does. The rectangle itself is drawn after it:

```csharp
var card = new RoundedRectF64(new RectF64(20, 20, 220, 120), 8);
recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25), Offset = new SizeF64(0, 4), Blur = 16 });
recorder.FillRoundedRect(card, Colors.White);
```

- **`Blur`** is twice the standard deviation of a normal distribution, as in CSS. The color fades from about this length inside of the edge to this length outside. With 0, the shadow has a sharp edge.
- **`Spread`** makes the shadow larger than the shape, or smaller with a negative number.
- **`IsInner`** lets the shadow fall into the shape, as `inset` of CSS. Draw it after the shape: `recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3), Offset = new SizeF64(0, 1), Blur = 4, IsInner = true })`.
- **A shape can have several shadows.** Interfaces often use a wide and light one with a narrow one, which looks more like a real light.
- **A matrix changes the whole shadow**, with its blur and its offset. In a picture that is drawn twice as large, the shadow is twice as soft.
- **The shadow is also there where the shape hides it.** A card that is transparent needs a [`ClipOut`](drawing.md#clips) around its shadow.

A shadow needs no layer and no texture. Each pixel gets its color from a formula, which takes the same time for a large blur and for a small one. The middle of a shadow that is much larger than its blur has one color, and is as fast as a rectangle.

**How exact it is:** a pixel differs from the real blur by less than one step of 255, except for a few beside long and thin corners, where it can be one and a half. A shadow ends at 3 standard deviations, which is 1.5 times its `Blur`, where 0.2 % of it is left. As a gradient, a shadow has a fine pattern on targets with 8 and 10 bits, so that it shows [no bands](paints.md#no-bands).

**What draws nothing:** a shadow with a length that is infinite or `NaN`, one with a transparent color, and the shadow of an empty rectangle. With a negative `Spread` that leaves nothing of the shape, there is no shadow. If a positive one leaves nothing of the hole into which an inner shadow falls, the shadow is everywhere in the shape.

## Blur

```csharp
using (recorder.Clip(new RectF64(0, 0, 400, 300)))
using (recorder.Layer(new LayerOptions { Blur = 16 }))
{
    recorder.Draw(picture);
}
```

- **The length is the one of a shadow**: twice the standard deviation. An edge fades from about this length inside of it to this length outside. The filter `blur(8px)` of CSS names the standard deviation, so it is a `Blur` of 16.
- **The layer becomes larger** than its content, by 1.75 times the length. A clip around it cuts what is blurred, as here. A clip in it is blurred with the content.
- **A matrix changes the blur with the picture.** In a picture that is drawn twice as large, it is twice as soft. If a matrix scales a picture and turns it, or skews it, the light spreads as far as it should to the sides and up and down, but not along a slanted direction of its own.
- **How exact it is:** a pixel differs from the real blur by less than about one step of 255. On targets with 8 and 10 bits, a blurred layer has the fine pattern of a gradient, so that it shows [no bands](paints.md#no-bands).

A large blur hardly takes longer than a small one: the renderer blurs a smaller copy of the layer, and makes it large again. [Drawing with the GPU](vulkan.md#layers) says what a blur costs.

## Frosted glass

`DrawBackdrop` changes what was drawn until now in a rectangle, with or without round corners, as `backdrop-filter` of CSS does. The color of the glass is drawn after it:

```csharp
recorder.DrawBackdrop(card, new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8) });
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6));
```

- **`Blur` and `ColorMatrix`** are the ones of a layer, in this order.
- **It sees what this picture has drawn, or the layer around it.** What was in the target before the picture is not a part of it. A program that wants glass over a 3D scene draws the scene as a `TextureImage`.
- **At the edge of the target, or where a clip cuts the layer around it, the last pixels are repeated**, because nothing is known behind them. A clip around the backdrop alone is no such edge: the blur sees what is beside it.
- **For another shape**, put the backdrop in a [clip](drawing.md#clips) with a path.
- **Where nothing is below it**, it draws nothing.
- **Two on top of each other** both work: the second one sees the first one. [They cost more](vulkan.md#layers) than two beside each other.

**What changes nothing:** a backdrop without a blur and without a matrix, one with a number that is infinite or `NaN`, and one with an empty rectangle.

## Shadows of any shape

With `TintColor`, all pixels of the finished layer have one color. Only their alpha stays, and multiplies the one of the color. With a blur, this is the shadow of a text, a path or a picture with a transparent ground:

```csharp
using (recorder.Layer(new LayerOptions { Blur = 6, TintColor = Colors.Black.WithAlpha(0.5) }))
{
    recorder.Draw(picture, Matrix3x2F64.CreateTranslation(0, 3));
}
recorder.Draw(picture);
```

For a rectangle, with or without round corners, take `DrawShadow`: it gives the same shadow without a layer.

## Other colors

A `ColorMatrix` gives each pixel new numbers: each one is a sum of the old red, green and blue, with a factor for each, and a constant. This draws a picture that is disabled, in weak colors:

```csharp
using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0.2), Opacity = 0.6 }))
{
    recorder.Draw(picture);
}
```

- **There are matrices for common cases:** `CreateSaturation`, `CreateBrightness`, and `LuminanceToAlpha` for a [mask](layers.md#masks). Any other one is created from its four rows.
- **The last row, `AlphaFactor`, multiplies the alpha**, and does not replace it as in CSS, SVG and Skia. So a pixel without a color stays empty, and the layer has no ground of its own around its content.
- **The numbers are the ones that the frame mixes**, not multiplied by their alpha: linear light, or the numbers of sRGB with `BlendSpace.EncodedSrgb`. A matrix for the functions of CSS is made for the numbers of sRGB, and one from a filter of SVG for linear light, unless the file says otherwise. On a target without floats, the result is limited to 0 to 1.

**What draws nothing:** a layer with a blur or a matrix that has a number which is infinite or `NaN`, and one whose `TintColor` is transparent. A blur of more than about a million pixels leaves nothing that can be seen.
