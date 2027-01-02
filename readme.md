# XenoAtom.Drawing [![ci](https://github.com/XenoAtom/XenoAtom.Drawing/actions/workflows/ci.yml/badge.svg)](https://github.com/XenoAtom/XenoAtom.Drawing/actions/workflows/ci.yml) [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.svg)](https://www.nuget.org/packages/XenoAtom.Drawing/)

[![The logo and the name XenoAtom.Drawing beside a wall of pictures: a fox, fish, lanterns, a penguin, a heart and more](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/banner.png)](https://xenoatom.github.io/drawing/)

XenoAtom.Drawing is a 2D vector drawing library for .NET. It draws shapes, text and images on the GPU with Vulkan or Metal, or on the processor.

**[Website](https://xenoatom.github.io/drawing/)** · [User guide](https://xenoatom.github.io/drawing/docs/) · [Gallery](https://xenoatom.github.io/drawing/gallery/) · [Benchmarks](https://xenoatom.github.io/drawing/docs/benchmarks/)

## ✨ Features

- **[Shapes](https://xenoatom.github.io/drawing/docs/drawing/)** with smooth edges: rectangles, ellipses, and any [path](https://xenoatom.github.io/drawing/docs/paths/), filled or as a stroke
- **[Gradients and patterns](https://xenoatom.github.io/drawing/docs/paints/)** without bands
- **[Text](https://xenoatom.github.io/drawing/docs/text/)** in any script, with styles, color emoji, variable fonts, carets and selections
- **[Images](https://xenoatom.github.io/drawing/docs/images/)**: PNG, JPEG, WebP, GIF, BMP and icons, animations, video frames and textures of a 3D scene
- **[SVG files](https://xenoatom.github.io/drawing/docs/svg/)** with gradients, masks, filters, markers and text, sharp at any size
- **[Layers](https://xenoatom.github.io/drawing/docs/layers/) and [effects](https://xenoatom.github.io/drawing/docs/effects/)**: blend modes, masks, shadows, adjustable blur quality and frosted glass
- **Exact colors**: they mix as light does, or as in a browser if you choose so
- **Made for interfaces**: what stays the same stays on the GPU, and a frame can [allocate nothing](https://xenoatom.github.io/drawing/docs/performance/) once the caches are warm
- **NativeAOT** and trimming without a warning

## 🖼️ Gallery

| [![The map of an invented city with a river, parks, streets and a route](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/city-map.png)](https://xenoatom.github.io/drawing/gallery/) | [![A dark dashboard with areas, a gauge, a heat map, bars and a wind rose](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/dashboard.png)](https://xenoatom.github.io/drawing/gallery/) | [![An ampersand with rings around it, and greetings in fifteen scripts](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/typography.png)](https://xenoatom.github.io/drawing/gallery/) |
| :---: | :---: | :---: |
| [![A website with a forest, a field to search, and cards with photos](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/web-page.png)](https://xenoatom.github.io/drawing/gallery/) | [![A music player with a cover of paper lanterns, and glass](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/music-player.png)](https://xenoatom.github.io/drawing/gallery/) | [![A dark code editor with colored code and a selection](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/code-editor.png)](https://xenoatom.github.io/drawing/gallery/) |
| [![A banknote made of fine lines, with a lens over its tiny letters](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/fine-lines.png)](https://xenoatom.github.io/drawing/gallery/) | [![Three phones with switches, rings and a calendar](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/interface.png)](https://xenoatom.github.io/drawing/gallery/) | [![Planets that go around a sun](https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/img/gallery/animation.png)](https://xenoatom.github.io/drawing/gallery/) |

Each picture is a page of [`samples/Gallery`](https://github.com/XenoAtom/XenoAtom.Drawing/tree/main/samples/Gallery). Turn the pages in a window, or write them as PNG files:

```sh
dotnet run --project samples/Gallery -c Release -- window
dotnet run --project samples/Gallery -c Release -- png --output pages --cpu
```

The window uses [Metal](https://xenoatom.github.io/drawing/docs/metal/) on a Mac with Apple silicon and macOS 26, and Vulkan 1.3 on other systems. For older Macs, the package includes [MoltenVK](https://xenoatom.github.io/drawing/docs/vulkan/#vulkan-on-macos), so you need no Vulkan SDK.

## 📦 Packages

| Package | Version | What it does |
| :--- | :--- | :--- |
| `XenoAtom.Drawing` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.svg)](https://www.nuget.org/packages/XenoAtom.Drawing/) | Records shapes and images, draws them on the processor, and [sends them to another process](https://xenoatom.github.io/drawing/docs/reading/#send-a-picture-to-another-process) |
| `XenoAtom.Drawing.Vulkan` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.Vulkan.svg)](https://www.nuget.org/packages/XenoAtom.Drawing.Vulkan/) | Draws on the GPU, into a window or a texture |
| `XenoAtom.Drawing.Metal` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.Metal.svg)](https://www.nuget.org/packages/XenoAtom.Drawing.Metal/) | The same with Metal, on a Mac with Apple silicon and macOS 26 |
| `XenoAtom.Drawing.Text` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.Text.svg)](https://www.nuget.org/packages/XenoAtom.Drawing.Text/) | Finds fonts, and lays out text with HarfBuzz |
| `XenoAtom.Drawing.Text.Words` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.Text.Words.svg)](https://www.nuget.org/packages/XenoAtom.Drawing.Text.Words/) | Finds the words of Thai, Lao, Khmer and Burmese |
| `XenoAtom.Drawing.Svg` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.Svg.svg)](https://www.nuget.org/packages/XenoAtom.Drawing.Svg/) | Reads SVG files into pictures |
| `XenoAtom.Drawing.Primitives` | [![NuGet](https://img.shields.io/nuget/v/XenoAtom.Drawing.Primitives.svg)](https://www.nuget.org/packages/XenoAtom.Drawing.Primitives/) | Points, colors and paths. It comes with the others |

They need .NET 11. Use the same version for all of them. [Systems and versions](https://xenoatom.github.io/drawing/docs/getting-started/#systems) says what is tested.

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

[Getting started](https://xenoatom.github.io/drawing/docs/getting-started/) shows how to draw without a GPU, or into a window. If you know another library, read [From Skia or System.Drawing](https://xenoatom.github.io/drawing/docs/migration/).

The packages also bring [skills for coding agents](https://xenoatom.github.io/drawing/docs/agents/).

## 🛠️ Contributing

The [development guide](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/readme.md) explains how the library works inside, and how to build and test it.

## 🪪 License

This software is released under the [BSD-2-Clause license](https://opensource.org/licenses/BSD-2-Clause).

## 🤗 Author

Alexandre Mutel aka [xoofx](https://xoofx.github.io).
