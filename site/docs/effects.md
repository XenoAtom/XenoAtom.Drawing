---
title: Shadows and filters
---
# Shadows and filters

Shadows, blur, frosted glass and color changes, as CSS and SVG have them.

![A city with more and more blur, balloons with four matrices, a neon sign, drops that flow together, the shadow of a text, and pale icons](../img/gallery/effects.png)

| For | Use |
| :--- | :--- |
| The shadow of a card or a button | [`DrawShadow`](#shadows). It is the fastest |
| The shadow of a path, a text or a picture | A layer with a [`DropShadowFilter`](#shadows-of-any-shape) |
| A picture out of focus | A layer with a [`Blur`](#blur) |
| Frosted glass | [`DrawBackdrop`](#frosted-glass) |
| Gray, brighter or tinted pictures | A layer with a [`ColorMatrix`](#colors) |
| Several of them in a row | A layer with a [`Filter`](#several-steps) |

## Shadows

`DrawShadow` draws the shadow alone. Draw the shape after it:

```csharp
var card = new RoundedRectF64(new RectF64(20, 20, 220, 120), 8);
recorder.DrawShadow(
    card,
    new Shadow
    {
        Color = Colors.Black.WithAlpha(0.25),
        Offset = new SizeF64(0, 4),
        Blur = 16,
    });
recorder.FillRoundedRect(card, Colors.White);
```

![Cards, a menu, a label, a field, a button, sliders and a dial, each with another shadow](../img/gallery/shadows.png)

| `Shadow` | What it does |
| :--- | :--- |
| `Color` | The default is transparent, so always set one |
| `Offset` | Moves the shadow |
| `Blur` | How soft it is. The same number as in `box-shadow` of CSS |
| `Spread` | Makes it larger than the shape, or smaller with a negative number |
| `IsInner` | Lets it fall into the shape. Draw it after the shape |

- **Use two shadows for a natural look:** a wide and light one, and a narrow one.
- **A large blur costs hardly more than a small one.**
- **The shadow also lies below the shape.** If the shape is transparent, put a [`ClipOut`](drawing.md#clips) around the shadow.

### Shadows of any shape

A `DropShadowFilter` takes the shadow from what a layer has drawn:

```csharp
var shadow = new DropShadowFilter(
    offset: new SizeF64(0, 3),
    blur: 6,
    Colors.Black.WithAlpha(0.5));
using (recorder.Layer(new LayerOptions { Filter = shadow }))
{
    recorder.Draw(picture);
}
```

## Blur

```csharp
using (recorder.Clip(new RectF64(0, 0, 400, 300)))
using (recorder.Layer(new LayerOptions { Blur = 16 }))
{
    recorder.Draw(picture);
}
```

- **For `blur(8px)` of CSS, use 16.** CSS and SVG name the standard deviation here. This library always names the visible length, which is twice as much.
- **A blur is wider than its content.** The clip around the layer cuts it.
- **It grows with the matrix.** In a picture that is drawn twice as large, it is twice as soft.
- **For faster large blurs, use `BlurQuality.Fast`.** Set `RenderOptions.BlurQuality` for a whole frame, or `LayerOptions.BlurQuality`, `Backdrop.BlurQuality`, `BlurFilter.Quality` and `DropShadowFilter.Quality` for one effect. Fast mode halves and enlarges with cheaper filters; `BlurQuality.Exact` is the default.

## Frosted glass

`DrawBackdrop` filters what is already drawn behind a rectangle. Draw the glass tint after it:

```csharp
recorder.DrawBackdrop(
    card,
    new Backdrop
    {
        Blur = 40,
        ColorMatrix = ColorMatrix.CreateSaturation(1.8),
    });
recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6));
```

![Panes of glass over balloons: blurred, with stronger colors, dark, gray, in the shape of a bubble, and one over another](../img/gallery/backdrops.png)

- **It sees what was drawn before in the same layer.** It sees nothing below that layer, unless the layer sets `IsOpenToBackdrops`.
- **For another shape,** put it in a [clip](drawing.md#clips) with a path.
- **For glass over a 3D scene,** draw the scene as a [texture](vulkan.md) in the same picture.

### Glass that fades

A dialog that fades in must fade together with its glass. Make the glass a part of the layer, with a `BackdropFilter`:

```csharp
var blur = new BlurFilter(40) { Edges = ImageTile.Mirror };
var glass = new ColorMatrixFilter(ColorMatrix.CreateSaturation(1.8)) { Input = blur };
using (recorder.Layer(new LayerOptions
    {
        BackdropFilter = glass,
        BackdropArea = card,
        Opacity = 0.5,
    }))
{
    recorder.FillRoundedRect(card, Colors.White.WithAlpha(0.6));
    recorder.Draw(picture);
}
```

The opacity, a mask and a blend mode of the layer now also count for the glass. `ImageTile.Mirror` keeps the blur strong up to the edge, as browsers do.

## Colors

A `ColorMatrix` transforms each pixel's color. This makes a picture look disabled:

```csharp
using (recorder.Layer(new LayerOptions
    {
        ColorMatrix = ColorMatrix.CreateSaturation(0.2),
        Opacity = 0.6,
    }))
{
    recorder.Draw(picture);
}
```

- **The functions of CSS are there:** `CreateSaturation`, `CreateBrightness`, `CreateContrast`, `CreateGrayscale`, `CreateHueRotationDegrees`, `CreateInversion`, `CreateSepia` and `CreateOpacity`.
- **For a custom matrix,** pass 20 numbers in SVG order. The offset column uses 1 for full intensity, not 255.
- **For one color,** use `TintColor`. Only the alpha of the content stays.

## Several steps

A filter is a chain of steps. Each step reads from its `Input`, starting from the layer's pixels. Pass the last step to the layer. This reproduces `grayscale(1) blur(4px) drop-shadow(2px 2px 3px teal)`:

```csharp
var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1))
{
    BlendSpace = BlendSpace.EncodedSrgb,
};
var blur = new BlurFilter(8)
{
    Input = gray,
    BlendSpace = BlendSpace.EncodedSrgb,
};
var filter = new DropShadowFilter(new SizeF64(2, 2), 6, Colors.Teal)
{
    Input = blur,
    BlendSpace = BlendSpace.EncodedSrgb,
};
using (recorder.Layer(new LayerOptions { Filter = filter }))
{
    recorder.Draw(picture);
}
```

- **Keep the filter and use it again.** It never changes, and all threads can share it.
- **`BlendSpace` chooses the color space a step blends in.** CSS filters need `EncodedSrgb`, and most SVG filters need `Linear`. Without it, a step blends like the frame.
- **Color steps are cheap.** Those that follow each other run as one. Each blur has a cost of its own.

### Mix two pictures

Some steps read more than one other step. This puts a golden glow behind the content:

```csharp
var soft = new BlurFilter(6);
var gold = new BlendFilter(BlendMode.SourceIn, below: soft)
{
    Input = new FloodFilter(Colors.Gold),
};
var glow = new MergeFilter(gold, LayerFilter.Source); // the lowest picture comes first
```

- **`LayerFilter.Source` is what the layer has drawn.** A step without an `Input` reads it.
- **`BlendFilter` puts its `Input` on top of `below`.** Here the gold is on top, and `SourceIn` keeps it only where the blur is.

### All steps

| Step | What it does |
| :--- | :--- |
| `BlurFilter`, `DropShadowFilter` | Soft pictures and shadows |
| `ColorMatrixFilter`, `ColorCurveFilter` | New colors |
| `BlendFilter`, `MergeFilter`, `ArithmeticFilter` | Mix several pictures |
| `OffsetFilter`, `CropFilter`, `TileFilter` | Move, cut and repeat |
| `MorphologyFilter` | Thinner or thicker shapes, for outlines |
| `ConvolutionFilter` | Sharpens, or finds edges |
| `DisplacementFilter` | Moves pixels, for waves and rough edges |
| `FloodFilter`, `NoiseFilter`, `PictureFilter` | Start with a color, a noise or a `Picture` |
| `DiffuseLightFilter`, `SpecularLightFilter` | Light on a surface, whose height is the alpha |

[CSS, SVG and canvas](web-reference.md#filters) shows which step belongs to each `fe…` element.

Some steps fill everything, such as a flood, a noise or a light. Give them a `Region`, or put a clip around the layer.

### Texture from noise and light

Here a noise is the height of rough paper, and a light from the upper left shows it:

```csharp
var noise = new NoiseFilter(new SizeF64(0.04, 0.04)) { OctaveCount = 5, IsFractal = true };
var light = LightSource.CreateDistant(azimuthDegrees: 225, elevationDegrees: 60);
var paper = new DiffuseLightFilter(light)
{
    Input = noise,
    Color = Colors.Bisque,
    SurfaceScale = 2,
};
var print = new BlendFilter(BlendMode.Multiply, below: LayerFilter.Source) { Input = paper };
// Keep only where the layer has drawn
var card = new BlendFilter(BlendMode.DestinationIn, below: print);
```

![A city in purple and pink, a shore in moving water, balloons as a drawing, a fox with a white outline, golden letters, a stamp on rough paper, a word that is a meadow of flowers, and a beach that is blurred at its lower end](../img/gallery/filters.png)

`NoiseFilter` and large convolutions are expensive per pixel. If the result does not change, cache it in a [`PictureImage`](live-images.md#a-picture-as-an-image).

## Animate a filter

Filter objects never change, but a layer can override their values per frame. Pass a `FilterChange` for each step you animate:

```csharp
var blur = new BlurFilter(0);
var filter = new DropShadowFilter(new SizeF64(0, 2), 6, Colors.Black) { Input = blur };

void DrawFrame(double time)
{
    using (recorder.Layer(
        new LayerOptions { Filter = filter },
        [new FilterChange(blur, 8 * time)]))
    {
        recorder.Draw(picture);
    }
}
```

The recorder copies the numbers, so an animation needs no new filter for each frame.
