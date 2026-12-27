# Effects: shadows, blur and colors

![A card with a shadow, a blurred heart, frosted glass over two circles and a line, a star with a shadow, and two icons beside the same ones with weak colors](img/effects.png)

| For | Use |
| :--- | :--- |
| [The shadow of a rectangle](#shadows-of-rectangles), also with round corners | `DrawShadow`. It is fast |
| [The shadow of any other shape](#shadows-of-any-shape) | A [layer](layers.md) with a `DropShadowFilter` |
| [A blurred picture](#blur) | A layer with `Blur` |
| [Frosted glass](#frosted-glass) | `DrawBackdrop`, or a layer with a `BackdropFilter` if [something changes the glass and what is on it together](#glass-in-a-layer) |
| [Other colors](#other-colors), such as gray for what is disabled | A layer with a `ColorMatrix` |
| [Several of them in an order](#several-steps), as `filter` of CSS | A layer with a `Filter` |
| [Steps that mix pictures](#more-than-one-picture), as the filters of SVG | The same, with steps that read others |

## Shadows of rectangles

`DrawShadow` draws the shadow of a rectangle, as `box-shadow` of CSS does. The rectangle itself is drawn after it:

```csharp
var card = new RoundedRectF64(new RectF64(20, 20, 220, 120), 8);
recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.25), Offset = new SizeF64(0, 4), Blur = 16 });
recorder.FillRoundedRect(card, Colors.White);
```

![Cards, a menu, a label, a field, a button, sliders and a dial, each with another shadow](img/gallery/shadows.png)

- **Set a `Color`.** The default is transparent, so nothing is drawn.
- **`Blur`** is the one of CSS: the color fades from about this length inside of the edge to this length outside. With 0, the shadow has a sharp edge.
- **`Spread`** makes the shadow larger than the shape, or smaller with a negative number. Sharp corners stay sharp, and round ones grow with it, small ones by less.
- **`IsInner`** lets the shadow fall into the shape, as `inset` of CSS. Draw it after the shape: `recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.3), Offset = new SizeF64(0, 1), Blur = 4, IsInner = true })`.
- **A shape can have several shadows.** Interfaces often use a wide and light one with a narrow one, which looks more like a real light.
- **A matrix changes the whole shadow**, with its blur and its offset.
- **The shadow is also there where the shape hides it.** A card that is transparent needs a [`ClipOut`](drawing.md#clips) around its shadow.

A large blur takes no longer than a small one. A shadow ends at 1.5 times its `Blur`, where 0.2 % of it is left. This is the space that a clip around it needs.

## Blur

```csharp
using (recorder.Clip(new RectF64(0, 0, 400, 300)))
using (recorder.Layer(new LayerOptions { Blur = 16 }))
{
    recorder.Draw(picture);
}
```

- **The length is the one of a shadow**, twice the standard deviation. `blur(8px)` of CSS and `stdDeviation` of SVG name the standard deviation, so for them, take twice the number.
- **The layer becomes larger** than its content, by 1.75 times the length. A clip around it cuts what is blurred, as here. A clip in it is blurred with the content.
- **A matrix around the picture changes the blur too.** In a picture that is drawn twice as large, it is twice as soft. If the matrix stretches the picture and turns it, the blur spreads along the turned directions. One that is more than six times as long as wide can get a little wider than it should.
- A large blur hardly takes longer than a small one.

## Frosted glass

`DrawBackdrop` changes what was drawn until now in a rectangle, with or without round corners, as `backdrop-filter` of CSS does. The color of the glass is drawn after it:

```csharp
recorder.DrawBackdrop(card, new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8) });
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6));
```

![Panes of glass over balloons: blurred, with stronger colors, dark, gray, in the shape of a bubble, and one over another](img/gallery/backdrops.png)

- **It sees what this picture has drawn, or the layer around it.** Only with [`ContinuesTarget`](rendering.md#drawing-over-old-pixels) does a backdrop outside of a layer also see the old target pixels. For glass over a 3D scene, draw the scene as a [`TextureImage`](vulkan.md#textures-of-the-application).
- **For another shape**, put the backdrop in a [clip](drawing.md#clips) with a path.
- **At the edge of the target, or where a clip cuts the layer around it, the last pixels are repeated.** A clip around the backdrop alone is no such edge: the blur sees what is beside it.
- **Two on top of each other** both work: the second one sees the first one. This costs more than two beside each other.

### Glass in a layer

`DrawBackdrop` changes the picture at once. So a dialog that fades in would have its glass from the first frame on, and only what is on it would fade. With a `BackdropFilter`, the glass is the first thing in a layer, and the opacity of this layer is the one of both. In CSS, this is `backdrop-filter: blur(20px) saturate(180%); opacity: 0.5`:

```csharp
var blur = new BlurFilter(40) { BlendSpace = BlendSpace.EncodedSrgb, Edges = ImageTile.Mirror };
var glass = new ColorMatrixFilter(ColorMatrix.CreateSaturation(1.8)) { Input = blur, BlendSpace = BlendSpace.EncodedSrgb };
using (recorder.Layer(new LayerOptions { BackdropFilter = glass, BackdropArea = card, Opacity = 0.5 }))
{
    recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6));
    recorder.Draw(picture);
}
```

- **Everything that changes the layer changes the glass too**, and only once: the opacity, a [blend mode](layers.md#blend-modes), a [mask](layers.md#masks) in the layer, a clip around it, and its own `Filter` or `Blur`.
- **Its steps are the ones of a [`Filter`](#several-steps)**, with numbers that can move. Here, `LayerFilter.Source` is what lies below the layer.
- **The steps only see what is below the `BackdropArea`**, and nothing beside it. `Edges` says what a blur reads there: `ImageTile.Mirror` is what browsers do. Without it, the glass fades at its edge. `DrawBackdrop` does see what is beside its rectangle.
- **A backdrop in this layer only sees the layer**, as in any other one that is not [open](#glass-in-an-open-layer).
- **An opaque shape with the border of the glass hides it completely** if the layer [has `IsSeamless`](layers.md#shapes-that-share-an-edge). Otherwise a little of the glass can be seen around the shape, where the border cuts a pixel.
- **Without another option, there is no layer.** Then it costs as much as a `DrawBackdrop` with the same steps.

### Glass in an open layer

A backdrop sees nothing below the layer around it. In a browser, `isolation: isolate` and round corners with `overflow: hidden` make a group too, but a `backdrop-filter` in it still sees the page. With `IsOpenToBackdrops`, a layer does the same:

```csharp
using (recorder.Clip(new RoundedRectF64(new RectF64(0, 0, 400, 300), 12)))
using (recorder.Layer(new LayerOptions { IsCutOnce = true, IsOpenToBackdrops = true }))
{
    recorder.Draw(picture);
    recorder.DrawBackdrop(card, new Backdrop { Blur = 40 }); // Sees the picture, and around it what is below the layer
}
```

- **It counts for a `DrawBackdrop` and for a `BackdropFilter`** in the layer. If the layer around it is open too, the backdrop also sees what is below that one.
- **It has no effect with an opacity below 1, another blend mode, a filter or a `BackdropFilter` of the same layer.** In a browser, these end what a backdrop sees too.
- **[Blend modes](layers.md#blend-modes) in the layer still only see the layer.**
- **The glass is a part of the layer**, which is drawn over what is below it. Where that is transparent, it can also be seen through the glass.

## Shadows of any shape

A `DropShadowFilter` puts the shadow of a layer below its picture, as `drop-shadow` of CSS does: the shadow of a path, of a text, or of a picture with a transparent ground. The layer is drawn only once:

```csharp
var shadow = new DropShadowFilter(offset: new SizeF64(0, 3), blur: 6, Colors.Black.WithAlpha(0.5));
using (recorder.Layer(new LayerOptions { Filter = shadow }))
{
    recorder.Draw(picture);
}
```

- **Its `blur` is the one of `Shadow`**, twice the standard deviation. The third number of `drop-shadow()` in CSS is the standard deviation, so take twice as much. The one of `box-shadow` is already the same.
- **For the shadow without the picture**, use the short form: a layer with a `Blur` and a `TintColor`, which gives one color to all pixels and keeps their alpha.

## Other colors

A `ColorMatrix` gives each pixel new numbers: each one is a sum of the old red, green, blue and alpha, with a factor for each, and a constant. This draws a picture that is disabled, in weak colors:

```csharp
using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0.2), Opacity = 0.6 }))
{
    recorder.Draw(picture);
}
```

![A city with more and more blur, balloons with four matrices, a neon sign, drops that flow together, the shadow of a text, and pale icons](img/gallery/effects.png)

- **There are matrices for common cases:** `CreateSaturation`, where 0 gives gray, 1 changes nothing and 2 gives strong colors, `CreateBrightness`, `CreateContrast`, `CreateGrayscale`, `CreateHueRotationDegrees`, `CreateInversion`, `CreateSepia` and `CreateOpacity`. They are the functions of `filter` in CSS, with the same numbers.
- **Two matrices change what the alpha is:** `LuminanceToAlpha` replaces it by the brightness, and `AlphaOnly` keeps it and makes all colors black. A [mask by brightness](layers.md#masks) needs no matrix.
- **Any other one is created from 20 numbers**, in the order of SVG, CSS and Skia: a row for each of red, green, blue and alpha, with its constant at the end. A constant of 1 is the whole light or the whole alpha, and not 255. All numbers can be negative or larger than 1.
- **A constant for the alpha fills what is empty:** a pixel without a color has four zeros, and gets the constants. So put a clip around such a layer. Without one, it covers everything.
- **The numbers are the ones that the frame mixes**, not multiplied by their alpha: linear light, or the numbers of sRGB with `BlendSpace.EncodedSrgb`. A matrix from CSS is made for the numbers of sRGB, and one from a filter of SVG for linear light, unless the file says otherwise.

## Several steps

The `Blur`, `ColorMatrix` and `TintColor` of a layer always come in this order. For another order, or more steps, create a filter for each one, and give it the one before as its `Input`. The last one is the `Filter` of the layer. In CSS, this is `filter: grayscale(1) blur(4px) drop-shadow(2px 2px 3px teal)`:

```csharp
var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { BlendSpace = BlendSpace.EncodedSrgb };
var blur = new BlurFilter(8) { Input = gray, BlendSpace = BlendSpace.EncodedSrgb };
var filter = new DropShadowFilter(new SizeF64(2, 2), 6, Colors.Teal) { Input = blur, BlendSpace = BlendSpace.EncodedSrgb };
using (recorder.Layer(new LayerOptions { Filter = filter }))
{
    recorder.Draw(picture);
}
```

- **Without an `Input`, a step reads what the layer has drawn.** This is `LayerFilter.Source`. As the filter of a layer, it changes nothing.
- **`BlendSpace` says which numbers a step mixes.** CSS needs `BlendSpace.EncodedSrgb`, and SVG `BlendSpace.Linear`, if the file has no `color-interpolation-filters`. By default, they are the ones of the frame. The steps of a filter can differ, and what is drawn below the layer does not matter.
- **Keep the filter.** It never changes, so many layers, frames and threads can use the same one, and then nothing is allocated for it.
- **Steps that only change colors cost little.** The ones that follow each other are drawn together. Each blur needs a few passes of its own.
- **A step that calculates new colors cuts them to 0 to 1**, as in CSS and SVG: a matrix, a curve, an `ArithmeticFilter`, and a `BlendFilter` with `BlendMode.Plus` or one after it. The other steps keep the colors that they get, so a photo with more colors than sRGB does not become duller below a blur or above a shadow.
- **A filter has at most 256 steps**, which read at most 1,024 others together. One more throws an exception.

### More than one picture

A step can read any other one, and some read two or more. So `in`, `in2` and `result` of a filter in SVG become variables. This draws a golden glow behind all that the layer shows:

```csharp
var soft = new BlurFilter(6);
var gold = new BlendFilter(BlendMode.SourceIn, below: soft) { Input = new FloodFilter(Colors.Gold) };
var glow = new MergeFilter(gold, LayerFilter.Source); // The lowest picture comes first
```

| In SVG | Step |
| :--- | :--- |
| `feGaussianBlur`, `feDropShadow` | `BlurFilter` and `DropShadowFilter`, with twice the `stdDeviation` |
| `feColorMatrix` | `ColorMatrixFilter` |
| `feComponentTransfer` | `ColorCurveFilter`, with a `ColorCurve` for each of red, green, blue and alpha |
| `feOffset` | `OffsetFilter` |
| `feFlood` | `FloodFilter` |
| `feMerge` | `MergeFilter` |
| `feBlend`, and `feComposite` with `over`, `in`, `out`, `atop`, `xor` or `lighter` | `BlendFilter`, where `in2` is `Below` |
| `feComposite` with `arithmetic` | `ArithmeticFilter` |
| `feMorphology` | `MorphologyFilter`, with `IsDilation` for `dilate` |
| `feConvolveMatrix` | `ConvolutionFilter`, with the same order of the factors |
| `feTile` | `TileFilter`, which repeats the `Region` of its input |
| `feImage` | `PictureFilter`, whose `Picture` has the image or the element where it belongs |
| `feDisplacementMap` | `DisplacementFilter`, where `in2` is the map |
| `feTurbulence` | `NoiseFilter`, with the same numbers for the same seed |
| `feDiffuseLighting` and `feSpecularLighting` | `DiffuseLightFilter` and `SpecularLightFilter`, with a `LightSource` |
| `x`, `y`, `width` and `height` of a step | Its `Region` |
| The region of the filter | A `CropFilter`, which the steps read in the place of `LayerFilter.Source`, and the same `Region` for the last one |

- **A `Region` leaves nothing beside a rectangle.** It has whole pixels, all that the rectangle touches. If the layer is turned, its steps are drawn straight, and turned at the end. Only in a `BackdropFilter`, and in the `Filter` of a layer that also has one, a turned region becomes the smallest straight rectangle around it.
- **A `FloodFilter` without a region fills everything**, up to the clip around the layer. So do a curve and a matrix that give a color to what is empty.
- **A step that several others read is drawn once.**
- **The values of a `ColorCurve` cannot move.** For a line that does, use a `ColorMatrixFilter`: its [numbers](#numbers-that-move) can.

### Surfaces, waves and outlines

Some steps read the pixels around each pixel, or make a picture of their own. This prints a card on rough paper: a noise is the height of its surface, and a light from the upper left shows it.

```csharp
var noise = new NoiseFilter(new SizeF64(0.04, 0.04)) { OctaveCount = 5, IsFractal = true };
var light = LightSource.CreateDistant(azimuthDegrees: 225, elevationDegrees: 60);
var paper = new DiffuseLightFilter(light) { Input = noise, Color = Colors.Bisque, SurfaceScale = 2 };
var print = new BlendFilter(BlendMode.Multiply, below: LayerFilter.Source) { Input = paper };
var card = new BlendFilter(BlendMode.DestinationIn, below: print); // Only where the layer has drawn
```

- **A `PictureFilter` draws a `Picture`**: a mask, a pattern for a `TileFilter`, or the map of a `DisplacementFilter`. It is in the space of the layer, and sharp at each scale. A blend mode in it does not see the layer.
- **A `MorphologyFilter` makes a picture thinner or thicker**, for an outline around a text or a picture. Its radius has whole pixels.
- **A `ConvolutionFilter` mixes pixels with a table of factors**, to sharpen a picture or to find its edges. The table counts pixels, so the result depends on the scale. All other steps count in units of the layer.
- **A `DisplacementFilter` moves pixels** as far as the colors of another picture say. With a noise as this picture, it makes waves or rough edges.
- **A light takes the alpha of its input as the height of a surface.** Blur the alpha before for round edges.
- **A noise and a `DiffuseLightFilter` fill everything**, up to the clip around the layer. Give them a `Region`, or blend them with the layer as above.
- **These steps cost more than a color.** A convolution reads as many pixels as its table has factors. With 32 × 32 of them, a layer of 3072 × 2048 pixels takes 130 ms on an Apple M4 Pro, and only a few such layers fit in the [limits](vulkan.md#limits) of a frame. A noise calculates each octave for each pixel. For a large noise that stays, draw it once into a [bitmap](images.md).

### Numbers that move

The steps never change, but each layer can give them other numbers. Say which step gets them:

```csharp
var blur = new BlurFilter(0);
var filter = new DropShadowFilter(new SizeF64(0, 2), 6, Colors.Black) { Input = blur };

void DrawFrame(double time)
{
    using (recorder.Layer(new LayerOptions { Filter = filter }, [new FilterChange(blur, 8 * time)]))
    {
        recorder.Draw(picture);
    }
}
```

The recorder copies the numbers, so an animation allocates nothing. A `Region` can move in the same way, if the step has one. A change for a step that is not in the filter throws an exception.

## What draws nothing

- A shadow or a backdrop with a number that is infinite or `NaN`, or of an empty rectangle.
- A layer whose blur, matrix, `Filter` or `BackdropFilter` has such a number, also in a curve, and one whose `TintColor` is transparent. One wrong number in a step is enough, and nothing of the layer is drawn. A blur of more than about two million pixels is drawn as one of two million, which leaves hardly anything to see.
- A shadow with a negative `Spread` that leaves nothing of the shape. If a positive one leaves nothing of the hole of an inner shadow, the shadow is everywhere in the shape.
