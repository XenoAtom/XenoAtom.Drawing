using System.Runtime.Versioning;
using Pomme;
using XenoAtom.Graphics;
using static Pomme.ObjCRuntime;

namespace Gallery;

/// <summary>Checks that the frames of a page allocate no managed memory, on the thread that draws them.</summary>
/// <remarks>
/// The lists of the renderer grow until a page has drawn its largest frame, and it keeps shapes for some time after their last frame. The lists of
/// the device grow when the GPU is further behind than before. So the check draws rounds of frames until one of them allocates nothing.
/// </remarks>
internal static class FrameCheck
{
    // The shapes of an animation change. The renderer looks for old ones every 120 frames, and uses two dictionaries in turns
    private const int FramesOfAnimation = 240;
    private const int FramesOfPage = 60;
    private const int MaxRounds = 12;

    /// <summary>Checks the frames of a window, with a surface that nothing shows.</summary>
    /// <returns>Whether each page has a round without an allocation.</returns>
    public static bool RunWithSurface((string Name, Func<Page> Create)[] pages)
    {
        using var manager = GraphicsManager.Create();
        if (!manager.EnabledInstanceExtensions.Contains("VK_EXT_headless_surface"))
        {
            Console.Error.WriteLine("Vulkan has no VK_EXT_headless_surface on this system: `Gallery frames --texture` draws into a texture.");
            return false;
        }

        using var device = manager.GetBestAdapter().CreateDevice();
        using var presenter = new PagePresenter(device, SwapchainSource.CreateHeadless());
        return RunWithPresenter(pages, presenter);
    }

    /// <summary>Checks the frames of a window with Metal, with a layer that nothing shows.</summary>
    /// <returns>Whether each page has a round without an allocation.</returns>
    [SupportedOSPlatform("macos26.0")]
    public static bool RunWithMetal((string Name, Func<Page> Create)[] pages)
    {
        var layer = QuartzCore.CAMetalLayer.New();
        layer.SetDisplaySyncEnabled(false); // No display shows the frames, so they do not wait for one
        try
        {
            using var presenter = new MetalPresenter(layer.Handle, WindowColorMode.Srgb);
            return RunWithPresenter(pages, presenter);
        }
        finally
        {
            objc_release(new(layer.Handle));
        }
    }

    private static bool RunWithPresenter((string Name, Func<Page> Create)[] pages, IPagePresenter presenter)
        => Run(pages, (page, seconds, isComplete) =>
        {
            var (width, height) = GetSize(page);
            if (seconds == 0)
            {
                presenter.Show(page, seconds, width / 2, height / 2); // The window gets another size
            }
            if (isComplete)
            {
                presenter.Invalidate();
            }

            // After a change of the window, the second try must show the page
            return presenter.Show(page, seconds, width, height) == PageStatus.Shown || presenter.Show(page, seconds, width, height) == PageStatus.Shown;
        });

    /// <summary>Checks the same without a window, on each system.</summary>
    /// <returns>Whether each page has a round without an allocation.</returns>
    public static bool RunWithTexture((string Name, Func<Page> Create)[] pages)
    {
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        var targets = new Dictionary<(uint Width, uint Height), Target>();
        using var renderer = new PageRenderer(device);

        // As with a window, the GPU still draws the frames before this one
        var submissions = new SubmissionToken[3];
        var frame = 0;
        var result = Run(pages, (page, seconds, isComplete) =>
        {
            ref var submission = ref submissions[frame++ % submissions.Length];
            submission.Wait();
            var size = GetSize(page);
            if (!targets.TryGetValue(size, out var target))
            {
                targets.Add(size, target = new Target(device, size.Width, size.Height));
            }
            if (isComplete || seconds == 0) // The target can have an older page
            {
                renderer.Invalidate();
            }
            var framebuffer = target.Framebuffer;
            if (renderer.Update(page, seconds, framebuffer.Width, framebuffer.Height))
            {
                submission = device.Submit(renderer.Render(framebuffer, age: 1)); // A texture always has the last frame
                renderer.EndFrame();
            }
            return true;
        });
        device.WaitForIdle();
        foreach (var target in targets.Values)
        {
            target.Dispose();
        }
        return result;
    }

    // Nobody looks at the pixels, and Lavapipe draws them with the processor. So a page has a quarter of its size. The animations have half of it,
    // because one of them has large blurs, which take another way than small ones
    private static (uint Width, uint Height) GetSize(Page page) => page.IsAnimated ? (400u, 250u) : (200u, 125u);

    private static bool Run((string Name, Func<Page> Create)[] pages, Func<Page, double, bool, bool> show)
    {
        var result = true;
        foreach (var (name, create) in pages)
        {
            using var page = create();
            var rounds = new List<long>();
            var length = page.IsAnimated ? FramesOfAnimation : FramesOfPage;
            do
            {
                var first = rounds.Count * length;
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < length; i++)
                {
                    // An animation only draws what has changed. Another page would be drawn once, so all its frames are complete
                    if (!show(page, (first + i) / 60.0, !page.IsAnimated))
                    {
                        Console.Error.WriteLine($"{name}: the frame {first + i} is not shown.");
                        return false;
                    }
                }
                rounds.Add(GC.GetAllocatedBytesForCurrentThread() - bytes);
            }
            while (rounds[^1] != 0 && rounds.Count < MaxRounds);

            var isSteady = rounds[^1] == 0;
            result &= isSteady;
            Console.WriteLine($"{name}: {string.Join(", ", rounds)} bytes in rounds of {length} frames{(isSteady ? "" : ". It does not stop")}");
        }
        return result;
    }

    private sealed class Target(GraphicsDevice device, uint width, uint height) : IDisposable
    {
        private readonly Texture _color = device.CreateTexture(TextureDescription.Texture2D(width, height, 1, 1, PixelFormat.B8_G8_R8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        private readonly Texture _depth = device.CreateTexture(TextureDescription.Texture2D(width, height, 1, 1, PixelFormat.R32_Float, TextureUsage.DepthStencil));
        private Framebuffer? _framebuffer;

        public Framebuffer Framebuffer => _framebuffer ??= device.CreateFramebuffer(new FramebufferDescription(_depth, _color));

        public void Dispose()
        {
            _framebuffer?.Dispose();
            _depth.Dispose();
            _color.Dispose();
        }
    }
}
