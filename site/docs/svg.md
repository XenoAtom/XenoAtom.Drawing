---
title: SVG files
---
# SVG files

The package `XenoAtom.Drawing.Svg` reads an SVG file into a [picture](drawing.md#pictures), which stays sharp at any size.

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
| Text with `tspan`, and fonts by name | Text on a path, vertical text, and fonts inside the file |
| Style sheets with simple selectors | Rules with `@`, such as `@media` |
| Filters | `BackgroundImage`, `FillPaint` and `StrokePaint` in a filter |
| `use`, `symbol`, `switch` and images | Links to other SVG files |

## Files from strangers

The defaults of `SvgOptions` limit the time and the memory that a file can take, also without options. A file above a limit throws, except that an image above `MaxImageBytes` is left out.

| Option | Default |
| :--- | :--- |
| `MaxLength` | 32 MiB of text |
| `MaxElements` | 250,000. An element counts each time it is drawn, also through `use` |
| `MaxImageBytes` | 256 MiB of pixels |

A small file can still be slow to draw, for example with many large blurs. Give its picture a limit for the work of a frame, here for a target of 800 by 600 pixels:

```csharp
SvgPicture unknown = SvgPicture.Load(upload);
recorder.Draw(unknown.Picture, maxWork: 4000L * 800 * 600);
```

## Colors and large sizes

- **SVG mixes colors as a browser does.** For the same half transparent parts, set `BlendSpace.EncodedSrgb` in the [options of the frame](rendering.md). If the frame mixes linear light, a [`PictureImage`](live-images.md) can have a `BlendSpace` of its own.
- **Only the tiles of a pattern are pixels.** They have two for each unit, which is sharp up to 200 %. If you show a file at up to 300 %, with the scale of the screen, set `PatternScale` to 3.

## Size of your program

In a program compiled with NativeAOT, the package adds about 0.6 MB if you already draw text. Without text it is about 2.5 MB, because the fonts and HarfBuzz come with it. If you never read a file, it adds nothing.
