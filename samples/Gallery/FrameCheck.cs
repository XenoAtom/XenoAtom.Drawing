using XenoAtom.Graphics;

namespace Gallery;

/// <summary>Checks that the frames of a page allocate no managed memory, on the thread that draws them.</summary>
/// <remarks>
/// The lists of the renderer grow until a page has drawn its largest frame, and it keeps shapes for some time after their last frame. The lists of
/// the device grow when the GPU is further behind than before. So the check draws rounds of frames until one of them allocates nothing.
/// </remarks>
internal static class FrameCheck
{
    // The renderer looks for old shapes every 120 frames, and uses two dictionaries in turns
    private const int FramesOfRound = 240;
    private const int MaxRounds = 12;

    // Half of the size of a page: it needs the same pipelines, and nobody looks at the pixels, which Lavapipe draws with the processor
    private const uint Width = 400;
    private const uint Height = 250;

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
        return Run(pages, (page, seconds, isComplete) =>
        {
            if (seconds == 0)
            {
                presenter.Show(page, seconds, Width / 2, Height / 2); // The window gets another size
            }
            if (isComplete)
            {
                presenter.Invalidate();
            }

            // After a change of the window, the second try must show the page
            return presenter.Show(page, seconds, Width, Height) == PageStatus.Shown || presenter.Show(page, seconds, Width, Height) == PageStatus.Shown;
        });
    }

    /// <summary>Checks the same without a window, on each system.</summary>
    /// <returns>Whether each page has a round without an allocation.</returns>
    public static bool RunWithTexture((string Name, Func<Page> Create)[] pages)
    {
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        using var color = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.B8_G8_R8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var depth = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R32_Float, TextureUsage.DepthStencil));
        using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(depth, color));
        using var renderer = new PageRenderer(device);

        // As with a window, the GPU still draws the frames before this one
        var submissions = new SubmissionToken[3];
        var frame = 0;
        var result = Run(pages, (page, seconds, isComplete) =>
        {
            ref var submission = ref submissions[frame++ % submissions.Length];
            submission.Wait();
            if (isComplete)
            {
                renderer.Invalidate();
            }
            if (renderer.Update(page, seconds, framebuffer.Width, framebuffer.Height))
            {
                submission = device.Submit(renderer.Render(framebuffer, age: 1)); // A texture always has the last frame
                renderer.EndFrame();
            }
            return true;
        });
        device.WaitForIdle();
        return result;
    }

    private static bool Run((string Name, Func<Page> Create)[] pages, Func<Page, double, bool, bool> show)
    {
        var result = true;
        foreach (var (name, create) in pages)
        {
            var page = create();
            var rounds = new List<long>();
            do
            {
                var first = rounds.Count * FramesOfRound;
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < FramesOfRound; i++)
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
            Console.WriteLine($"{name}: {string.Join(", ", rounds)} bytes in rounds of {FramesOfRound} frames{(isSteady ? "" : ". It does not stop")}");
        }
        return result;
    }
}
