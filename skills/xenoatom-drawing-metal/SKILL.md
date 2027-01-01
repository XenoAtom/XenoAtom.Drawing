---
name: xenoatom-drawing-metal
description: Draws XenoAtom.Drawing pictures with Metal on Apple silicon Macs with XenoAtom.Drawing.Metal (MetalRenderer). Use for a CAMetalLayer window, MTLTexture targets and images, IOSurface or CVPixelBuffer sharing, Avalonia interop on macOS, video without a copy, HDR layers, CA1416 warnings and GPU failures. For Windows, Linux, Intel Macs or one GPU code for all systems use xenoatom-drawing-vulkan.
---
# XenoAtom.Drawing with Metal

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Metal;

var recorder = new PictureRecorder();
recorder.FillEllipse(new RectF64(20, 20, 220, 120), Colors.Coral);

using var renderer = new MetalRenderer(); // the default GPU. Keep it for the whole program
renderer.RenderToBitmap(recorder, new(240, 140), new RenderOptions { Background = Colors.White }).Save("metal.png");
```

Packages: `XenoAtom.Drawing`, `XenoAtom.Drawing.Metal`. It needs **Apple silicon and macOS 26**. No driver, no shader files.

The types of Metal come from the package Pomme. In your files:

```csharp
using Pomme;                        // AutoreleasePool, ObjCRuntime
using static Pomme.Metal;           // MTLTextureProtocol, MTLPixelFormat ...
using static Pomme.QuartzCore;      // CAMetalLayer
using static Pomme.CoreGraphics;    // IOSurfaceRef, CGColorSpace...
using static Pomme.CoreVideo;       // CVBufferRef
```

Each one is a struct around a pointer: `new MTLTextureProtocol(pointer)` wraps an object of another library, and `.Handle` gives the pointer.

## One frame of a window

```csharp
using var pool = new AutoreleasePool();                       // around each frame
var drawable = layer.NextDrawable();                          // waits for the display
if (drawable.Handle != 0)
{
    var commands = renderer.CommandQueue.CommandBuffer();     // from the queue of the renderer
    renderer.Render(commands, drawable.Texture(), recorder, options);
    commands.PresentDrawable(drawable.AsMTLDrawableProtocol);
    commands.Commit();
}
```

## What goes wrong most often

- Basics, from the skill `xenoatom-drawing`: `new RectF64(left, top, right, bottom)`, or `RectF64.FromSize(left, top, width, height)`. `FillRect`, `FillRoundedRect`, `FillEllipse`, `Fill(path, …)`, `StrokeLine`. The matrix is the last argument.
- **No `AutoreleasePool`:** drawables are not given back, and `NextDrawable` blocks for a second.
- **A command buffer of another queue.** Use `renderer.CommandQueue`, or create the renderer with your queue.
- **An open encoder.** Call `EndEncoding` before `Render`. Do not call `enqueue` before it.
- **The size of the layer** is in pixels of the screen: `SetDrawableSize`. The scale goes into `RenderOptions.Transform`.
- **Draw the whole window in each frame.** Use a `RedrawHistory` only to skip frames.
- A failed frame throws nothing: look at `FailureCount`.
- An `await` inside of a pool is wrong: the pool belongs to one thread.
- Warnings `CA1416`: see [references/requirements.md](references/requirements.md).

## You want to

| To | Read |
| :--- | :--- |
| A complete window with SDL3 | [references/example-window.md](references/example-window.md) |
| Requirements, CA1416, Metal and Vulkan in one program | [references/requirements.md](references/requirements.md) |
| A `CAMetalLayer`: size, pace, redraw | [references/window.md](references/window.md) |
| Formats, blend spaces, wide gamut, HDR | [references/formats.md](references/formats.md) |
| Draw into a texture, or show one in a picture | [references/textures.md](references/textures.md) |
| Share pixels with another library or process | [references/iosurface.md](references/iosurface.md) |
| Show pictures in Avalonia | [references/avalonia.md](references/avalonia.md) |
| Camera, video and screen capture | [references/video.md](references/video.md) |
| Start without a stutter, handle failures | [references/failures.md](references/failures.md) |

Redrawing and GPU times: the skill `xenoatom-drawing-performance`.

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/metal.md`.
