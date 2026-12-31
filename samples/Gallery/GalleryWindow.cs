using System.Diagnostics;
using System.Runtime.ExceptionServices;
using SDL3;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>A window with the pages. The arrow keys change the page, C cycles the color mode, and Escape closes it.</summary>
internal static class GalleryWindow
{
    /// <summary>Shows the pages until the window is closed.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="colorMode">The first color mode.</param>
    /// <param name="usesVulkan">Whether to use Vulkan where Metal is the default.</param>
    public static void Run((string Name, Func<Page> Create)[] pages, WindowColorMode colorMode, bool usesVulkan)
    {
        nint window = 0;
        nint view = 0;
        nint progressCursor = 0;
        SDL.SetMainReady();
        try
        {
            Check(SDL.Init(SDL.InitFlags.Video));
            var flags = SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity;
            if (OperatingSystem.IsMacOS())
            {
                flags |= SDL.WindowFlags.Metal;
            }
            window = SDL.CreateWindow("XenoAtom.Drawing", (int)Page.Width, (int)Page.Height, flags);
            Check(window != 0);
            progressCursor = SDL.CreateSystemCursor(SDL.SystemCursor.Progress);
            ShowLoading(window, progressCursor, pages[0].Name);

            if (MetalPresenter.IsSupported && !usesVulkan)
            {
                GalleryVideo.IsForMetal = true;
                using var metal = new MetalPresenter(GetMetalLayer(window, out view), colorMode);
                RunLoop(window, progressCursor, metal, pages, colorMode);
                return;
            }
            var source = GetSource(window, out view);
            using var manager = GraphicsManager.Create();
            using var device = manager.GetBestAdapter().CreateDevice();
            using var presenter = new PagePresenter(device, source, colorMode);
            RunLoop(window, progressCursor, presenter, pages, colorMode);
        }
        finally
        {
            // The swapchain and device must end before the layer and the window.
            if (progressCursor != 0) SDL.DestroyCursor(progressCursor);
            if (view != 0) SDL.MetalDestroyView(view);
            if (window != 0) SDL.DestroyWindow(window);
            SDL.Quit();
        }
    }

    private static SwapchainSource GetSource(nint window, out nint view)
    {
        view = 0;
        if (OperatingSystem.IsMacOS())
        {
            return SwapchainSource.CreateMetalLayer(GetMetalLayer(window, out view));
        }

        var properties = SDL.GetWindowProperties(window);
        Check(properties != 0);
        return SDL.GetCurrentVideoDriver() switch
        {
            "windows" => SwapchainSource.CreateWin32(Pointer(SDL.Props.WindowWin32HWNDPointer), Pointer(SDL.Props.WindowWin32InstancePointer)),
            "x11" => SwapchainSource.CreateXlib(Pointer(SDL.Props.WindowX11DisplayPointer), (nint)SDL.GetNumberProperty(properties, SDL.Props.WindowX11WindowNumber, 0)),
            "wayland" => SwapchainSource.CreateWayland(Pointer(SDL.Props.WindowWaylandDisplayPointer), Pointer(SDL.Props.WindowWaylandSurfacePointer)),
            var driver => throw new NotSupportedException($"No swapchain for SDL video driver '{driver}'."),
        };

        nint Pointer(string name) => SDL.GetPointerProperty(properties, name, 0);
    }

    private static nint GetMetalLayer(nint window, out nint view)
    {
        view = SDL.MetalCreateView(window);
        Check(view != 0);
        var layer = SDL.MetalGetLayer(view);
        Check(layer != 0);
        return layer;
    }

    private static void ShowLoading(nint window, nint progressCursor, string name)
    {
        Check(SDL.SetWindowTitle(window, $"XenoAtom.Drawing: Loading {name}…"));
        if (progressCursor != 0) SDL.SetCursor(progressCursor);
        SDL.PumpEvents(); // Give the system a chance to show both before we prepare the page.
    }

