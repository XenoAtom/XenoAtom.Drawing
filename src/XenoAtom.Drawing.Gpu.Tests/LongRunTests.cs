using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>
/// Draws windows whose content changes in each frame, with everything that a picture can have, with a GPU and without, and checks that no memory grows.
/// It takes about 20 seconds, or as many as the variable XENOATOM_DRAWING_LONG_RUN says.
/// </summary>
[TestClass]
[TestCategory("Part3")]
internal sealed partial class LongRunTests
{
    private const int FramesOfAWindow = 40;

    // The same content was there in the round before, and the check draws more frames itself.
    private const int FramesBeforeTheLastCheck = 4;

    // More texts than the cache of a builder can have.
    private const int FirstTexts = 8000;

    // Without a GPU, the pictures of the blurs are in the managed heap. They are about 50 MB, and which ones there are also depends on the frames before.
    private const long MaxGrowthOfTheHeap = 8 << 20;

    // After a Trim, what a program keeps is constant, except for the garbage collection and the lists of threads that begin to help.
    private const long MaxGrowthAfterTrim = 2 << 20;

    // Every image is new. When the page for small ones is full, there is another one of 21 MB beside it, until most of the images in the first one
    // are gone. A smaller one of 5 MB for the next images can also be there. The buffer with the edges of paths doubles when the texts need a little more
    // room, from 8 to 16 MB, and the one before stays as a spare for some frames. Both come at the same time in few rounds: in one of 366, it was 50 MB.
    private const long MaxGrowthOnTheGpu = 56 << 20;

    // The textures of layers come and go. Those of an image go after the garbage collector has found that nobody has it any more, and one image can have
    // 20 objects. So there are 210 to 300 objects, also after a round that follows a Trim.
    private const int MaxMoreObjects = 120;

    // The device reserves its memory in blocks of 64 MB. One more can be needed at any time, and it stays as long as something in it is used.
    private const long MaxGrowthOfReservedMemory = 128 << 20;

    // Where the processor and the GPU share their memory, the process also has these blocks, so they do not count here. The driver has memory of its
    // own: it was up to 37 MB in one minute, after all other tests in the same process.
    private const long MaxGrowthOfTheProcess = 100 << 20;

