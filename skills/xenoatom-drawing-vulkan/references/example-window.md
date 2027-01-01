# Example: a window with SDL3

A complete program for Windows, Linux and macOS. It sleeps while nothing changes, and draws only what changed. Packages: `XenoAtom.Drawing`, `XenoAtom.Drawing.Vulkan`, `SDL3-CS`, and `SDL3-CS.Windows`, `SDL3-CS.Linux` or `SDL3-CS.MacOS`.

```csharp
using SDL3;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

Check(SDL.Init(SDL.InitFlags.Video));
var flags = SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity;
if (OperatingSystem.IsMacOS())
{
    flags |= SDL.WindowFlags.Metal;
}
nint window = SDL.CreateWindow("Drawing", 800, 500, flags);
Check(window != 0);
nint view = 0;
SwapchainSource source = GetSource();

using (var manager = GraphicsManager.Create())
using (var device = manager.GetBestAdapter().CreateDevice())
using (var renderer = new VulkanRenderer(device))
using (var commands = device.CreateCommandBuffer())
{
    SurfaceSwapchain? swapchain = null;
    var recorder = new PictureRecorder();
    var history = new RedrawHistory();
    var mouse = new PointF64(400, 250);
    var needsResize = false;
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
    swapchain?.Dispose();

    void Handle(in SDL.Event e)
    {
        switch ((SDL.EventType)e.Type)
        {
            case SDL.EventType.Quit:
                isRunning = false;
                break;
            case SDL.EventType.MouseMotion:
                mouse = new PointF64(e.Motion.X, e.Motion.Y);
                needsFrame = true;
                break;
            case SDL.EventType.WindowPixelSizeChanged:
                needsResize = needsFrame = true;
                break;
            case SDL.EventType.WindowExposed or SDL.EventType.WindowRestored:
                history.Invalidate(); // the window can have lost its pixels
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
        if (swapchain is null)
        {
            swapchain = device.CreateSwapchain(new SwapchainDescription(
                source, (uint)width, (uint)height, PixelFormat.R32_Float, syncToVerticalBlank: true) { ColorSrgb = true });
            history.Invalidate();
        }
        else if (needsResize || swapchain.State == SwapchainState.NeedsResize)
        {
            swapchain.Resize((uint)width, (uint)height);
            history.Invalidate();
        }
        needsResize = swapchain.State == SwapchainState.NeedsResize;
        if (needsResize)
        {
            return true; // minimized meanwhile
        }

        recorder.Clear();
        DrawWindow(recorder, mouse);
        var options = new RenderOptions
        {
            Background = Color.Parse("#f4f5f7"),
            Transform = Matrix3x2F64.CreateScale(SDL.GetWindowPixelDensity(window)),
        };
        history.Update(recorder, options);
        if (!history.HasChanges(new Size32((int)swapchain.Width, (int)swapchain.Height)))
        {
            return true;
        }

        SwapchainStatus status = swapchain.Acquire();
        needsResize = status != SwapchainStatus.Success;
        if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
        {
            var size = new Size32((int)swapchain.Width, (int)swapchain.Height);
            PixelArea area = history.GetArea(size, swapchain.ImageAge); // after Acquire
            commands.Begin();
            RenderResult result = renderer.Render(commands, swapchain.Framebuffer, recorder, options with { Area = area, History = history });
            commands.End();
            device.Submit(commands, swapchain);
            status = swapchain.Present();
            needsResize |= status != SwapchainStatus.Success;
            if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
            {
                history.EndFrame(result);
            }
        }
        if (status == SwapchainStatus.SurfaceLost)
        {
            swapchain.Dispose();
            if (swapchain.IsWindowInUse)
            {
                throw new InvalidOperationException("The window is free only without the device. Dispose the device and begin again.");
            }
            swapchain = null;
        }
        return !needsResize;
    }
}
if (view != 0)
{
    SDL.MetalDestroyView(view);
}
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

SwapchainSource GetSource()
{
    if (OperatingSystem.IsMacOS())
    {
        view = SDL.MetalCreateView(window);
        Check(view != 0);
        return SwapchainSource.CreateMetalLayer(SDL.MetalGetLayer(view));
    }
    uint properties = SDL.GetWindowProperties(window);
    nint Get(string name) => SDL.GetPointerProperty(properties, name, 0);
    return SDL.GetCurrentVideoDriver() switch
    {
        "windows" => SwapchainSource.CreateWin32(Get(SDL.Props.WindowWin32HWNDPointer), Get(SDL.Props.WindowWin32InstancePointer)),
        "x11" => SwapchainSource.CreateXlib(Get(SDL.Props.WindowX11DisplayPointer), (nint)SDL.GetNumberProperty(properties, SDL.Props.WindowX11WindowNumber, 0)),
        "wayland" => SwapchainSource.CreateWayland(Get(SDL.Props.WindowWaylandDisplayPointer), Get(SDL.Props.WindowWaylandSurfacePointer)),
        var driver => throw new NotSupportedException(driver),
    };
}

static void Check(bool success)
{
    if (!success)
    {
        throw new InvalidOperationException(SDL.GetError());
    }
}
```

For an animation keep `needsFrame` true while it runs: `Acquire` and `Present` wait for the display. Windows and macOS stop the loop while the user drags an edge; `SDL.AddEventWatch` lets you draw in between.