    private static void RunLoop(nint window, nint progressCursor, IPagePresenter presenter, (string Name, Func<Page> Create)[] pages, WindowColorMode colorMode)
    {
        var index = 0;
        var page = pages[index].Create();
        var clock = Stopwatch.StartNew();
        var status = PageStatus.Changed;
        string? titleFormat = null;
        var loading = true;
        var exposed = false;
        var changeFormat = false;
        var isDrawing = false;
        ExceptionDispatchInfo? watchError = null;
        SDL.EventFilter watch = Watch;
        try
        {
            Check(SDL.AddEventWatch(watch, 0));
            var running = true;
            while (running)
            {
                // A still page sleeps until the next event.
                if (!NeedsFrame())
                {
                    Check(SDL.WaitEvent(out var first));
                    running = Handle(first);
                }
                while (running && SDL.PollEvent(out var e))
                {
                    running = Handle(e);
                }
                watchError?.Throw();
                if (running && NeedsFrame()) Draw();
            }
        }
        finally
        {
            SDL.RemoveEventWatch(watch, 0);
            page.Dispose();
        }

        bool NeedsFrame() => status == PageStatus.Changed || (status == PageStatus.Shown && page.IsAnimated);

        bool Handle(in SDL.Event e)
        {
            switch ((SDL.EventType)e.Type)
            {
                case SDL.EventType.Quit or SDL.EventType.WindowCloseRequested:
                    return false;
                case SDL.EventType.KeyDown:
                    switch (e.Key.Key)
                    {
                        case SDL.Keycode.Escape:
                            return false;
                        case SDL.Keycode.Right or SDL.Keycode.Pagedown:
                            Open(index + 1);
                            break;
                        case SDL.Keycode.Left or SDL.Keycode.Pageup:
                            Open(index + pages.Length - 1);
                            break;
                        case SDL.Keycode.C:
                            colorMode = (WindowColorMode)(((int)colorMode + 1) % 4);
                            changeFormat = true;
                            break;
                        default:
                            return true;
                    }
                    break;
                case SDL.EventType.WindowDisplayChanged or SDL.EventType.WindowHDRStateChanged:
                    changeFormat = true;
                    break;
                case SDL.EventType.WindowExposed or SDL.EventType.WindowShown or SDL.EventType.WindowRestored:
                case SDL.EventType.WindowPixelSizeChanged or SDL.EventType.WindowDisplayScaleChanged:
                    exposed |= e.Window.Type == SDL.EventType.WindowExposed;
                    presenter.Invalidate();
                    break;
                default:
                    return true;
            }
            status = PageStatus.Changed;
            return true;
        }

        void Open(int next)
        {
            index = next % pages.Length;
            loading = true;
            ShowLoading(window, progressCursor, pages[index].Name);
            page.Dispose();
            page = pages[index].Create();
            clock.Restart();
        }

        void UpdateTitle()
        {
            titleFormat = presenter.ActiveFormat;
            Check(SDL.SetWindowTitle(window, $"XenoAtom.Drawing: {pages[index].Name} [{titleFormat ?? colorMode.ToString()}]"));
        }

        // Windows and macOS stop the loop while an edge is dragged. SDL sends these exposes inside the drag.
        bool Watch(nint data, ref SDL.Event e)
        {
            if (e.Window.Type == SDL.EventType.WindowExposed && e.Window.Data1 == 1 &&
                SDL.IsMainThread() && !loading && !isDrawing && watchError is null)
            {
                try
                {
                    Draw();
                }
                catch (Exception error)
                {
                    watchError = ExceptionDispatchInfo.Capture(error); // Never throw through SDL.
                }
            }
            return true;
        }

        void Draw()
        {
            // Wayland can ask for one new frame after a resize even when another window covers this one.
            var flags = SDL.GetWindowFlags(window);
            var covered = (flags & SDL.WindowFlags.Occluded) != 0 && !exposed;
            exposed = false;
            if (covered || (flags & (SDL.WindowFlags.Hidden | SDL.WindowFlags.Minimized)) != 0)
            {
                status = PageStatus.Hidden;
                return;
            }

            // The driver can send another event while it shows the frame.
            isDrawing = true;
            if (changeFormat)
            {
                presenter.SetColorMode(colorMode);
                changeFormat = false;
            }
            Check(SDL.GetWindowSizeInPixels(window, out var width, out var height));
            status = presenter.Show(page, clock.Elapsed.TotalSeconds, (uint)width, (uint)height);
            if (status == PageStatus.Shown && (loading || titleFormat != presenter.ActiveFormat))
            {
                if (loading && progressCursor != 0) SDL.SetCursor(SDL.GetDefaultCursor());
                loading = false;
                UpdateTitle();
            }
            isDrawing = false;
        }
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException(SDL.GetError());
    }
}