    private static readonly FontFace s_face = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));
    private static readonly Size32[] s_windows = [new(320, 200), new(500, 340), new(200, 300), new(640, 400)];

    public required TestContext TestContext { get; init; }

    [TestMethod]
    public void WindowsThatAlwaysChange_NeedNoMoreMemory()
    {
        var seconds = Environment.GetEnvironmentVariable("XENOATOM_DRAWING_LONG_RUN") is { Length: > 0 } text ? double.Parse(text, CultureInfo.InvariantCulture) : 20;
        using var device = new TrackedDevice();
        using (var renderer = new GpuRenderer(device.Device))
        using (var builder = new TextLayoutBuilder(FontCollection.Empty))
        {
            // Every text has another size, so the images of glyphs always get more until they are at their limit. This one is reached in a round.
            var bitmapRenderer = new BitmapRenderer(CellLimits.Default with { GlyphBytes = 1 << 20 }) { MaxThreads = 4 };
            var textCount = 0;
            while (textCount < FirstTexts)
            {
                CreateText(builder, ref textCount);
            }

            var clock = Stopwatch.StartNew();
            var (round, nextLine) = (0, 0.0);
            DrawRound(FramesOfAWindow, checksAllocations: true);

            // How many frames the check of the allocations needs depends on chance, and the renderer keeps textures and lists for some frames after they
            // were used. So the rounds that are compared are without it, and all of them have the same frames.
            Trim();
            var (first, _) = DrawRound();
            var most = default(Memory);
            do
            {
                Check(DrawRound());
            }
            while (clock.Elapsed.TotalSeconds < seconds);
            Trim();
            var last = DrawRound();
            Check(last);
            Assert.IsLessThan(MaxGrowthAfterTrim, last.Memory.Heap - first.Heap, last.Line);
            DrawRound(FramesBeforeTheLastCheck, checksAllocations: true);
            TestContext.DisplayMessage(MessageLevel.Warning, string.Create(CultureInfo.InvariantCulture,
                $"The long run had {round} rounds in {clock.Elapsed.TotalSeconds:F0} s. Its largest growth, where the process is without the reserved memory: {most}"));

            void Trim()
            {
                renderer.Trim();
                bitmapRenderer.Trim();
            }

            void Check((Memory Memory, string Line) result)
            {
                var growth = result.Memory - first;
                most = Memory.Max(most, growth with { Process = growth.Process - Math.Max(0, growth.ReservedGpu) });
                Assert.IsLessThan(MaxGrowthOfTheHeap, most.Heap, result.Line);
                Assert.IsLessThan(MaxGrowthOnTheGpu, most.Gpu, result.Line);
                Assert.IsLessThanOrEqualTo(MaxGrowthOfReservedMemory, most.ReservedGpu, result.Line);
                Assert.IsLessThan(MaxGrowthOfTheProcess, most.Process, result.Line);
                Assert.IsLessThan(MaxMoreObjects, most.ObjectCount, result.Line);
            }

            (Memory Memory, string Line) DrawRound(int frameCount = FramesOfAWindow, bool checksAllocations = false)
            {
                for (var i = 0; i < s_windows.Length; i++)
                {
                    DrawWindow(device, renderer, bitmapRenderer, builder, i, frameCount, checksAllocations, ref textCount); // The same content in each round, but all objects are new
                }
                var memory = Memory.Get(device);
                var time = clock.Elapsed.TotalSeconds;
                var line = string.Create(CultureInfo.InvariantCulture, $"{time,6:F1} s, round {round,5}: {memory}");
                if (time >= nextLine)
                {
                    Console.WriteLine(line);
                    nextLine = time + seconds / 20;
                }
                round++;
                return (memory, line);
            }
        }
        Assert.AreEqual("", device.TakeAlive());
        GpuDevice.CheckMessages();
    }

    private static void DrawWindow(TrackedDevice device, GpuRenderer renderer, BitmapRenderer bitmapRenderer, TextLayoutBuilder builder, int index,
        int frameCount, bool checksAllocations, ref int textCount)
    {
        var size = s_windows[index];
        using var target = new GpuTarget(size.Width, size.Height, hasDepth: index % 2 == 0, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, device: device.Device);
        var bitmap = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        var random = new Random(index);
        var scene = new RandomScene(index, size, 12, RandomSceneParts.All | RandomSceneParts.PictureImages);
        var history = new RedrawHistory();
        var options = RedrawRenderingTests.GetOptions(index);
        for (var frame = 0; frame < frameCount; frame++)
        {
            scene.Change();
            var image = TestImages.CreateSmooth(random, new(random.Next(1, 200), random.Next(1, 200)), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            var layout = CreateText(builder, ref textCount);
            Record();
            recorder.DrawImage(image, new RectF64(10, 10, 60, 50));
            layout.Draw(recorder, new PointF64(20, 60));
            history.Update(recorder, options);
            Draw(options with { Area = history.GetArea(size, frame == 0 ? 0 : 1) });
            history.EndFrame(default);
            if (frame % 4 == 0)
            {
                bitmapRenderer.Render(bitmap, recorder, options); // This takes much longer than the other renderer, above all without SIMD
            }
        }
        if (checksAllocations)
        {
            CheckAllocations();
        }

        void Record()
        {
            recorder.Clear();
            scene.Record(recorder);
        }

        void Draw(in RenderOptions options)
        {
            Render(options);
            device.Device.Submit(target.Commands).Wait();
        }

        // The public renderers begin their calls like this. Without it, the objects that Metal and its validation leave would stay until the thread ends.
        void Render(in RenderOptions options)
        {
            using var calls = GpuBackend.BeginCalls();
            var commands = target.Commands;
            commands.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(commands, target.Framebuffer, recorder, options);
            commands.End();
        }

        // Frames of the same objects at other places. Which thread does what is different in each frame, so the lists need some time until they are
        // large enough. While the renderer works, all threads count, because others help it until Render returns. While the GPU draws, and without
        // a GPU, only this thread counts: the test host looks every 100 ms whether the process that started it has ended, which allocates 248 bytes,
        // and four frames can take longer than that.
        void CheckAllocations()
        {
            var least = long.MaxValue;
            for (var i = 0; i < 100 && least > 0; i++)
            {
                var startOfThisThread = GC.GetAllocatedBytesForCurrentThread();
                var ofAllThreads = 0L;
                for (var j = 0; j < 4; j++)
                {
                    var moved = options with { Transform = options.Transform * Matrix3x2F64.CreateTranslation(j, 0) };
                    var start = GC.GetTotalAllocatedBytes(precise: true);
                    Record();
                    Render(moved);
                    ofAllThreads += GC.GetTotalAllocatedBytes(precise: true) - start;
                    device.Device.Submit(target.Commands).Wait();
                    bitmapRenderer.Render(bitmap, recorder, moved);
                }
                least = Math.Min(least, Math.Max(ofAllThreads, GC.GetAllocatedBytesForCurrentThread() - startOfThisThread));
            }
            Assert.AreEqual(0, least, $"Window {index}");
        }
    }

    // A text in a size that no other one had.
    private static TextLayout CreateText(TextLayoutBuilder builder, ref int count)
    {
        var style = new TextStyle(new Font(s_face, 9 + count++ * 0.001 % 60), Colors.Teal);
        var layout = builder.Append($"Frame {count} fi", style).Build(new TextLayoutOptions { MaxWidth = 200 });
        builder.Clear();
        return layout;
    }

    // The working set of macOS grew by 20 MB in two minutes, while nothing more was allocated. The footprint counts what the process has allocated,
    // also through the driver, and stayed the same.
    private static unsafe long GetProcessMemory()
    {
        if (!OperatingSystem.IsMacOS())
        {
            using var process = Process.GetCurrentProcess();
            return process.WorkingSet64;
        }
        const int version = 4;
        const int footprintIndex = 9; // ri_phys_footprint in the structure rusage_info_v4
        var info = stackalloc ulong[64];
        Assert.AreEqual(0, GetResourceUsage(Environment.ProcessId, version, info));
        return (long)info[footprintIndex];
    }

    [LibraryImport("libproc", EntryPoint = "proc_pid_rusage")]
    private static unsafe partial int GetResourceUsage(int processId, int version, ulong* info);

    private readonly record struct Memory(long Heap, long Process, long Gpu, long ReservedGpu, int ObjectCount)
    {
        public static Memory Get(TrackedDevice device)
        {
            for (var i = 0; i < 2; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            var statistics = device.Device.GetMemoryStatistics();
            return new(GC.GetTotalMemory(forceFullCollection: true), GetProcessMemory(), (long)statistics.UsedBytes, (long)statistics.ReservedBytes, device.CountAlive());
        }

        public static Memory Max(Memory a, Memory b)
            => new(Math.Max(a.Heap, b.Heap), Math.Max(a.Process, b.Process), Math.Max(a.Gpu, b.Gpu), Math.Max(a.ReservedGpu, b.ReservedGpu), Math.Max(a.ObjectCount, b.ObjectCount));

        public static Memory operator -(Memory a, Memory b)
            => new(a.Heap - b.Heap, a.Process - b.Process, a.Gpu - b.Gpu, a.ReservedGpu - b.ReservedGpu, a.ObjectCount - b.ObjectCount);

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"managed heap {Heap / 1048576.0:F1} MB, process {Process / 1048576.0:F0} MB, GPU {Gpu / 1048576.0:F1} MB with {ReservedGpu / 1048576.0:F0} MB reserved, {ObjectCount} objects");
    }
}
