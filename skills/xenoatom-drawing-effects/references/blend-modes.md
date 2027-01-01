# Blend modes

A mode belongs to a layer, not to a paint:

```csharp
recorder.DrawImage(photo, card);
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
{
    recorder.FillRect(card, Colors.Gold);
}
```

The source is the layer. The destination is what was drawn before **in the same enclosing layer**. The `Background` of the options does not count. If nothing is there, `Multiply` shows the source unchanged.

| For | Mode |
| :--- | :--- |
| Darken: marker pens, shadows, ink | `Multiply` |
| Lighten: light, flares | `Screen`, or `Plus` for a sum |
| More contrast | `Overlay`, `SoftLight`, `HardLight` |
| Color a gray photo | `Color` |
| Compare two images | `Difference` |
| Keep the destination where the source is: a mask | `DestinationIn` |
| Erase the destination where the source is | `DestinationOut` |
| Draw only on what is there | `SourceAtop` |
| Draw below what is there | `DestinationOver` |

All modes of CSS, SVG and Porter-Duff are there: also `Darken`, `Lighten`, `ColorDodge`, `ColorBurn`, `Exclusion`, `Hue`, `Saturation`, `Luminosity`, `Xor`, `Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationAtop`.

## Modes that clear more than you drew

`Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationIn` and `DestinationAtop` also change pixels beside the source. Without a limit they empty the whole picture:

```csharp
using (recorder.Clip(card))
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Source }))
{
    recorder.FillEllipse(circle, Colors.Teal.WithAlpha(0.5)); // replaces everything in the card
}
```

`DestinationOut` changes only what the source covers. Take it for an eraser brush:

```csharp
using (recorder.Layer(1)) // the strokes and their eraser
{
    recorder.Draw(picture);
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
    {
        recorder.Stroke(heart, new Stroke(20) { Cap = LineCap.Round, Join = LineJoin.Round }, Colors.Black);
    }
}
```

To erase a rectangle, `recorder.ClearRect(rect)` is enough.

## The same result as a browser or Photoshop

They mix the numbers of sRGB. Set `BlendSpace = BlendSpace.EncodedSrgb` in the `RenderOptions`. A layer mixes with what is below it in the space of its **surroundings**, so setting it on the layer with the mode is not enough: put it on a layer around both.

There is no mode `Modulate`. For opaque colors `Multiply` is the same.
