---
title: From a picture to pixels
---
# From a picture to pixels

`RenderOptions` controls how a renderer turns a picture into pixels: background, scale, blending, text quality and color output.

```csharp
var options = new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(2),
};

picture.ToBitmap(new(1280, 720), options).Save("picture.png");
```

The size is always in pixels. Here a picture of 640 by 360 units fills the bitmap. The same options work for a recorder, for a window [with the GPU](vulkan.md) and for a bitmap [without one](cpu.md).

## Options

| `RenderOptions` | What you choose | Default |
| :--- | :--- | :--- |
| `Background` | The color below the picture | Keep the old pixels |
| `Transform` | How the picture fits the target | One pixel per unit |
| `BlendSpace` | How transparent colors mix | `Linear` |
| `IsPrecise` | Round only at the end on an 8-bit GPU target | `false` |
| `Output` | Colors for the screen | From the target format |
| `IsSmallTextFitted` | Sharpen the tops of small letters | `true` |
| `SubpixelOrder` | The order of colors in a pixel of an LCD screen | `None` |
| `TextWeightCorrection` | How much to correct the weight of letters in linear light | 1 |
| `Area` | Which pixels to [draw again](redraw.md) | All |
| `History` | Which version of each `ImageSlot` to draw | The current one |
| `ContinuesTarget` | Let blend modes and backdrops read the old pixels | `false` |

## Background

A new bitmap starts transparent. When you use a target again, you have three choices.

| To | Set |
| :--- | :--- |
| Start each frame with one color | `Background = Colors.White` |
| Start with a clear sheet | `Background = Colors.Transparent` |
| Draw over what is there | Leave `Background` unset |

By default, [blend modes](layers.md) and [backdrops](effects.md) see only what you drew in this picture. The background goes below the result.

To carry on with an earlier drawing, use `ContinuesTarget`. Now you can even erase part of it.

```csharp
var painter = new BitmapRenderer();
painter.Render(target, picture);
recorder.Clear();
recorder.ClearRect(new RectF64(25, 25, 75, 75));
painter.Render(target, recorder, new RenderOptions { ContinuesTarget = true });
```

Use the whole target and leave `Background`, `History` and `Output` unset. On the GPU you need a [texture you can read](vulkan.md#formats). A [drawing surface](surfaces.md) takes care of this for you.

## Blending

```csharp
var web = new RenderOptions { Background = Colors.White, BlendSpace = BlendSpace.EncodedSrgb };
```

In **linear light**, white at half opacity over black gives half the light of white, `#bcbcbc`. A browser usually mixes the numbers of sRGB instead. With `EncodedSrgb` you get the same darker gray, close to `#808080`.

![Pairs of colors and soft lights mixed in different spaces](../img/gallery/color-mixing.png)

If only a part of the picture should mix this way, use a [layer](layers.md#the-colors-of-a-browser) with a `BlendSpace`.

For a Display P3 canvas, you can mix the numbers of Display P3 with `EncodedDisplayP3`. Images still scale in linear light. A [gradient](paints.md) has its own `Interpolation`.

**Many low-opacity strokes** can disappear when the GPU rounds each draw to 8 bits. Set `IsPrecise = true` to blend in floating point first, at the cost of more time and memory. `BitmapRenderer` already blends in floats.

## Small text

At 12 pixels, the top of an x can fall between two rows of pixels. The renderer moves the heights of x and H toward whole pixels for upright text of 4 to 20 pixels. The widths stay the same, so the line breaks stay too.

| Text at 12 pixels | Enlarged six times |
| :--- | :--- |
| As it is by default | ![Sharp tops of the letters](../img/text-small-fitted.png) |
| `IsSmallTextFitted = false` | ![Gray tops of the letters](../img/text-small-exact.png) |
| `SubpixelOrder = SubpixelOrder.Rgb` | ![Colored sides of the letters](../img/text-small-lcd.png) |

When you animate the size or place of a line, use `GlyphOptions.IsExact` for its [glyphs](text-lines.md). Then they move smoothly.

### Text for LCD screens

For sharper text, you can use the red, green and blue parts of each pixel. Choose `Rgb` or `Bgr` to match their order on the screen. Only do this over opaque pixels, when each pixel goes to the screen at its own size and place.

Text in a layer, turned text and text larger than 64 pixels still get gray edges. So does text with `ContinuesTarget`. On the GPU, LCD text needs `GraphicsFeatures.DualSourceBlend`.

### The weight of text

In linear light, dark letters would look thin on white and white letters bold on black. `TextWeightCorrection` balances the two. You can choose any value from 0 to 1.

| Correction | Black on white and white on black |
| :--- | :--- |
| 1, the default | ![The letters have the same weight](../img/text-weight-1.png) |
| 0 | ![Thin dark letters and bold light letters](../img/text-weight-0.png) |

## Wide gamut and HDR

```csharp
var p3 = new RenderOptions
{
    Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3 },
};
var hdr = new RenderOptions
{
    Background = Colors.Black,
    Output = new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = 4 },
};
```

Match `Output` to the [format of the window](vulkan.md#wide-gamut-and-hdr). `Primaries` chooses the color gamut. `Curve` chooses how color values map to brightness on the screen.

| Curve | Target |
| :--- | :--- |
| `Srgb` | The usual 8-bit window, also for Display P3 |
| `Linear` | Floats, with 1 for normal white |
| `ScRgb` | Signed floats with sRGB primaries, as on Windows with HDR |
| `Pq` or `Hlg` | At least 10 bits per color, without sRGB conversion. Set a `Background` |

For `ScRgb` and `Pq`, ask the system for the brightness of normal white in cd/m². Set `WhiteLevel` to that value. Set `Headroom` when you know how much brighter the screen can go. Here the brightest white is four times as bright as normal white. [Photos with gain maps](images.md) adapt to it.

`ToBitmap` and `RenderToBitmap` give you sRGB. For Display P3 without a GPU, draw into a `WritableBitmap` with `BitmapFormat.Rgba8DisplayP3` and leave `Output` unset.

## When something is missing

```csharp
Bitmap bitmap = picture.ToBitmap(size, options, out RenderResult result);
if (!result.IsComplete)
{
    Console.WriteLine($"Missing parts: {result.OmittedBy}");
}
if (!result.HasFullQuality)
{
    Console.WriteLine($"Lower quality: {result.ReducedBy}");
}
```

`Render` returns this result. `RenderToBitmap` can give it to you too. Check both flags in tests and when you draw pictures you get from others.

`OmittedBy` and `ReducedBy` can each name several `RenderLimitKinds`. For example, `Nesting` means that some clips, layers or pictures were too deep inside each other. With `ImageSize` in `ReducedBy`, you can still see the image, but it can be less sharp.

## Pictures you do not trust

```csharp
long maxWork = 4000L * size.Width * size.Height;
using (recorder.Layer(new LayerOptions()))
{
    recorder.Draw(picture, maxWork, Matrix3x2F64.CreateTranslation(0, 80));
}
recorder.FillRect(new(0, 0, size.Width, 80), Colors.White); // your toolbar
```

Even a short picture can draw another picture many times. Give it a limit for each frame. One unit of work is the cost of filling one pixel with one color. Here you allow the cost of filling the window 4,000 times.

When a command costs more than what is left, the renderer skips it and the rest of that picture. `OmittedBy` then includes `RenderLimitKinds.Work`. Drawing resumes with your toolbar. The layer keeps the backdrops of the picture from reading what you drew below it.

This limit covers drawing. You still need to allow time for loading images, laying out text and recording. For a time limit on a server, you can also [cancel a frame](cpu.md#cancel-a-frame).
