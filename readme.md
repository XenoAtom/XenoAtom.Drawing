# XenoAtom.Drawing [![ci](https://github.com/XenoAtom/XenoAtom.Drawing/actions/workflows/ci.yml/badge.svg)](https://github.com/XenoAtom/XenoAtom.Drawing/actions/workflows/ci.yml)

<img align="right" width="256px" height="256px" src="https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/img/XenoAtom.Drawing.png">

XenoAtom.Drawing is a 2D vector drawing stack for .NET: primitives, paths, text and images, drawn with Vulkan through [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics).

> [!NOTE]
> This project is in development. There is no package yet.

## 📐 Requirements

XenoAtom.Drawing targets `net11.0`. The renderer needs a driver for Vulkan 1.3 or later. macOS has none, so [install one there](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/vulkan.md#what-it-needs).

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
recorder.DrawShadow(card, new Shadow { Color = Colors.MidnightBlue.WithAlpha(0.35f), Offset = new SizeF64(0, 12), Blur = 40 });
recorder.FillRoundedRect(card, new LinearGradient(bounds.TopLeft, bounds.BottomRight, Color.Parse("#5b5fef"), Color.Parse("#12b5b0")));

var wave = new PathBuilder()
    .MoveTo(new(112, 238))
    .CubicTo(new(200, 158), new(280, 318), new(368, 238))
    .CubicTo(new(410, 200), new(450, 200), new(528, 238))
    .Build();
recorder.Stroke(wave, new Stroke(6) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.5f));
recorder.FillEllipse(new RectF64(356, 226, 380, 250), Colors.White);

if (!FontCollection.System.TryGetFont("sans-serif", 48, new FontStyle(FontWeight.Bold), out var font))
{
    throw new InvalidOperationException("This computer has no fonts. FontFace.Load takes a file.");
}
using var text = new TextLayoutBuilder();
text.Append("Hello, Drawing!\n", new TextStyle(font, Colors.White));
text.Append("Shapes, a gradient, a shadow and text", new TextStyle(font.WithSize(22), Colors.White.WithAlpha(0.8f)));
text.Build(new TextLayoutOptions { LineHeight = 42 }).Draw(recorder, new PointF64(112, 100));

// Create a device, and a texture with two pixels for each unit
const int Scale = 2;
var size = new Size32(640 * Scale, 360 * Scale);
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);
var description = TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
using var texture = device.CreateTexture(description);
using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));
using var staging = device.CreateTexture(description with { Usage = TextureUsage.Staging });

// Draw the picture, copy the texture to memory that the CPU can read, and wait for the GPU
using var commands = device.CreateCommandBuffer();
commands.Begin();
renderer.Render(commands, framebuffer, recorder, new RenderOptions { Background = Color.Parse("#eef2f8"), Transform = Matrix3x2F64.CreateScale(Scale) });
commands.CopyTexture(texture, staging);
commands.End();
device.Submit(commands).Wait();

// Save the pixels
var pixels = device.Map<byte>(staging, MapMode.Read);
var bitmap = new Bitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels.Span, stride: (int)pixels.MappedResource.RowPitch);
device.Unmap(staging);
bitmap.Save("hello.png");
```

## 📖 Documentation

See the [documentation](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/readme.md).

## 🪪 License

This software is released under the [BSD-2-Clause license](https://opensource.org/licenses/BSD-2-Clause).

## 🤗 Author

Alexandre Mutel aka [xoofx](https://xoofx.github.io).
