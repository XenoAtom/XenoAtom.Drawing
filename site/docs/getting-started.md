---
title: Getting started
---
# Getting started

This page takes you from an empty project to a picture in a file, and then to a window.

## Choose your packages

You need .NET 11.

| Package | What it does |
| :--- | :--- |
| `XenoAtom.Drawing` | Records pictures, draws them without a GPU, and sends them to another process |
| `XenoAtom.Drawing.Vulkan` | Draws on the GPU, into a window or a texture |
| `XenoAtom.Drawing.Metal` | The same with Metal, on a Mac with Apple silicon and macOS 26 |
| `XenoAtom.Drawing.Text` | Finds fonts, and lays out text in any script |
| `XenoAtom.Drawing.Text.Words` | Finds the words of Thai, Lao, Khmer and Burmese |
| `XenoAtom.Drawing.Svg` | Reads [SVG files](svg.md) |
| `XenoAtom.Drawing.Primitives` | Points, rectangles, colors, paths and strokes. It comes with the others |

Each package brings the ones it needs. All of them work with NativeAOT and trimming. Use [the same version](#versions) for all of them.

```sh
dotnet add package XenoAtom.Drawing
```

## Draw a first picture

This program needs only `XenoAtom.Drawing`. It has no window and uses no GPU:

```csharp
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
recorder.FillRoundedRect(
    new RoundedRectF64(new RectF64(left: 20, top: 20, right: 220, bottom: 120), radius: 12),
    Colors.SteelBlue);
recorder.StrokeLine(
    new(40, 70),
    new(200, 70),
    new Stroke(4) { Cap = LineCap.Round },
    Colors.White);
recorder.FillEllipse(new RectF64(150, 50, 190, 90), Colors.Gold);

recorder
    .ToBitmap(new(240, 140), new RenderOptions { Background = Colors.White })
    .Save("card.png");
```

![A blue card with round corners, a white line, and a golden circle on it](../img/card.png)

- What you draw later covers what you drew before.
- Coordinates start at the top left: `x` goes right and `y` goes down.
- Without a `Background`, the file is transparent where nothing is drawn.

## Add text

Text needs `XenoAtom.Drawing.Text`. A `TextLayout` knows its size, so you can place things around it:

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

var recorder = new PictureRecorder();
var font = FontCollection.System.GetFont("sans-serif", 32);
var hello = TextLayout.Create("Hello, Drawing!", new TextStyle(font, Colors.White));

var bounds = RectF64.FromSize(20, 20, hello.Width + 48, hello.Height + 32);
recorder.FillRoundedRect(
    new RoundedRectF64(bounds, 16),
    new LinearGradient(bounds.TopLeft, bounds.BottomRight, Colors.SlateBlue, Colors.Teal));
hello.Draw(recorder, new PointF64(44, 36));

recorder.ToBitmap(new(400, 120)).Save("hello.png");
```

## Draw it with the GPU

Add `XenoAtom.Drawing.Vulkan`. The recording stays the same, and only the last step changes:

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

var recorder = new PictureRecorder();
recorder.FillEllipse(new RectF64(20, 20, 220, 120), Colors.Coral);

using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);
renderer
    .RenderToBitmap(recorder, new(240, 140), new RenderOptions { Background = Colors.White })
    .Save("gpu.png");
```

On Windows and Linux, a current driver has Vulkan 1.3. On macOS, the package includes [MoltenVK](vulkan.md#vulkan-on-macos). You have nothing else to install.

On a Mac with Apple silicon, you can use [Metal](metal.md) instead: add `XenoAtom.Drawing.Metal`, and create a `MetalRenderer`.

## Show it in a window

The library does not open windows. Open a window with any library, such as SDL3, and pass its native handle to a Vulkan swapchain (the image buffers that present frames). [With Vulkan](vulkan.md#draw-into-a-window) shows the whole loop, and [With Metal](metal.md#draw-into-a-window) the one for a `CAMetalLayer`.

The [sample Gallery](https://github.com/XenoAtom/XenoAtom.Drawing/tree/main/samples/Gallery) is a complete program with a window. Clone the repository and run it:

```sh
dotnet run --project samples/Gallery -c Release -- window
```

The arrow keys turn the pages, and C changes the color mode.

## Systems

| System | Without a GPU | With the GPU |
| :--- | :--- | :--- |
| Windows x64 | Tested for each change | Vulkan 1.3, tested by hand with cards of NVIDIA and AMD |
| Linux x64 and Arm64 | Tested for each change | Vulkan 1.3, tested for each change with a software driver |
| macOS 26 on Apple silicon | Tested for each change | Metal, tested for each change. Vulkan with MoltenVK, tested by hand |
| Older macOS, Intel Macs, Windows Arm64 | Not tested | Vulkan, not tested |

Android, iOS and the browser are not supported.

## Versions

- **Use the same version for all packages.** They share internal code, so each one needs exactly its own version of the others. If you mix them, NuGet warns with `NU1608` or stops with `NU1107`.
- **The public API only grows in 1.x.** What is there stays.
- **Single pixels can change** with a new version. So can the places of glyphs, when HarfBuzz or Unicode is newer. Compare pictures with a tolerance in your tests.
- **Pictures between processes** need [the same build](reading.md#send-a-picture-to-another-process) on both sides. Do not store them in files.

## Where to go next

- [Shapes and pictures](drawing.md) for everything that a recorder draws.
- [Drawing only what changed](redraw.md) for user interfaces.
- [Drawing a web page](web-engine.md) if you build a browser or an HTML view.
- [Skills for coding agents](agents.md) if an agent writes your code.
