using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares the pixels that change from one frame to the next with the ones that <see cref="RedrawHistory"/> finds.</summary>
[TestClass]
public sealed class RedrawRenderingTests
{
    private const int Width = 256;
    private const int Height = 192;

    // The images of a window, which are shown in turns.
    private const int ImageCount = 3;

    [TestMethod]
    [DataRow(RandomSceneParts.None, 12, false)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Shadows, 12, true)]
    [DataRow(RandomSceneParts.LongPaths, 12, true)]
    [DataRow(RandomSceneParts.LongPaths | RandomSceneParts.Clips | RandomSceneParts.Pictures, 12, false)]
    [DataRow(RandomSceneParts.Text | RandomSceneParts.Pictures, 12, false)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.Pictures, 12, true)]
    [DataRow(RandomSceneParts.Clips | RandomSceneParts.Shadows, 12, false)]
    [DataRow(RandomSceneParts.Layers | RandomSceneParts.Seamless, 10, true)]
    [DataRow(RandomSceneParts.Modes, 8, false)]
    [DataRow(RandomSceneParts.Filters | RandomSceneParts.Clips, 8, false)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Pictures, 10, true)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Filters | RandomSceneParts.Layers, 8, false)]
    [DataRow(RandomSceneParts.All, 6, false)]
    [DataRow(RandomSceneParts.All, 6, true)]
    public void OnlyPixelsInTheArea_Change(RandomSceneParts parts, int count, bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var windowRenderer = new VulkanRenderer(GpuTarget.Device);
        var images = Enumerable.Range(0, ImageCount).Select(_ => new GpuTarget(Width, Height, hasDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)).ToArray();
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
                var (area, areaOfImage) = (history.GetArea(size, 1), history.GetArea(size, frame < ImageCount ? 0 : ImageCount));
                history.EndFrame();

                // In the second frame, all tiles come from the atlas.
                target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
                var after = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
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
                var image = images[frame % ImageCount];
                var pixels = image.DrawOver<uint>(commands => windowRenderer.Render(commands, image.Framebuffer, recorder, options with { Area = areaOfImage }));
                var wrong = pixels.AsSpan().CommonPrefixLength(after);
                Assert.AreEqual(after.Length, wrong, $"Scene {seed}, frame {frame}, {change}: pixel {wrong % Width}, {wrong / Width} of the image is wrong, area {areaOfImage}");
            }
        }
        Array.ForEach(images, image => image.Dispose());
        Console.WriteLine($"{partial} of 132 frames are partial. Of their pixels, {inAreas * 100.0 / partial / (Width * Height):F1} % are in the area, and {changed * 100.0 / partial / (Width * Height):F1} % change.");

        // The first mode that reaches out of its layer changes everything, and so does the first backdrop.
        var least = (parts & (RandomSceneParts.Modes | RandomSceneParts.LongPaths)) != 0 ? 30 : (parts & RandomSceneParts.Backdrops) != 0 ? 80 : 100;
        Assert.IsGreaterThan(least, partial);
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
