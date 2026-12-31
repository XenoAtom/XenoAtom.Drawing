using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Gpu.Tests;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Draws the scenes with our renderer and with Skia: the time of the CPU until a frame is recorded and submitted, and the time between two
/// frames when the next one does not wait for the GPU.
/// </summary>
internal static class SceneStudy
{
    private const int MeasuredFrames = 100;

    public static void Run(string[] arguments)
    {
        if (arguments is ["--tiles"])
        {
            CountTiles();
            return;
        }

        if (arguments is ["--gpu", .. var sceneNames])
        {
            MeasureGpu(sceneNames);
            return;
        }

        if (arguments is ["--redraw", .. var redrawnScenes])
        {
            RedrawStudy.Run(redrawnScenes);
            return;
        }

        if (arguments is ["--scroll", .. var scrolledScenes])
        {
            ScrollStudy.Run(scrolledScenes);
            return;
        }

        if (arguments is ["--zoom", .. var zoomedScenes])
        {
            ZoomStudy.Run(zoomedScenes);
            return;
        }

        if (arguments is ["--glyphs", .. var glyphArguments])
        {
            GlyphStudy.Run(glyphArguments);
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
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(FormattableString.Invariant($"{device.Adapter.DeviceName}, {Scene.Width} x {Scene.Height}. Milliseconds per frame, of the CPU until it is submitted / of both together, as the median (and range) of blocks of frames"));
        Console.WriteLine($"| Scene | Renderer | {string.Join(" | ", Enum.GetNames<FrameKind>())} |");
        Console.WriteLine($"|---|---|{string.Concat(Enum.GetNames<FrameKind>().Select(_ => "---|"))}");

        // Until all methods have their final code. The JIT makes it for what it has seen, so a scene that is measured alone never sees the others.
        var scenes = Scene.CreateAll().Where(scene => arguments.Length == 0 || arguments.Contains(scene.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
        using (var renderer = new VulkanSceneRenderer(device, hasDepth: true))
        {
            foreach (var scene in scenes)
            {
                Measure([(scene, renderer)], FrameKind.Same);
                Measure([(scene, renderer)], FrameKind.Changed);
            }
        }

        foreach (var name in scenes.Select(scene => scene.Name))
        {
            // Each renderer has a scene of its own.
            var items = SceneRenderer.CreateAll(device, [], name == scenes[0].Name ? Console.Error.WriteLine : _ => { }).Select(renderer => (Scene: Scene.CreateAll().First(scene => scene.Name == name), Renderer: renderer)).ToArray();
            var results = Enum.GetValues<FrameKind>().Select(kind => items[0].Scene.Kinds.Contains(kind) ? Measure(items, kind) : new string[items.Length]).ToArray();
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
    private static void MeasureGpu(string[] names)
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        var scenes = Scene.CreateAll().Where(scene => names.Length == 0 || names.Contains(scene.Name)).ToArray();
        Console.WriteLine($"| Time of the GPU in ms | {string.Join(" | ", scenes.Select(scene => scene.Name))} |");
        Console.WriteLine($"|---|{string.Concat(scenes.Select(_ => "--:|"))}");
        foreach (var (hasDepth, isChanged, blurQuality) in new[] { (true, false, BlurQuality.Exact), (true, false, BlurQuality.Fast), (true, true, BlurQuality.Exact), (false, false, BlurQuality.Exact) })
        {
            using var renderer = new VulkanSceneRenderer(device, hasDepth, BlendSpace.Linear, blurQuality);
            var passes = new List<int>();
            Measure(renderer, isChanged, _ =>
            {
                passes.Add(renderer.PassCount);
                return renderer.GetGpuTime();
            });
            if (hasDepth && !isChanged && blurQuality == BlurQuality.Exact)
            {
                Console.WriteLine($"| Passes | {string.Join(" | ", passes.Where((_, i) => i % MeasuredFrames == 0))} |");
            }
        }
        foreach (var (create, isChanged) in SceneRenderer.AllForMetal.SelectMany(item => new[] { (item.Create, false), (item.Create, true) }))
        {
            using var renderer = create(device);
            Measure(renderer, isChanged, time => time);
        }
        if (SceneRenderer.AllForMetal.Count > 0)
        {
            using var renderer = SceneRenderer.CreateForMetal(device, BlendSpace.Linear, BlurQuality.Fast);
            Measure(renderer, false, time => time);
        }

        void Measure(SceneRenderer renderer, bool isChanged, Func<double, double> getTime)
        {
            var results = scenes.Select(scene =>
            {
                scene.Load(renderer.Canvas);
                var picture = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
                var times = new List<double>();
                for (var i = 0; i < MeasuredFrames; i++)
                {
                    var matrix = isChanged ? Matrix3x2F64.CreateScale(0.95 + i * 0.0005) : Matrix3x2F64.Identity;
                    times.Add(getTime(renderer.MeasureGpuTime(() => renderer.Submit(picture, matrix))));
                }
                times.Sort();
                return times[times.Count / 10].ToString("F3", CultureInfo.InvariantCulture);
            });
            Console.WriteLine($"| {renderer.Name}{(isChanged ? ", all changed" : "")} | {string.Join(" | ", results)} |");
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
                    else if (command.Kind == PictureCommandKind.Layer)
                    {
                        AddPaths(content.GetContent(content.GetLayer(command)), matrix);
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
        Console.WriteLine("Small glyphs are images, as in the renderer. Results from before the end of December 2026 made tiles of each glyph, so their scenes with text cannot be compared with these.");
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
                cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
                var builder = new FrameBuilder(cache);
                var times = new double[frames];
                for (var i = 0; i < frames; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    if (cache.BeginFrame() || cache.EdgeCount > 1 << 18)
                    {
                        cache.Compact(int.MaxValue);
                    }
                    if (cache.NeedsNewAtlas(AtlasStore.DefaultMinCapacity, out var capacity))
                    {
                        cache.ResetAtlas(capacity);
                    }
                    builder.Build(canvas.Recorder.Content, isChanged ? Matrix3x2F64.CreateScale(0.95 + i * 0.0002) : Matrix3x2F64.Identity, new(0, 0, Scene.Width, Scene.Height), hasDepth: true);
                    cache.OnUploaded();
                    cache.OnAtlasWritten();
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
            if (tiles.Length == 0)
            {
                continue;
            }
            var counts = tiles.Select(tile => (int)(tile.Data >> 16) & 0xFF).Order().ToArray();
            double Share(long pixels) => pixels / (double)(Scene.Width * Scene.Height);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {instances.Count(instance => instance.Draw >> 24 == 0)} | {instances.Count(instance => instance.Draw >> 24 >= (uint)GpuInstanceKind.Shape)} | {tiles.Length} | {tiles.Count(tile => (tile.Data >> 24 & 1) != 0) * 100.0 / tiles.Length:F0} % | {counts.Average():F1} | {counts[counts.Length * 9 / 10]} | {Share(tiles.Length * 256L):F2} | {Share(counts.Sum() * 256L):F1} |"));
        }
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
                if (kind == FrameKind.First)
                {
                    renderer.Canvas.FreeLastLoad();
                }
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
                    renderer.Submit(scene, kind == FrameKind.First ? newPictures[frame] : pictures[i], kind, block * frames + frame);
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
