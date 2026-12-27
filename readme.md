# XenoAtom.Drawing [![ci](https://github.com/XenoAtom/XenoAtom.Drawing/actions/workflows/ci.yml/badge.svg)](https://github.com/XenoAtom/XenoAtom.Drawing/actions/workflows/ci.yml)

<img align="right" width="256px" height="256px" src="https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/img/XenoAtom.Drawing.png">

XenoAtom.Drawing is a 2D vector drawing library for .NET. It draws shapes, text and images on the GPU with Vulkan, or without a GPU on the processor.

> [!NOTE]
> This project is in development. There is no package yet.

[![A lake in the mountains at night, with the moon, northern lights, a tent, and the words XenoAtom.Drawing](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/poster.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md)

## ✨ Features

- **[Shapes](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/drawing.md)** with smooth edges: rectangles, ellipses, lines and any [path](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/paths.md), filled or as a stroke with joins, caps and dashes
- **[Gradients and patterns](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/paints.md)**: linear, radial and sweep gradients without bands, and images that repeat
- **[Text](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/text.md)** in any script: paragraphs with styles, emoji in color, variable fonts, carets and selections
- **[Images](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/images.md)**: PNG, JPEG, WebP, GIF, BMP and icons, with color profiles and animations, other formats with a codec of your own, the frames of a video, and textures of a 3D scene
- **[Surfaces](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/surfaces.md)** keep pixels between recordings, with a live view and snapshots
- **[Layers](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/layers.md) and [effects](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/effects.md)**: opacity, blend modes, masks, shadows, blur and frosted glass
- **Accurate colors**: transparent colors are mixed in linear light, or as a browser does it if you choose so
- **Made for interfaces**: what stays the same stays on the GPU, a frame can draw only what has changed, and later frames allocate nothing
- **NativeAOT** and trimming without a warning

## 🖼️ Gallery

| [![The map of an invented city with a river, parks, streets and a route](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/city-map.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#a-map) | [![A dark dashboard with areas, a gauge, a heat map, bars and a wind rose](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/dashboard.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#a-dashboard) | [![An ampersand with rings around it, and greetings in fifteen scripts](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/typography.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#a-poster-of-letters) |
| :---: | :---: | :---: |
| [![A website with a forest, a field to search, and cards with photos](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/web-page.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#a-website) | [![A music player with a cover of paper lanterns, and glass](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/music-player.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#a-music-player) | [![A dark code editor with colored code and a selection](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/code-editor.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#a-code-editor) |
| [![A banknote made of fine lines, with a lens over its tiny letters](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/fine-lines.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#fine-lines) | [![Three phones with switches, rings and a calendar](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/interface.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#an-interface) | [![Planets that go around a sun](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/doc/img/gallery/animation.png)](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md#an-animation) |

These pictures, and one for each feature, are in the [gallery](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/gallery.md). Each one is a page of [`samples/Gallery`](https://github.com/XenoAtom/XenoAtom.Drawing/tree/main/samples/Gallery). Run it from the root of the repository on Windows, macOS or Linux (X11 or Wayland). The window needs Vulkan 1.3. On macOS, [install a driver first](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/vulkan.md#what-it-needs).

```sh
dotnet run --project samples/Gallery -c Release -- window
dotnet run --project samples/Gallery -c Release -- png --output pages
```

In the window, use Left and Right or Page Up and Page Down to turn the pages, C to change the color mode and Escape to close it. The title shows which page is loading, then its color format. The second command writes PNG files without opening a window. Add `--cpu` to draw them without Vulkan.

## 📦 Packages

| Package | What it does | Needs |
| :--- | :--- | :--- |
| `XenoAtom.Drawing` | Records shapes and images, and draws them without a GPU | .NET 11 |
| `XenoAtom.Drawing.Text` | Finds fonts, and makes lines of a text | `XenoAtom.Drawing` or `XenoAtom.Drawing.Vulkan` to draw them. HarfBuzz comes with it |
| `XenoAtom.Drawing.Text.Words` | Finds the words of Thai, Lao, Khmer and Burmese, which have no spaces between them | `XenoAtom.Drawing.Text` comes with it |
| `XenoAtom.Drawing.Processes` | [Sends pictures between processes](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/processes.md) of the same build | `XenoAtom.Drawing` comes with it |
| `XenoAtom.Drawing.Vulkan` | Draws on the GPU, into a window or a texture | A driver for Vulkan 1.3 or later. macOS has none: [install one there](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/vulkan.md#what-it-needs) |
| `XenoAtom.Drawing.Primitives` | Points, colors and paths. It comes with the others | |

## 🚀 Quick start

[`samples/HelloDrawing`](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/HelloDrawing/Program.cs) draws this picture on the GPU, and writes it to a PNG file:

<img alt="A card with a gradient, a shadow, a wave and the text Hello, Drawing!" width="640" src="https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/img/hello-drawing.png">

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

// Record a picture of 640 x 360 units. What comes later is drawn over what came before.
var recorder = new PictureRecorder();
var bounds = new RectF64(left: 80, top: 70, right: 560, bottom: 290);
var card = new RoundedRectF64(bounds, radius: 24);
recorder.DrawShadow(card, new Shadow { Color = Colors.MidnightBlue.WithAlpha(0.35), Offset = new SizeF64(0, 12), Blur = 40 });
recorder.FillRoundedRect(card, new LinearGradient(bounds.TopLeft, bounds.BottomRight, Color.Parse("#5b5fef"), Color.Parse("#12b5b0")));

var wave = new PathBuilder()
    .MoveTo(new(112, 238))
    .CubicTo(new(200, 158), new(280, 318), new(368, 238))
    .CubicTo(new(410, 200), new(450, 200), new(528, 238))
    .Build();
recorder.Stroke(wave, new Stroke(6) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.5));
recorder.FillEllipse(new RectF64(356, 226, 380, 250), Colors.White);

var font = FontCollection.System.GetFont("sans-serif", 48, new FontStyle(FontWeight.Bold));
TextLayout.Create("Hello, Drawing!", new TextStyle(font, Colors.White)).Draw(recorder, new PointF64(112, 92));
TextLayout.Create("Shapes, a gradient, a shadow and text", new TextStyle(font.WithSize(22), Colors.White.WithAlpha(0.8))).Draw(recorder, new PointF64(112, 150));

// Draw it with the GPU, with two pixels for each unit
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);
var options = new RenderOptions { Background = Color.Parse("#eef2f8"), Transform = Matrix3x2F64.CreateScale(2) };
renderer.RenderToBitmap(recorder, new(1280, 720), options).Save("hello.png");
```

**Without a GPU**, leave out the last two `using` directives, the manager, the device and the renderer, and end with `recorder.ToBitmap(new(1280, 720), options).Save("hello.png")`. **For a window**, see [Drawing with the GPU](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/vulkan.md#into-a-window).

## 📖 Documentation

Start with [Drawing](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/drawing.md) to go from the first shape to a picture. [Reading a picture](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/reading.md) shows how to get the shapes back. The [documentation](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/readme.md) says what to read next, and what to look up later. For those who come from another library, there are pages for [Skia](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/skia.md) and [System.Drawing](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/system-drawing.md).

## 🪪 License

This software is released under the [BSD-2-Clause license](https://opensource.org/licenses/BSD-2-Clause).

## 🤗 Author

Alexandre Mutel aka [xoofx](https://xoofx.github.io).
