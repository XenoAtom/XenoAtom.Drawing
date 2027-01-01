# Sharp and calm text

By default, small upright text is fitted: the heights of x and H go to whole pixels, and widths stay exact. So lines break at the same place at every scale.

| You see | Do |
| :--- | :--- |
| Letters that jump while scrolling | Round the offset to whole pixels of the screen |
| Letters that tremble while they zoom or move slowly | `GlyphOptions.IsExact`, or a layer with a matrix |
| Soft text from a `PictureImage`, a `Plane` or an image | Draw the `Picture` itself, or give the image more pixels |
| Text thinner or bolder than in another program | `BlendSpace = BlendSpace.EncodedSrgb`, or `TextWeightCorrection` |
| Gray instead of colored edges on an LCD screen | `SubpixelOrder = SubpixelOrder.Rgb`. Not in layers, and only over opaque pixels |

## Scroll

```csharp
double top = Math.Round((40 - scroll) * scaleOfTheScreen) / scaleOfTheScreen;
layout.Draw(recorder, new PointF64(20, top));
```

Move the whole page by one rounded offset. Do not round each line by itself, otherwise the distances between them change.

## Options of a frame

```csharp
var crisp = new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(scaleOfTheScreen), // never scale a finished bitmap
    SubpixelOrder = SubpixelOrder.Rgb,
};
```

- Draw at the scale of the screen with `Transform`. Text in a bitmap that is enlarged afterwards is soft.
- `IsSmallTextFitted = false` keeps the exact shape of small letters, for a preview of a printed page.
- `TextWeightCorrection` counts in linear light. 1 balances dark on light and light on dark, 0 switches it off.

## Text that moves by fractions

Runs of a layout can be drawn with options:

```csharp
foreach (TextRun run in layout.Runs)
{
    if (run.Glyphs is { } glyphs)
    {
        recorder.DrawGlyphs(glyphs, run.Style.Color, new GlyphOptions { IsExact = true }, Matrix3x2F64.CreateTranslation(20, 40 + amount));
    }
}
```

`IsExact` gives each letter its exact place, without fitting. `IsGray` forces gray edges. This loop draws no underlines: they are in `layout.Decorations`.

## Speed

A renderer keeps images of small upright letters and shares them between all texts. Turned or very large text is drawn from its outlines. A `TextLayout` that you keep is the fastest.
