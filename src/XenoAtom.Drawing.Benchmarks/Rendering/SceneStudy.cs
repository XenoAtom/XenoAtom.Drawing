using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Draws the scenes with our renderer and with Skia: the time of the CPU until a frame is recorded and submitted, and the time between two
/// frames when the next one does not wait for the GPU.
/// </summary>
internal static class SceneStudy
{
    private enum FrameKind
    {
        /// <summary>All paths and pictures are new.</summary>
        First,

        /// <summary>The picture of the last frame again.</summary>
        Same,

        /// <summary>The same content at another place, some pixels away, recorded again.</summary>
        Scroll,

        /// <summary>The same picture with another scale. The shapes that move by themselves do that instead.</summary>
        Changed,
    }

    public static void Run(string[] arguments)
    {
        if (arguments is ["--tiles"])
        {
            CountTiles();
            return;
        }

        if (arguments is ["--gpu"])
        {
            MeasureGpu();
            return;
        }

        if (arguments is ["--paints"])
        {
            MeasurePaints();
            return;
        }

        if (arguments is ["--cpu"])
        {
            MeasureTiles();
            MeasureThreads();
            return;
        }

        string? images = null;
        if (arguments is [.. var names, "--images", var folder])
        {
            images = Directory.CreateDirectory(folder).FullName;
            arguments = names;
        }

        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        Console.WriteLine(FormattableString.Invariant($"{device.Adapter.DeviceName}, {Scene.Width} x {Scene.Height}. Milliseconds per frame, of the CPU until it is submitted / of both together, as the median (and range) of blocks of frames"));
        Console.WriteLine($"| Scene | Renderer | {string.Join(" | ", Enum.GetNames<FrameKind>())} |");
        Console.WriteLine($"|---|---|{string.Concat(Enum.GetNames<FrameKind>().Select(_ => "---|"))}");

        // Until all methods have their final code.
        using (var renderer = new VulkanSceneRenderer(device, hasDepth: true))
        {
            foreach (var scene in Scene.CreateAll())
            {
                Measure([(scene, renderer)], FrameKind.Same);
                Measure([(scene, renderer)], FrameKind.Changed);
            }
        }

        foreach (var name in Scene.CreateAll().Select(scene => scene.Name))
        {
            if (arguments.Length > 0 && !arguments.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            // Each renderer has a scene of its own.
            var items = CreateRenderers(device).Select(renderer => (Scene: Scene.CreateAll().First(scene => scene.Name == name), Renderer: renderer)).ToArray();
            var results = Enum.GetValues<FrameKind>().Select(kind => Measure(items, kind)).ToArray();
            for (var i = 0; i < items.Length; i++)
            {
                var (scene, renderer) = items[i];
                Console.WriteLine($"| {name} | {renderer.Name} | {string.Join(" | ", results.Select(result => result[i]))} |");
                if (images is not null)
                {
                    renderer.Submit(scene, default);
                    renderer.Wait();
                    renderer.Save(Path.Combine(images, $"{name} - {renderer.Name}.png"));
                }
                renderer.Dispose();
            }
        }
    }

    // Only our renderer, for work on the shaders: the fastest tenth of many frames, because other programs use the same GPU.
    private static void MeasureGpu()
    {
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        var scenes = Scene.CreateAll();
        Console.WriteLine($"| Time of the GPU in ms | {string.Join(" | ", scenes.Select(scene => scene.Name))} |");
        Console.WriteLine($"|---|{string.Concat(scenes.Select(_ => "--:|"))}");
        foreach (var (hasDepth, isChanged) in new[] { (true, false), (true, true), (false, false) })
        {
            using var renderer = new VulkanSceneRenderer(device, hasDepth);
            var results = scenes.Select(scene =>
            {
                scene.Load(renderer.Canvas);
                var picture = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
                var times = new List<double>();
                for (var i = 0; i < 500; i++)
                {
                    renderer.Submit(picture, isChanged ? Matrix3x2F64.CreateScale(0.95 + i % 250 * 0.0002) : Matrix3x2F64.Identity);
                    renderer.Wait();
                    times.Add(renderer.GetGpuTime());
                }
                times.Sort();
                return times[times.Count / 10];
            });
            Console.WriteLine($"| {renderer.Name}{(isChanged ? ", all changed" : "")} | {string.Join(" | ", results.Select(time => time.ToString("F3", CultureInfo.InvariantCulture)))} |");
        }
    }

    // The whole target with each kind of paint, ten times over each other: the time that a pixel needs.
    private static void MeasurePaints()
    {
        const int layers = 10;
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        using var renderer = new VulkanSceneRenderer(device, hasDepth: false);
        PointF64 center = new(Scene.Width * 0.5, Scene.Height * 0.5);
        var paints = new List<(string Name, Paint Paint)> { ("Color", Colors.Red.WithAlpha(0.5f)), ("Linear, 2 colors", new LinearGradient(default, center, Colors.Red.WithAlpha(0.5f), Colors.Blue)) };
        foreach (var count in new[] { 2, 3, 8, 32, 256 })
        {
            // Two stops at other places than the ends need the search too.
            var stops = Enumerable.Range(0, count).Select(i => new GradientStop((i + 0.5) / count, Color.FromLinear(i % 3 * 0.5f, i % 5 * 0.25f, i % 2, 0.5f))).ToArray();
            paints.Add(($"Linear, {count} stops", new LinearGradient(default, center, stops)));
            if (count is 2 or 8)
            {
                paints.Add(($"Radial, {count} stops", new RadialGradient(center, Scene.Width * 0.5, stops)));
                paints.Add(($"Two circles, {count} stops", new RadialGradient(center, 10, default, 300, stops)));
                paints.Add(($"Sweep, {count} stops", new SweepGradient(center, stops)));
            }
        }
        Console.WriteLine("| Paint | ns per pixel |");
        Console.WriteLine("|---|--:|");
        foreach (var (name, paint) in paints)
        {
            var picture = renderer.Canvas.CreatePicture(canvas =>
            {
                for (var i = 0; i < layers; i++)
                {
                    ((RecorderCanvas)canvas).Recorder.FillRect(new(0, 0, Scene.Width, Scene.Height), paint);
                }
            });
            var times = new List<double>();
            for (var i = 0; i < 200; i++)
            {
                renderer.Submit(picture, Matrix3x2F64.Identity);
                renderer.Wait();
                times.Add(renderer.GetGpuTime());
            }
            times.Sort();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {name} | {times[times.Count / 10] * 1e6 / (Scene.Width * Scene.Height * layers):F3} |"));
        }
    }

    // How long it takes to make the tiles of all paths of a scene.
    private static void MeasureTiles()
    {
        Console.WriteLine("| Scene | Kind | Number | Tiles | Edges | Time (ms) | per path (us) | per edge (ns) |");
        Console.WriteLine("|---|---|--:|--:|--:|--:|--:|--:|");
        foreach (var scene in Scene.CreateAll())
        {
            var canvas = new RecorderCanvas();
            scene.Load(canvas);
            scene.Draw(canvas, default);
            var paths = new List<(GeometryPath Path, Stroke? Stroke, Matrix3x2F64 Matrix)>();
            AddPaths(canvas.Recorder.Content, Matrix3x2F64.CreateScale(0.97));
            foreach (var isStroke in new[] { false, true })
            {
                var items = paths.Where(path => path.Stroke is not null == isStroke).ToArray();
                var tiler = new PathTiler();
                var tiles = new TileList();
                var view = new Rect32(0, 0, Scene.Width, Scene.Height);
                var times = new List<double>();
                for (var i = 0; i < 150 && items.Length > 0; i++)
                {
                    tiles.Clear();
                    var start = Stopwatch.GetTimestamp();
                    foreach (var (path, stroke, matrix) in items)
                    {
                        _ = stroke is null ? tiler.TryAdd(path, FillRule.NonZero, matrix, view, tiles, out _) : tiler.TryAdd(path, stroke.Value, matrix, view, tiles, out _);
                    }
                    times.Add((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
                }
                if (items.Length > 0)
                {
                    times.Sort();
                    var time = times[times.Count / 10];
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {(isStroke ? "strokes" : "fills")} | {items.Length} | {tiles.Tiles.Count} | {tiles.Edges.Count} | {time:F2} | {time * 1000 / items.Length:F2} | {time * 1e6 / tiles.Edges.Count:F1} |"));
                }
            }

            void AddPaths(in PictureContent content, Matrix3x2F64 matrix)
            {
                foreach (var command in content.Commands)
                {
                    var transform = content.GetTransform(command.Transform) * matrix;
                    if (command.Kind == PictureCommandKind.Path)
                    {
                        paths.Add(((GeometryPath)content.Objects[command.Shape], command.Stroke == 0 ? null : content.GetStroke(command.Stroke), transform));
                    }
                    else if (command.Kind == PictureCommandKind.Picture)
                    {
                        AddPaths(((Picture)content.Objects[command.Shape]).Content, transform);
                    }
                }
            }
        }
    }

    // The work of the CPU for frames where all changed, without the GPU, and how much the threads help.
    private static void MeasureThreads()
    {
        int[] helperCounts = [0, 1, 3, 5, 7, 9, 11];
        Console.WriteLine();
        Console.WriteLine($"| Time of a frame in ms, with this many threads | {string.Join(" | ", helperCounts.Select(count => count + 1))} | nothing changed |");
        Console.WriteLine($"|---|{string.Concat(helperCounts.Select(_ => "--:|"))}--:|");
        foreach (var scene in Scene.CreateAll())
        {
            var canvas = new RecorderCanvas();
            scene.Load(canvas);
            scene.Draw(canvas, default);
            var times = helperCounts.Select(count => Measure(count, isChanged: true)).Append(Measure(0, isChanged: false));
            Console.WriteLine($"| {scene.Name} | {string.Join(" | ", times.Select(time => time.ToString("F3", CultureInfo.InvariantCulture)))} |");

            double Measure(int helperCount, bool isChanged)
            {
                const int frames = 200;
                var cache = new TileCache(new(TileBuilder.MaxEdgesPerTile, helperCount, TileBatch.DefaultCostPerHelper));
                var builder = new FrameBuilder(cache);
                var times = new double[frames];
                for (var i = 0; i < frames; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    if (cache.BeginFrame() || cache.EdgeCount > 1 << 18)
                    {
                        cache.Compact(int.MaxValue);
                    }
                    builder.Build(canvas.Recorder.Content, isChanged ? Matrix3x2F64.CreateScale(0.95 + i * 0.0002) : Matrix3x2F64.Identity, new(0, 0, Scene.Width, Scene.Height), hasDepth: true);
                    cache.OnUploaded();
                    times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
                Array.Sort(times);
                return times[frames / 4];
            }
        }
    }

    // What the GPU gets for each scene.
    private static void CountTiles()
    {
        Console.WriteLine("| Scene | Solids | Shapes | Tiles | with overlaps | Edges per tile | 90 % below | Pixels of the tiles / target | Edges x pixels / target |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|--:|--:|");
        foreach (var scene in Scene.CreateAll())
        {
            var canvas = new RecorderCanvas();
            scene.Load(canvas);
            scene.Draw(canvas, default);
            var frame = new FrameBuilder(new(new TileBatch()));
            frame.Build(canvas.Recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scene.Width, Scene.Height), hasDepth: false);
            var instances = frame.Instances.AsSpan().ToArray();
            var tiles = instances.Where(instance => instance.Draw >> 24 == (uint)GpuInstanceKind.Edges).ToArray();
            var counts = tiles.Select(tile => (int)(tile.Data >> 16) & 0xFF).Order().ToArray();
            double Share(long pixels) => pixels / (double)(Scene.Width * Scene.Height);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {instances.Count(instance => instance.Draw >> 24 == 0)} | {instances.Count(instance => instance.Draw >> 24 >= (uint)GpuInstanceKind.Shape)} | {tiles.Length} | {tiles.Count(tile => (tile.Data >> 24 & 1) != 0) * 100.0 / tiles.Length:F0} % | {counts.Average():F1} | {counts[counts.Length * 9 / 10]} | {Share(tiles.Length * 256L):F2} | {Share(counts.Sum() * 256L):F1} |"));
        }
    }

    private static SceneRenderer[] CreateRenderers(GraphicsDevice device)
    {
        SceneRenderer[] result = [new VulkanSceneRenderer(device, hasDepth: true), new VulkanSceneRenderer(device, hasDepth: false)];
        return SkiaSceneRenderer.IsSupported ? [.. result, new SkiaSceneRenderer(0), new SkiaSceneRenderer(4), new SkiaSceneRenderer(1)] : result;
    }

    // Each renderer draws a block of frames without waiting for the GPU in between, so what counts is the slower one of both processors. The
    // blocks take turns, so that the other work of the computer is the same for all. Before each block, some frames that do not count raise the
    // clock of the GPU, which is low after a renderer that mostly needs the CPU.
    private static string[] Measure((Scene Scene, SceneRenderer Renderer)[] items, FrameKind kind)
    {
        const int warmUp = 2;
        const double minTimeBefore = 0.05;
        var (blocks, frames) = kind == FrameKind.First ? (5, 6) : (8, 20);
        var pictures = new object[items.Length];
        var submitTimes = new List<double>[items.Length];
        var times = new List<double>[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            var (scene, renderer) = items[i];
            scene.Load(renderer.Canvas);
            pictures[i] = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
            (submitTimes[i], times[i]) = ([], []);
        }

        var newPictures = new object[frames];
        for (var block = 0; block < blocks + warmUp; block++)
        {
            for (var i = 0; i < items.Length; i++)
            {
                var (scene, renderer) = items[i];
                for (var frame = 0; frame < frames && kind == FrameKind.First; frame++)
                {
                    scene.Load(renderer.Canvas);
                    newPictures[frame] = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
                }

                var start = Stopwatch.GetTimestamp();
                while (Stopwatch.GetElapsedTime(start).TotalSeconds < minTimeBefore)
                {
                    for (var frame = 0; frame < 5; frame++)
                    {
                        renderer.Submit(pictures[i], Matrix3x2F64.Identity);
                    }
                    renderer.Wait();
                }

                var submitTime = 0L;
                start = Stopwatch.GetTimestamp();
                for (var frame = 0; frame < frames; frame++)
                {
                    var frameStart = Stopwatch.GetTimestamp();
                    switch (kind)
                    {
                        case FrameKind.First:
                            renderer.Submit(newPictures[frame], Matrix3x2F64.Identity);
                            break;
                        case FrameKind.Same:
                            renderer.Submit(pictures[i], Matrix3x2F64.Identity);
                            break;
                        case FrameKind.Scroll:
                            renderer.Submit(scene, new(0, frame * 7));
                            break;
                        case FrameKind.Changed when scene is MovingShapesScene:
                            renderer.Submit(scene, new(block * frames + frame, 0));
                            break;
                        default:
                            renderer.Submit(pictures[i], Matrix3x2F64.CreateScale(0.95 + (block * frames + frame) * 0.0002));
                            break;
                    }
                    submitTime += Stopwatch.GetTimestamp() - frameStart;
                }
                renderer.Wait();
                var time = Stopwatch.GetTimestamp() - start;
                if (block >= warmUp)
                {
                    submitTimes[i].Add(submitTime * 1000.0 / Stopwatch.Frequency / frames);
                    times[i].Add(time * 1000.0 / Stopwatch.Frequency / frames);
                }
            }
        }
        return items.Select((_, i) =>
        {
            submitTimes[i].Sort();
            times[i].Sort();
            return string.Create(CultureInfo.InvariantCulture, $"{submitTimes[i][blocks / 2]:F2} / **{times[i][blocks / 2]:F2}** ({times[i][0]:F2}-{times[i][^1]:F2})");
        }).ToArray();
    }
}
