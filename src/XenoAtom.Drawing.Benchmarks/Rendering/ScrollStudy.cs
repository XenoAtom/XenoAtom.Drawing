using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Benchmarks.Scenes.Web;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Scrolls a long page in two ways. All visible pictures are drawn again in each frame, or the pixels of the page are kept in rows and only move, and a new row is drawn when it
/// comes into the window. Browsers do the second with their tiles. The study answers whether an engine needs this with our renderer.
/// </summary>
internal static class ScrollStudy
{
    // How far the page moves in each frame, in pixels: a slow finger, and a fast one. An engine moves kept pixels by whole pixels, because all texts get soft otherwise.
    private static readonly double[] s_steps = [7, 7.3, 120, 120.3];

    // The page goes down by this many pixels, and back up again.
    private const double Range = 4000;

    private const int WarmUpFrames = 60;

    public static void Run(string[] names)
    {
        var scenes = Scene.CreateAll().Where(scene => scene is IScrollingPage && (names.Length == 0 || names.Contains(scene.Name, StringComparer.OrdinalIgnoreCase))).ToArray();
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{device.Adapter.DeviceName}, {Scene.Width} × {Scene.Height}. Milliseconds of a frame: median / 95 % / the longest one. The kept rows have {KeptRows.Count * (long)KeptRows.Height * Scene.Width * 4 / (double)(1 << 20):F0} MiB."));
        Console.WriteLine("| Scene | Pixels in a frame | Way | With a GPU: the processor | With a GPU: the GPU | Without a GPU, one thread | Without a GPU, 8 threads |");
        Console.WriteLine("|---|--:|---|--:|--:|--:|--:|");
        foreach (var scene in scenes)
        {
            using var gpu = new VulkanSceneRenderer(device, hasDepth: true);
            using var gpuRows = new TextureRows(device);
            scene.Load(gpu.Canvas);
            foreach (var isKept in new[] { false, true })
            {
                foreach (var step in s_steps.Where(step => !isKept || step == Math.Floor(step)))
                {
                    var page = new ScrolledPage(scene, step, isKept ? gpuRows : null);
                    var cpu = Measure(page, 5, () => gpu.Submit(page.Frame, page.Options, page.DrawMissingRows), gpu.Wait);
                    var gpuTimes = new List<double>();
                    Measure(page, 1, () => gpuTimes.Add(gpu.MeasureGpuTime(() => gpu.Submit(page.Frame, page.Options, page.DrawMissingRows))), () => { });
                    var columns = new List<string> { Format(cpu), Format(gpuTimes[WarmUpFrames..]) };
                    foreach (var threads in new[] { 1, 8 })
                    {
                        var renderer = new BitmapRenderer { MaxThreads = threads };
                        var bitmap = new WritableBitmap(new(Scene.Width, Scene.Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
                        page = new ScrolledPage(scene, step, isKept ? new BitmapRows(renderer) : null);
                        columns.Add(Format(Measure(page, 1, () =>
                        {
                            page.DrawMissingRows(null, null);
                            renderer.Render(bitmap, page.Frame, page.Options);
                        }, () => { })));
                    }
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {step} | {(isKept ? "kept rows move" : "all is drawn")} | {string.Join(" | ", columns)} |"));
                }
            }
            CheckPixels(scene, gpu, gpuRows);
        }
    }

    // The times of the frames while the page goes down and up again.
    private static List<double> Measure(ScrolledPage page, int framesBeforeWait, Action draw, Action wait)
    {
        var frameCount = WarmUpFrames + (int)Math.Clamp(2 * Range / page.Step, 200, 600);
        var times = new List<double>();
        for (var i = 0; i < frameCount; i++)
        {
            var start = Stopwatch.GetTimestamp();
            page.Record(i);
            draw();
            var time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= WarmUpFrames)
            {
                times.Add(time);
            }
            if ((i + 1) % framesBeforeWait == 0)
            {
                wait();
            }
        }
        return times;
    }

    // Both ways must show the same page. The pattern against bands begins again in each row, which is one step.
    private static void CheckPixels(Scene scene, VulkanSceneRenderer renderer, KeptRows rows)
    {
        byte[][] pixels = [.. new[] { null, rows }.Select(rows =>
        {
            var page = new ScrolledPage(scene, 120, rows);
            for (var i = 0; i < 10; i++)
            {
                page.Record(i);
                renderer.Submit(page.Frame, page.Options, page.DrawMissingRows);
            }
            renderer.Wait();
            return renderer.ReadPixels();
        })];
        var (count, largest) = (0, 0);
        for (var i = 0; i < pixels[0].Length; i++)
        {
            var difference = Math.Abs(pixels[0][i] - pixels[1][i]);
            (count, largest) = (count + (difference > 1 ? 1 : 0), Math.Max(largest, difference));
        }
        Console.WriteLine($"| {scene.Name} | | the pictures of both ways | {count} numbers differ by more than 1 step, by {largest} at most | | | |");
    }

    private static string Format(List<double> times)
        => string.Create(CultureInfo.InvariantCulture, $"{Spread.Of(times).Median:F2} / {Spread.GetHigh(times):F2} / {times.Max():F2}");

    /// <summary>A page that moves by some pixels in each frame, down and up again.</summary>
    private sealed class ScrolledPage(Scene scene, double step, KeptRows? rows)
    {
        private readonly RecorderCanvas _canvas = new();
        private readonly RecorderCanvas _rowCanvas = new();
        private int _missing = -1;
        private double _place;

        public double Step => step;

        public PictureRecorder Frame => _canvas.Recorder;

        public RenderOptions Options => new() { Background = Colors.White };

        public void Record(int index)
        {
            var place = index * step % (2 * Range);
            _place = place <= Range ? place : 2 * Range - place;
            var frame = new SceneFrame(0, _place);
            Frame.Clear();
            if (rows is null)
            {
                scene.Draw(_canvas, frame);
                return;
            }
            rows.Record(_canvas.Recorder, _place);
            ((IScrollingPage)scene).DrawFixed(_canvas, frame);
        }

        // Draws the rows that came into the window, before the frame that shows them.
        public void DrawMissingRows(VulkanRenderer? renderer, CommandBuffer? commands)
        {
            if (rows is null)
            {
                return;
            }
            while ((_missing = rows.TakeMissing(_place)) >= 0)
            {
                _rowCanvas.Recorder.Clear();
                ((IScrollingPage)scene).DrawContent(_rowCanvas, new(0, _missing * KeptRows.Height));
                rows.Draw(_missing, _rowCanvas.Recorder, Options, renderer, commands);
            }
        }
    }

    /// <summary>The pixels of a page in rows as wide as the window.</summary>
    private abstract class KeptRows
    {
        public const int Height = 512;

        // A window is never on more rows.
        public const int Count = Scene.Height / Height + 1;

        private readonly int[] _numbers = [.. Enumerable.Repeat(-1, Count)];

        /// <summary>Records the rows that the window shows.</summary>
        public void Record(PictureRecorder recorder, double place)
        {
            for (var number = (int)(place / Height); number * Height < place + Scene.Height; number++)
            {
                recorder.DrawImage(GetImage(number % Count), new RectF64(0, number * Height - place, Scene.Width, (number + 1) * Height - place));
            }
        }

        /// <summary>Gets a row that the window shows and that has no pixels yet, or -1.</summary>
        public int TakeMissing(double place)
        {
            for (var number = (int)(place / Height); number * Height < place + Scene.Height; number++)
            {
                if (_numbers[number % Count] != number)
                {
                    _numbers[number % Count] = number;
                    return number;
                }
            }
            return -1;
        }

        public abstract void Draw(int number, PictureRecorder content, in RenderOptions options, VulkanRenderer? renderer, CommandBuffer? commands);

        protected abstract ImageSource GetImage(int index);
    }

    private sealed class TextureRows : KeptRows, IDisposable
    {
        private readonly Texture _depth;
        private readonly (Texture Texture, Framebuffer Framebuffer, TextureImage Image)[] _rows;

        public TextureRows(GraphicsDevice device)
        {
            var description = TextureDescription.Texture2D(Scene.Width, Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget | TextureUsage.Sampled);
            _depth = device.CreateTexture(description with { Format = PixelFormat.D32_Float_S8_UInt, Usage = TextureUsage.DepthStencil });
            _rows = [.. Enumerable.Range(0, Count).Select(_ =>
            {
                var texture = device.CreateTexture(description);
                return (texture, device.CreateFramebuffer(new FramebufferDescription(_depth, texture)), new TextureImage(texture, BitmapAlpha.Opaque));
            })];
        }

        public override void Draw(int number, PictureRecorder content, in RenderOptions options, VulkanRenderer? renderer, CommandBuffer? commands)
            => renderer!.Render(commands!, _rows[number % Count].Framebuffer, content, options);

        protected override ImageSource GetImage(int index) => _rows[index].Image;

        public void Dispose()
        {
            foreach (var (texture, framebuffer, _) in _rows)
            {
                framebuffer.Dispose();
                texture.Dispose();
            }
            _depth.Dispose();
        }
    }

    private sealed class BitmapRows(BitmapRenderer renderer) : KeptRows
    {
        private readonly WritableBitmap[] _rows = [.. Enumerable.Range(0, Count).Select(_ => new WritableBitmap(new(Scene.Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque))];

        public override void Draw(int number, PictureRecorder content, in RenderOptions options, VulkanRenderer? _, CommandBuffer? commands) => renderer.Render(_rows[number % Count], content, options);

        protected override ImageSource GetImage(int index) => _rows[index];
    }
}
