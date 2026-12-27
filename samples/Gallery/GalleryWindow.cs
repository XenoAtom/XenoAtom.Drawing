using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NWindows;
using NWindows.Events;
using NWindows.Input;
using NWindows.Threading;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>A window with the pages. The arrow keys change the page, C cycles the color mode, and Escape closes it.</summary>
[SupportedOSPlatform("windows")]
internal static class GalleryWindow
{
    public static void Run((string Name, Func<Page> Create)[] pages, WindowColorMode colorMode = WindowColorMode.Srgb)
    {
        var window = Window.Create(new() { StartPosition = WindowStartPosition.CenterScreen });
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        using var presenter = new PagePresenter(device, SwapchainSource.CreateWin32(window.Handle, NativeLibrary.GetMainProgramHandle()), colorMode);

        var index = 0;
        var page = pages[0].Create();
        var clock = Stopwatch.StartNew();
        var mustDraw = true;
        var isDrawing = false;
        var isHidden = false;
        UpdateTitle();

        window.Events.Frame += (_, e) =>
        {
            if (e.ChangeKind == FrameChangeKind.Destroyed)
            {
                presenter.Dispose(); // The swapchain must end before the window
                return;
            }

            // Another size or another scale, for example. While somebody drags an edge of the window, there is no idle event
            Draw();
        };

        window.Events.Paint += (_, e) =>
        {
            // Windows wants the pixels again. Without this, NWindows fills the window with a color
            presenter.Invalidate();
            mustDraw = true;
            e.Handled = true;
        };

        window.Events.Keyboard += (_, e) =>
        {
            if (!e.IsDown)
            {
                return;
            }
            switch (e.Key)
            {
                case Key.Escape:
                    window.Close();
                    break;
                case Key.Right or Key.PageDown:
                    Open(index + 1);
                    break;
                case Key.Left or Key.PageUp:
                    Open(index + pages.Length - 1);
                    break;
                case Key.C:
                    colorMode = (WindowColorMode)(((int)colorMode + 1) % 4);
                    presenter.SetColorMode(colorMode);
                    UpdateTitle();
                    mustDraw = true;
                    break;
                default:
                    return;
            }
            e.Handled = true;
        };

        Dispatcher.Current.Events.Idle += (_, e) =>
        {
            if (NeedsFrame())
            {
                Draw();
            }

            // A page that stays the same needs no frame: sleep until the next message
            e.SkipWaitForNextMessage = NeedsFrame();
            e.Handled = true;
        };
        try
        {
            Dispatcher.Current.Run();
        }
        finally
        {
            page.Dispose();
        }

        bool NeedsFrame() => !window.IsDisposed && window.State != WindowState.Minimized && (mustDraw || (page.IsAnimated && !isHidden));

        void Open(int next)
        {
            index = next % pages.Length;
            page.Dispose();
            page = pages[index].Create();
            UpdateTitle();
            clock.Restart();
            mustDraw = true;
        }

        void UpdateTitle()
        {
            var color = presenter.ActiveFormat is { } format ? $"{format.ColorSpace} ({format.Format})" : colorMode.ToString();
            window.Title = $"XenoAtom.Drawing: {pages[index].Name} [{color}]";
        }

        void Draw()
        {
            if (window.IsDisposed)
            {
                return;
            }

            if (isDrawing)
            {
                // The driver can send a message to the window while it shows a frame, and that leads here again
                mustDraw = true;
                return;
            }

            // Dpi.LogicalToPixel does not round, and can lose a pixel
            var (size, scale) = (window.ClientSize, window.Dpi.ScaleLogicalToPixel);
            mustDraw = false;
            isDrawing = true;
            var formatBefore = presenter.ActiveFormat;
            var status = presenter.Show(page, clock.Elapsed.TotalSeconds, (uint)Math.Round(size.Width * scale.X), (uint)Math.Round(size.Height * scale.Y));
            isDrawing = false;
            if (presenter.ActiveFormat != formatBefore)
            {
                UpdateTitle();
            }
            mustDraw |= status == PageStatus.Changed;
            isHidden = status == PageStatus.Hidden;
        }
    }
}
