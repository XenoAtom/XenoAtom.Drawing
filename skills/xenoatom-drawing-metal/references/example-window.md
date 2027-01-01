# Example: a window with SDL3

A complete program. It sleeps while nothing changes, and wakes when the GPU could not complete a frame. Packages: `XenoAtom.Drawing`, `XenoAtom.Drawing.Metal`, `SDL3-CS`, `SDL3-CS.MacOS`.

```csharp
using System.Runtime.Versioning;
using Pomme;
using SDL3;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Metal;
using static Pomme.Metal;
using static Pomme.QuartzCore;

[assembly: SupportedOSPlatform("macos26.0")]

Check(SDL.Init(SDL.InitFlags.Video));
nint window = SDL.CreateWindow("Drawing", 800, 500,
    SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity | SDL.WindowFlags.Metal);
Check(window != 0);
nint view = SDL.MetalCreateView(window);
Check(view != 0);

using (var renderer = new MetalRenderer())
{
    var layer = new CAMetalLayer(SDL.MetalGetLayer(view));
    layer.SetDevice(renderer.Device);
    layer.SetPixelFormat(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB);

    var recorder = new PictureRecorder();
    var history = new RedrawHistory();
    var mouse = new PointF64(400, 250);
    var size = Size32.Zero;
    int failures = 0;
    using var wakeUp = new MTLCommandBufferHandler(static commands => // on a thread of Metal
    {
        if (commands.Status() == MTLCommandBufferStatus.MTLCommandBufferStatusError)
        {
            var e = new SDL.Event { Type = (uint)SDL.EventType.User };
            SDL.PushEvent(ref e);
        }
    });
    var needsFrame = true;
    var isRunning = true;
    while (isRunning)
    {
        if (!needsFrame)
        {
            Check(SDL.WaitEvent(out SDL.Event first)); // sleeps
            Handle(first);
        }
        while (SDL.PollEvent(out SDL.Event e))
        {
            Handle(e);
        }
        if (isRunning && needsFrame)
        {
            needsFrame = !ShowFrame();
        }
    }

    void Handle(in SDL.Event e)
    {
        switch ((SDL.EventType)e.Type)
        {
            case SDL.EventType.Quit:
                isRunning = false;
                break;
            case SDL.EventType.User:
                needsFrame = true;
                break;
            case SDL.EventType.MouseMotion:
                mouse = new PointF64(e.Motion.X, e.Motion.Y);
                needsFrame = true;
                break;
            case SDL.EventType.WindowExposed or SDL.EventType.WindowRestored or SDL.EventType.WindowPixelSizeChanged:
                history.Invalidate();
                needsFrame = true;
                break;
        }
    }

    bool ShowFrame() // false: try again
    {
        SDL.GetWindowSizeInPixels(window, out int width, out int height);
        if (width == 0 || height == 0 || (SDL.GetWindowFlags(window) & SDL.WindowFlags.Minimized) != 0)
        {
            return true;
        }
        if (size != new Size32(width, height))
        {
            size = new Size32(width, height);
            layer.SetDrawableSize(new() { width = width, height = height });
            history.Invalidate();
        }
        if (failures != renderer.FailureCount)
        {
            failures = renderer.FailureCount; // the GPU could not complete a frame
            history.Invalidate();
        }

        recorder.Clear();
        DrawWindow(recorder, mouse);
        var options = new RenderOptions
        {
            Background = Color.Parse("#f4f5f7"),
            Transform = Matrix3x2F64.CreateScale(SDL.GetWindowPixelDensity(window)),
        };
        history.Update(recorder, options);
        if (!history.HasChanges(size))
        {
            return true;
        }

        using var pool = new AutoreleasePool();
        var drawable = layer.NextDrawable(); // waits for the display
        if (drawable.Handle == 0)
        {
            return false;
        }
        var commands = renderer.CommandQueue.CommandBuffer();
        RenderResult result = renderer.Render(commands, drawable.Texture(), recorder, options with { History = history });
        commands.AddCompletedHandler(wakeUp);
        commands.PresentDrawable(drawable.AsMTLDrawableProtocol);
        commands.Commit();
        history.EndFrame(result);
        return true;
    }
}
SDL.MetalDestroyView(view);
SDL.DestroyWindow(window);
SDL.Quit();

static void DrawWindow(PictureRecorder recorder, PointF64 mouse)
{
    var card = new RectF64(40, 40, 400, 240);
    var shape = new RoundedRectF64(card, 16);
    recorder.DrawShadow(shape, new Shadow { Offset = new(0, 6), Blur = 24, Color = Colors.Black.WithAlpha(0.2) });
    recorder.FillRoundedRect(shape, Colors.White);
    recorder.FillEllipse(RectF64.FromSize(mouse.X - 12, mouse.Y - 12, 24, 24), Colors.DodgerBlue);
}

static void Check(bool success)
{
    if (!success)
    {
        throw new InvalidOperationException(SDL.GetError());
    }
}
```

For an animation keep `needsFrame` true while it runs. `NextDrawable` sets the pace.
