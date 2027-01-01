# Recipes

Keep each filter in a field. Put a `Clip` around the layer where a noise or a light fills everything.

## An outline around any content

```csharp
var thick = new MorphologyFilter(new SizeF64(3, 3)) { IsDilation = true };
var white = new BlendFilter(BlendMode.SourceIn, below: thick) { Input = new FloodFilter(Colors.White) };
var sticker = new MergeFilter(white, LayerFilter.Source);
using (recorder.Layer(new LayerOptions { Filter = sticker }))
{
    recorder.Draw(picture);
}
```

For a single path, a stroke below the fill is better and cheaper.

## Paper

Noise is the height, and a light from the upper left shows it:

```csharp
var noise = new NoiseFilter(new SizeF64(0.04, 0.04)) { OctaveCount = 5, IsFractal = true };
var paper = new DiffuseLightFilter(LightSource.CreateDistant(azimuthDegrees: 225, elevationDegrees: 60))
{
    Input = noise,
    Color = Colors.Bisque,
    SurfaceScale = 2,
};
using (recorder.Clip(card))
using (recorder.Layer(new LayerOptions { Filter = paper }))
{
    recorder.FillRect(card, Colors.White); // the filter does not read it, but the layer needs content
}
```

To print the content on it, multiply: `new BlendFilter(BlendMode.Multiply, below: LayerFilter.Source) { Input = paper }`.

## Waves and rough edges

```csharp
var ripple = new NoiseFilter(new SizeF64(0.01, 0.08)) { OctaveCount = 2 };
var water = new DisplacementFilter(ripple, scale: 12)
{
    ChannelX = ColorChannel.Red,
    ChannelY = ColorChannel.Green,
};
```

The frequency is per unit: 0.01 is one wave in about 100 units. A higher one with a small scale gives torn paper.

## Drops that flow together

Blur, then a steep alpha:

```csharp
var blurred = new BlurFilter(20);
var gooey = new ColorMatrixFilter(new ColorMatrix(
[
    1, 0, 0, 0, 0,
    0, 1, 0, 0, 0,
    0, 0, 1, 0, 0,
    0, 0, 0, 18, -7,
]))
{
    Input = blurred,
};
```

## Film grain

```csharp
var grain = new NoiseFilter(new SizeF64(0.8, 0.8)) { OctaveCount = 2, IsFractal = true, Region = card };
var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { Input = grain };
using (recorder.Clip(card))
using (recorder.Layer(new LayerOptions { Filter = gray, Opacity = 0.4, BlendMode = BlendMode.Overlay }))
{
    recorder.FillRect(card, Colors.White);
}
```

Noise is expensive for each pixel. If it does not move, keep it in a `PictureImage`. Change `Seed` for another pattern.
