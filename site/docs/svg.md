---
title: SVG files
---
# SVG files

The package `XenoAtom.Drawing.Svg` reads an SVG file into a [picture](drawing.md#pictures). Its shapes stay sharp at any size.

```sh
dotnet add package XenoAtom.Drawing.Svg
```

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Svg;

SvgPicture logo = SvgPicture.Load("logo.svg");

var recorder = new PictureRecorder();
var place = new RectF64(20, 20, 120, 120);
recorder.Draw(logo.Picture, Matrix3x2F64.CreateFromRects(new RectF64(PointF64.Zero, logo.Size), place));
```

![A lighthouse at night, a chart, a medal, a clock, a vase with flowers, a logo in four sizes, and a bell in four colors](../img/gallery/svg.png)

- **Read a file once and keep the picture.** To draw it again allocates nothing.
- **All threads can use it.** Read files on any thread, and draw one picture on several at once.
- **There is nothing to dispose.** The garbage collector frees the picture.
- **`Size` is what the file asks for,** in pixels of CSS. The picture fills it from 0, 0, whatever the `viewBox` is.

`Load` takes a path or a stream, and `Parse` a text or bytes. Both throw `InvalidDataException` for a damaged file. `TryParse` tells you what is wrong instead:

```csharp
if (SvgPicture.TryParse(File.ReadAllBytes("logo.svg"), SvgOptions.Default, out SvgPicture? svg, out string? error))
{
    recorder.Draw(svg.Picture);
}
else
{
    Console.WriteLine(error);
}
```

A compressed file (`.svgz`) goes through a `GZipStream` first.

## Icons in your color

Many icons draw with `currentColor`. You choose what it is:

```csharp
var white = new SvgOptions { CurrentColor = Colors.White };
SvgPicture bell = SvgPicture.Load("bell.svg", white);
```

## Fonts and other files

A file has only the names of its fonts. They come from the system, so a text can look different on another computer. With fonts of your own, it looks the same everywhere:

```csharp
var ownFonts = new SvgOptions
{
    Fonts = FontCollection.FromFaces(FontFace.Load("Inter.ttf")),
};
SvgPicture chart = SvgPicture.Load("chart.svg", ownFonts);
```

Images inside the file are read. The reader never opens another file or an address. If the file links to an image, `LoadImage` gets the link and you decide:

```csharp
var withPhoto = new SvgOptions
{
    LoadImage = link => link == "photo.jpg" ? photo : null,
};
```

## What is left out

Unknown parts are left out, as in a browser, and the rest is drawn. `Omissions` lists what is missing, with its line:

```csharp
foreach (SvgOmission omission in SvgPicture.Load("map.svg").Omissions)
{
    Console.WriteLine(omission); // line 12: the element 'textPath'
}
```

| It draws | It leaves out |
| :--- | :--- |
| Shapes, paths, strokes, dashes and markers | Animations and scripts |
| Gradients, patterns, clips and masks | `foreignObject` |
| Text with `tspan`, also with effects, and fonts by name | Text on a path, vertical text, and fonts inside the file |
| Style sheets with simple selectors | Rules with `@`, such as `@media`, and selectors such as `:first-child` |
| `calc()`, `min()`, `max()`, `clamp()` and `var()` | Units of the window, such as `vw` |
| Colors such as `oklch()`, `lab()` and `color()` | `color-mix()` |
| Sizes, transforms and clip shapes in a style | Transforms in 3D |
| Filters | `BackgroundImage`, `FillPaint` and `StrokePaint` in a filter |
| `use`, `symbol`, `switch` and images | Links to other SVG files |

## Files from strangers

The defaults of `SvgOptions` limit the time and the memory that a file can take, also without options. A file above a limit throws, except that an image above `MaxImageBytes` is left out.

| Option | Default |
| :--- | :--- |
| `MaxLength` | 32 MiB of text |
| `MaxElements` | 250,000 units of work, enough for about 90,000 shapes. What a `use` repeats counts each time |
| `MaxImageBytes` | 256 MiB of pixels |

A small file can still be slow to draw, for example with many large blurs. Give its picture a limit for the work of a frame, here for a target of 800 by 600 pixels:

```csharp
SvgPicture unknown = SvgPicture.Load(upload);
recorder.Draw(unknown.Picture, maxWork: 4000L * 800 * 600);
```

## The look of a browser

A browser mixes transparent colors as sRGB numbers, and SVG files are made for that. A frame of this library mixes linear light unless you choose otherwise. Opaque shapes and gradients then look the same, but transparent parts, soft edges and glows look lighter or stronger than in a browser.

If the whole frame may mix as a browser does, set its [`BlendSpace`](rendering.md):

```csharp
Bitmap likeABrowser = recorder.ToBitmap(new Size32(640, 360), new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb });
```

If only the file should, draw it in a [layer](layers.md#the-colors-of-a-browser) with this `BlendSpace`:

```csharp
SvgPicture file = SvgPicture.Load("card.svg");
using (recorder.Layer(new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb }))
{
    recorder.Draw(file.Picture, Matrix3x2F64.CreateFromRects(new RectF64(PointF64.Zero, file.Size), card));
}
```

- **It stays sharp at any size,** as without the layer.
- **What lies below the file still mixes as the frame does.** So a shadow at the edge of a transparent file is a bit different than in a browser.
- **For a file that takes long to draw,** a [`PictureImage`](live-images.md#a-picture-as-an-image) has a `BlendSpace` too. It keeps its pixels between frames.

## Large sizes

Shapes and texts are sharp at any size. Photos in the file and fonts made of images, such as some emoji, keep the pixels that they have.

The tiles of a pattern are pixels too. They have two for each unit, which is sharp up to 200 %. If you show a file at up to 300 %, with the scale of the screen, set `PatternScale` to 3.

## Size of your program

In a program compiled with NativeAOT, the package adds about 0.6 MB if you already draw text. Without text it is about 2.6 MB, because the fonts and HarfBuzz come with it. If you never read a file, it adds nothing.
