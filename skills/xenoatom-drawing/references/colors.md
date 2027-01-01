# Colors

`Color` holds linear light in `float`, with a straight alpha. `ColorRgba8` holds four sRGB bytes, for storage. It converts to `Color` implicitly, and back with a cast, which clamps.

```csharp
Color named = Colors.Teal;
Color parsed = Color.Parse("#336699");               // also #rgb, #rrggbbaa
Color bytes = Color.FromSrgb(0x33, 0x66, 0x99);
Color tool = Color.FromEncodedSrgb(0.2, 0.4, 0.6);   // 0 to 1, as in a design tool
Color glass = Colors.White.WithAlpha(0.6);
Color fromHue = Color.FromHsl(210, 0.5, 0.4);        // degrees, 0 to 1, 0 to 1
ColorRgba8 stored = (ColorRgba8)parsed;
```

- `R`, `G` and `B` of a `Color` are **linear**. Half of them is `#bcbcbc`, not `#808080`. For the usual numbers call `ToEncodedSrgb()`.
- `FromLinear(0.5, 0.5, 0.5)` is that light gray. Use it only for values that are linear already.
- Also: `FromOklch`, `FromOklab`, `FromDisplayP3`, `FromRec2020`.

## Mix

```csharp
Color light = Color.Lerp(Colors.Red, Colors.Blue, 0.5);                        // as light
Color even = Color.Lerp(Colors.Red, Colors.Blue, 0.5, ColorSpace.Oklab);       // steps that look even
Color web = Color.Lerp(Colors.Red, Colors.Blue, 0.5, ColorSpace.EncodedSrgb);  // as most UI code
Color hover = Color.Lerp(Colors.Teal, Colors.White, 0.2);
```

Shades of one color: change the lightness in Oklch.

```csharp
var (lightness, chroma, hue) = Colors.Teal.ToOklch();
Color darker = Color.FromOklch(lightness * 0.8, chroma, hue).FitTo(ColorSpace.EncodedSrgb);
```

`FitTo` weakens a color until it fits the space and keeps its hue. A cast to bytes cuts each channel instead and shifts the hue.

A palette for series of a chart: fixed lightness and chroma, steps of the hue.

```csharp
static Color GetSeriesColor(int index)
    => Color.FromOklch(0.68, 0.15, 30 + index * 137.5).FitTo(ColorSpace.EncodedSrgb);
```

## As CSS

`ColorComponents` holds numbers in any of the twelve spaces, and `null` for `none`:

```csharp
// color-mix(in oklch, oklch(0.6 0 120) 25%, oklch(0.7 0.2 none))
Color mix = ColorComponents
    .Lerp(new(ColorSpace.Oklch, 0.6, 0, 120), new(ColorSpace.Oklch, 0.7, 0.2, null), 0.75, ColorSpace.Oklch, HueDirection.Shorter)
    .ToColor();
```

## Many at once

`Color.FromSrgb(span8, span)` and `Color.ToSrgb(span, span8)` convert without allocations. `MemoryMarshal.Cast<byte, ColorRgba8>` reads the bytes of an image as colors.
