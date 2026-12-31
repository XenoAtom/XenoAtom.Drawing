using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares the pixels that change from one frame to the next with the ones that <see cref="RedrawHistory"/> finds.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class RedrawRenderingTests
{
    private const int Width = 256;
    private const int Height = 192;

    [TestMethod]
    [DataRow(RandomSceneParts.None, 12, false)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Shadows, 12, true)]
    [DataRow(RandomSceneParts.LongPaths, 12, true)]
    [DataRow(RandomSceneParts.LongPaths | RandomSceneParts.Clips | RandomSceneParts.Pictures, 12, false)]
    [DataRow(RandomSceneParts.Text | RandomSceneParts.Pictures, 12, false)]
    [DataRow(RandomSceneParts.Text | RandomSceneParts.TextLooks | RandomSceneParts.Pictures, 12, true)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.Pictures, 12, true)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.Slots | RandomSceneParts.Pictures, 12, true)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.Slots | RandomSceneParts.Layers | RandomSceneParts.Clips | RandomSceneParts.Filters, 8, false)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.PictureImages | RandomSceneParts.Pictures, 12, true)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.Slots | RandomSceneParts.PictureImages | RandomSceneParts.Layers | RandomSceneParts.Clips, 8, false)]
    [DataRow(RandomSceneParts.All | RandomSceneParts.Slots | RandomSceneParts.PictureImages, 6, true)]
    [DataRow(RandomSceneParts.Clips | RandomSceneParts.Shadows, 12, false)]
    [DataRow(RandomSceneParts.Layers | RandomSceneParts.Seamless, 10, true)]
    [DataRow(RandomSceneParts.Modes, 8, false)]
    [DataRow(RandomSceneParts.Filters | RandomSceneParts.Clips, 8, false)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Pictures, 10, true)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Filters | RandomSceneParts.Layers, 8, false)]
    [DataRow(RandomSceneParts.All | RandomSceneParts.FilterGraphs, 6, false)]
    [DataRow(RandomSceneParts.LayerBackdrops | RandomSceneParts.Layers, 10, true)]
    [DataRow(RandomSceneParts.LayerBackdrops | RandomSceneParts.Backdrops | RandomSceneParts.Layers | RandomSceneParts.Seamless, 10, true)]
    [DataRow(RandomSceneParts.All | RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops, 6, false)]
    [DataRow(RandomSceneParts.All | RandomSceneParts.LayerBackdrops | RandomSceneParts.LayerSpaces, 6, false)]
    [DataRow(RandomSceneParts.All, 6, false)]
    [DataRow(RandomSceneParts.All, 6, true)]
    public void OnlyPixelsInTheArea_Change(RandomSceneParts parts, int count, bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        using var rentedWindowRenderer = RendererPool.Rent(out var windowRenderer);
        using var image0 = CreateImage();
        using var image1 = CreateImage();
        using var image2 = CreateImage();
        GpuTarget[] images = [image0, image1, image2];
        var (size, recorder) = (new Size32(Width, Height), new PictureRecorder());
        var (partial, changed, inAreas) = (0, 0L, 0L);
        for (var seed = 0; seed < 12; seed++)
        {
            var scene = new RandomScene(seed, size, count, parts);
            var history = new RedrawHistory();
            var options = GetOptions(seed);
            uint[]? before = null;
            for (var frame = 0; frame < 12; frame++)
            {
                var change = frame == 0 ? "" : scene.Change();
                recorder.Clear();
                scene.Record(recorder);
                history.Update(recorder, options);
                var (area, areaOfImage) = (history.GetArea(size, 1), history.GetArea(size, frame < images.Length ? 0 : images.Length));
                history.EndFrame(default);

                // In the first frame, all tiles come from their edges, and in the second one from the atlas.
                renderer.ForgetTiles();
                var result = default(RenderResult);
                var first = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
                var after = target.Draw<uint>(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options));
                // A limit that only the whole frame reaches would make the pixels different. A slot that shows itself is missing in each frame, and a graph with much
                // to read has the same larger pixels in each one.
                Assert.AreEqual(new RenderResult
                {
                    OmittedBy = parts.HasFlag(RandomSceneParts.Slots) ? result.OmittedBy & RenderLimitKinds.Nesting : RenderLimitKinds.None,
                    ReducedBy = (parts & (RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops)) != 0 ? result.ReducedBy & RenderLimitKinds.LayerPixels : RenderLimitKinds.None,
                }, result);
                Assert.IsFalse(renderer.IsAtlasFull);
                if (before is not null && !area.IsEverything)
                {
                    partial++;
                    for (var i = 0; i < after.Length; i++)
                    {
                        var (y, x) = Math.DivRem(i, Width);
                        var isInArea = Contains(area, x, y);
                        inAreas += isInArea ? 1 : 0;
                        if (before[i] != after[i])
                        {
                            changed++;
                            Assert.IsTrue(isInArea, $"Scene {seed}, frame {frame}, {change}: pixel {x}, {y} is {after[i]:X8} after {before[i]:X8}, but not in {area}");
                        }
                    }
                }
                before = after;

                // A window that only draws what has changed since the image was shown.
                var image = images[frame % images.Length];
                var pixels = image.DrawOver<uint>(commands => windowRenderer.Render(commands, image.Framebuffer, recorder, options with { Area = areaOfImage }));
                CheckImage(first, after, pixels, $"Scene {seed}, frame {frame}, {change}, area {areaOfImage}");
            }
        }
        Console.WriteLine($"{partial} of 132 frames are partial. Of their pixels, {inAreas * 100.0 / partial / (Width * Height):F1} % are in the area, and {changed * 100.0 / partial / (Width * Height):F1} % change.");

        // The first mode that reaches out of its layer changes everything, and so does the first backdrop.
        var least = (parts & (RandomSceneParts.Modes | RandomSceneParts.LongPaths)) != 0 ? 30 : (parts & (RandomSceneParts.Backdrops | RandomSceneParts.LayerBackdrops)) != 0 ? 80 : 100;
        Assert.IsGreaterThan(least, partial);

        // One of the images of a window, which are shown in turns.
        GpuTarget CreateImage() => new(Width, Height, hasDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ClipsThatAreEmpty_ChangeTheirPixels(bool isOut, bool isPath)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var image = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var windowRenderer = new VulkanRenderer(GpuTarget.Device);
        var star = new PathBuilder().AddPolygon([new(0, 0), new(100, 40), new(0, 80), new(60, 0), new(60, 80)]).Build();
        var shapes = new[] { RectF64.Empty, new(20, 20, 70, 60) }
            .Select(rect => (Rect: rect, Path: rect.IsEmpty ? new PathBuilder().Build() : new PathBuilder().AddPolygon([rect.TopLeft, rect.TopRight, rect.BottomLeft]).Build())).ToArray();
        var (size, recorder, history) = (new Size32(Width, Height), new PictureRecorder(), new RedrawHistory());
        var options = new RenderOptions { Background = Colors.White };

        // The shape of the clip, whether a layer is open in it, and where another shape is that has nothing to do with the clip.
        (int Shape, bool IsInLayer, int Place)[] frames = [(0, false, 0), (0, false, 0), (0, false, 1), (1, false, 1), (1, false, 0), (0, false, 0), (0, true, 0), (0, true, 1), (1, true, 1), (0, true, 1)];
        var last = frames[0];
        for (var frame = 0; frame < frames.Length; frame++)
        {
            var now = frames[frame];
            recorder.Clear();
            recorder.Fill(star, Colors.Teal, Matrix3x2F64.CreateTranslation(130, 100 - now.Place * 90)); // A path has no numbers, so those of a wrong shape do not exist
            var (rect, path) = shapes[now.Shape];
            _ = (isOut, isPath) switch
            {
                (false, false) => recorder.Clip(rect),
                (false, true) => recorder.Clip(path),
                (true, false) => recorder.ClipOut(rect),
                (true, true) => recorder.ClipOut(path),
            };
            if (now.IsInLayer)
            {
                recorder.Layer(0.5f);
                recorder.Fill(star, Colors.Red, Matrix3x2F64.CreateTranslation(10, 10));
            }
            recorder.Fill(star, Colors.Red);

            history.Update(recorder, options);
            var area = history.GetArea(size, 1);
            history.EndFrame(default);
            if (frame > 0)
            {
                Assert.IsTrue(now != last || area.IsEmpty, $"Frame {frame}: {area}");
                if (now.Shape == 0 && last.Shape == 0 && now.IsInLayer == last.IsInLayer)
                {
                    for (var i = 0; i < area.Count; i++)
                    {
                        Assert.IsGreaterThanOrEqualTo(120, area[i].Left, $"Frame {frame}: nothing changes in the clip, but {area}");
                    }
                }
            }
            last = now;

            renderer.ForgetTiles();
            var first = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            var after = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            CheckImage(first, after, image.DrawOver<uint>(commands => windowRenderer.Render(commands, image.Framebuffer, recorder, options with { Area = area })), $"Frame {frame}, area {area}");
        }
    }

    // Some tiles of an image come from their edges, and others from the atlas, and nobody may see which. So both frames and the image have the same pixels.
    internal static void CheckImage(uint[] fromEdges, uint[] fromAtlas, uint[] image, string message, int width = Width)
    {
        Check(fromEdges, "the frame from the edges");
        Check(image, "the image");

        void Check(uint[] actual, string name)
        {
            var (count, most, text) = (0, 0, "");
            for (var i = 0; i < actual.Length; i++)
            {
                if (actual[i] != fromAtlas[i])
                {
                    count++;
                    if (GetSteps(actual[i], fromAtlas[i]) is var steps && steps > most)
                    {
                        (most, text) = (steps, $"pixel {i % width}, {i / width} is {actual[i]:X8} and not {fromAtlas[i]:X8}");
                    }
                }
            }
            Assert.AreEqual(0, count, $"{message}: {count} pixels of {name} are not those of the frame from the atlas, by up to {most} steps: {text}");
        }
    }

    // The largest difference of a color, in steps of 8 bits.
    private static int GetSteps(uint first, uint second)
    {
        var most = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            most = Math.Max(most, Math.Abs((int)((first >> shift) & 255) - (int)((second >> shift) & 255)));
        }
        return most;
    }

    internal static RenderOptions GetOptions(int seed) => (seed % 6) switch
    {
        0 => new() { Background = Colors.White },
        1 => new() { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb },
        2 => new() { Background = Colors.Teal, IsPrecise = true },
        3 => new() { Background = Colors.White, BlendSpace = BlendSpace.EncodedSrgb },
        4 => new() { Background = Colors.Gold.WithAlpha(0.5f), Transform = Matrix3x2F64.CreateScale(1.25) },
        _ => new() { Background = Colors.Black, Transform = Matrix3x2F64.CreateRotation(0.1), TextWeightCorrection = 0 },
    };

    internal static bool Contains(PixelArea area, int x, int y)
    {
        for (var i = 0; i < area.Count; i++)
        {
            if (area[i].Contains(new Point32(x, y)))
            {
                return true;
            }
        }
        return false;
    }
}
