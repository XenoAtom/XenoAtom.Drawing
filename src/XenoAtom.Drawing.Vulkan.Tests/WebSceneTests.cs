using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Benchmarks.Scenes.Web;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws the pages of the benchmarks as a web engine does: a small tree is recorded again in each frame, and the parts in it stay.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class WebSceneTests
{
    private const int Width = Scene.Width / Scale;
    private const int Height = Scene.Height / Scale;
    private const int Scale = 8;

    // Each frame is this many steps after the one before it, so that whole pixels of the scene are whole pixels of the target. The animations also get further.
    private const int Step = Scale;
    private const int FrameCount = 4;

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void FramesOfEachPage_AllocateNothing(int threadCount)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var bitmapRenderer = new BitmapRenderer { MaxThreads = threadCount };
        var bitmap = new WritableBitmap(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var failures = "";

        var canvas = new RecorderCanvas();
        WebScene[] scenes = [.. Scene.CreateAll().OfType<WebScene>()];
        foreach (var scene in scenes)
        {
            scene.Load(canvas); // Uses the thread pool for its images
        }

        // While the thread pool is busy, this thread does all the work, so no allocation is missed. The timers of the test host allocate on other threads.
        using var busyThreadPool = new ReuseTests.BusyThreadPool();
        foreach (var scene in scenes)
        {
            foreach (var kind in scene.Kinds.Where(kind => kind != FrameKind.First))
            {
                // The lists get their sizes in the first frames. The first code of the JIT can allocate where its final code does not.
                var allocated = DrawFrames(kind);
                for (var i = 0; i < 5 && allocated > 0; i++)
                {
                    allocated = DrawFrames(kind);
                }
                failures += allocated > 0 ? $"{scene.Name}, {kind}: {allocated} bytes in {FrameCount} frames\n" : "";
            }

            // Returns what is allocated while the frames are recorded and rendered.
            long DrawFrames(FrameKind kind)
            {
                var allocated = 0L;
                for (var i = 0; i < FrameCount; i++)
                {
                    Assert.IsTrue(scene.TryGetFrame(kind, i * Step, out var frame, out _) || kind == FrameKind.Same);
                    var start = GC.GetAllocatedBytesForCurrentThread();
                    canvas.Recorder.Clear();
                    scene.Draw(canvas, frame);
                    var options = new RenderOptions { Transform = Matrix3x2F64.CreateScale(1.0 / Scale) };
                    var commands = target.Commands;
                    commands.Begin(CommandBufferBeginFlags.OneTime);
                    renderer.Render(commands, target.Framebuffer, canvas.Recorder, options);
                    commands.End();
                    bitmapRenderer.Render(bitmap, canvas.Recorder, options);
                    allocated += GC.GetAllocatedBytesForCurrentThread() - start;
                    GpuTarget.Device.Submit(commands).Wait();
                }
                return allocated;
            }
        }
        Assert.AreEqual("", failures);
        GpuDevice.CheckMessages();
    }
}
