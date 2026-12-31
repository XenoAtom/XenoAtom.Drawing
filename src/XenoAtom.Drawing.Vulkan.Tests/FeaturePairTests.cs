using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Draws random scenes that have two features together, for each pair of them. Both renderers have to give the same picture, and a part of a frame the
/// pixels of the whole one.
/// </summary>
[TestClass]
public sealed class FeaturePairTests
{
    // A small target, because there are many scenes.
    private const int Width = 128;
    private const int Height = 96;
    private const int ScenesOfPair = 6;

    // How many pixels of a scene can differ by more than one step of 8 bits, and by how much. A GPU rounds in another order, so a place that is nearly between
    // two samples or between two pixels of an image can go to the other one: see SingleShapesWithOverlaps_DifferInFewPixels and RandomImages_LookTheSame.
    // On an Apple M4 Pro, 42 of the original 546 scenes have such pixels, mostly one by a few steps. The most are 8, and the largest difference is 22,
    // with a color matrix that makes the alpha from the color.
    internal const int MaxDifferentPixels = 16;
    internal const int MaxDifference = 32;

    // Each test has some of the pairs. So the processes of the CI can share them.
    private const int TestCount = 5;

    // An option of the frame, beside what a scene can have.
    private const RandomSceneParts IsPrecise = (RandomSceneParts)(1 << 30);

    private static readonly Size32 s_size = new(Width, Height);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("Part1")]
    public void Pairs1() => CheckPairs(0);

    [TestMethod]
    [TestCategory("Part2")]
    public void Pairs2() => CheckPairs(1);

    [TestMethod]
    [TestCategory("Part3")]
    public void Pairs3() => CheckPairs(2);

    [TestMethod]
    [TestCategory("Part4")]
    public void Pairs4() => CheckPairs(3);

    [TestMethod]
    [TestCategory("Part5")]
    public void Pairs5() => CheckPairs(4);

    private void CheckPairs(int test)
    {
        // The target of whole frames, and the image of a window that only gets what has changed.
        using var linear = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var linearImage = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var encoded = new GpuTarget(Width, Height, hasDepth: false, PixelFormat.B8_G8_R8_A8_UNorm);
        using var encodedImage = new GpuTarget(Width, Height, hasDepth: false, PixelFormat.B8_G8_R8_A8_UNorm);
        using var floats = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var bytes = (long)(test & 1);
        var budgets = new CacheBudgets { Images = bytes, Layers = bytes, Shapes = bytes };
        using var tiny = new VulkanRenderer(GpuTarget.Device, budgets) { HasExactPipelines = true };
        // Slots are not one of them, because they are empty until many changes fill them: see RedrawRenderingTests.
        RandomSceneParts[] features =
        [
            .. Enum.GetValues<RandomSceneParts>().Where(static part => BitOperations.IsPow2((int)part) && RandomSceneParts.All.HasFlag(part)),
            IsPrecise, RandomSceneParts.TextLooks, RandomSceneParts.FilterGraphs, RandomSceneParts.LayerBackdrops, RandomSceneParts.LayerSpaces,
        ];
        RandomSceneParts[] pairs = [.. from first in features from second in features where first <= second select first | second];
        for (var i = test; i < pairs.Length; i += TestCount)
        {
            var parts = pairs[i] & ~IsPrecise;
            var options = new RenderOptions { Background = Color.FromSrgb(142, 183, 179), IsPrecise = pairs[i].HasFlag(IsPrecise) };
            var name = options.IsPrecise ? $"IsPrecise, {parts}" : $"{parts}";
            for (int seed = 0, count = 0; count < ScenesOfPair; seed++)
            {
                Assert.IsLessThan(1000, seed, name);
                var scene = new RandomScene(seed, s_size, 10, parts);
                if (!scene.Used.HasFlag(parts)) // Also a layer, if it has a filter, for example
                {
                    continue;
                }
                options = options with { BlendSpace = count % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb, Transform = count % 3 == 2 ? Matrix3x2F64.CreateRotation(0.1) : Matrix3x2F64.Identity };

                // A gray text is only something else in a frame with colors at the edges. In EncodedSrgb, the GPU draws into another image first, and never has them.
                var hasColors = parts.HasFlag(RandomSceneParts.TextLooks) && options.BlendSpace == BlendSpace.Linear;
                options = options with { SubpixelOrder = hasColors ? SubpixelOrder.Rgb : SubpixelOrder.None };
                var message = $"{name}, seed {seed}";
                var recorder = new PictureRecorder();
                scene.Record(recorder);
                var pixels = encoded.Draw<uint>(commands => renderer.Render(commands, encoded.Framebuffer, recorder, options));
                if (!pixels.AsSpan().ContainsAnyExcept(pixels[0]))
                {
                    continue; // It shows nothing, so it tests nothing
                }
                count++;
                if (count == 1)
                {
                    var rebuilt = encoded.Draw<uint>(commands => tiny.Render(commands, encoded.Framebuffer, recorder, options));
                    CollectionAssert.AreEqual(pixels, rebuilt, message);
                }
                // A path clip makes a whole glyph gray on the GPU and only the cells it cuts on the CPU. CheckParts still tests the colors of each renderer.
                var comparison = scene.Used.HasFlag(RandomSceneParts.Clips) ? options with { SubpixelOrder = SubpixelOrder.None } : options;
                var picture = recorder.Finish();
                // Check the recordings and CPU on every seed, Vulkan once per pair.
                PictureReplayTests.Check(picture, s_size, count == 1 ? floats : null, renderer, options, message);
                var (differentCount, largest, text) = BitmapRendererTests.Compare(floats, renderer, picture, comparison, BitmapFormat.RgbaF16Linear);
                if (differentCount > 0)
                {
                    message += $": {differentCount} pixels differ by more than 1, {largest} at most: {text}";
                    TestContext.WriteLine(message);
                }
                Assert.IsLessThanOrEqualTo(MaxDifferentPixels, differentCount, message);
                Assert.IsLessThanOrEqualTo(MaxDifference, largest, message);
                CheckParts(renderer, budgets, options.BlendSpace == BlendSpace.Linear ? linear : encoded, options.BlendSpace == BlendSpace.Linear ? linearImage : encodedImage, scene, options, message);
            }
        }
    }

    // Two frames with a change between them. In each one, the image gets what the history finds, and then any part again.
    private static void CheckParts(VulkanRenderer renderer, in CacheBudgets budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, string message)
    {
        const int stride = Width * 4;
        var (random, recorder, history) = (new Random(1), new PictureRecorder(), new RedrawHistory());
        var (bitmapRenderer, bitmapWindowRenderer, whole, bitmap) = (new BitmapRenderer(), new BitmapRenderer(budgets), new byte[stride * Height], new byte[stride * Height]);
        for (var frame = 0; frame < 2; frame++)
        {
            if (frame > 0)
            {
                message += $", {scene.Change()}";
            }
            recorder.Clear();
            scene.Record(recorder);
            history.Update(recorder, options);
            var changed = history.GetArea(s_size, frame);
            history.EndFrame(default);

            // First all tiles come from their edges, and then from the atlas.
            var result = default(RenderResult);
            renderer.ForgetTiles();
            var first = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            var second = target.Draw<uint>(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options));

            // A graph that can read far beyond such a small target has larger pixels, in both renderers.
            var expected = new RenderResult { ReducedBy = (scene.Used & (RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops)) != 0 ? result.ReducedBy & RenderLimitKinds.LayerPixels : RenderLimitKinds.None };
            Assert.AreEqual(expected, result, message);
            Assert.AreEqual(expected, Draw(bitmapRenderer, whole, PixelArea.Everything), $"{message}, without a GPU");
            foreach (var area in (PixelArea[])[changed, new Rect32(random.Next(Width / 2), random.Next(Height / 2), random.Next(Width / 2, Width), random.Next(Height / 2, Height))])
            {
                var pixels = image.DrawOver<uint>(commands => renderer.Render(commands, image.Framebuffer, recorder, options with { Area = area }));
                RedrawRenderingTests.CheckImage(first, second, pixels, $"{message}, area {area}", Width);
                Draw(bitmapWindowRenderer, bitmap, area);
                Assert.AreEqual(-1, whole.AsSpan().CommonPrefixLength(bitmap) is var same && same < whole.Length ? same / 4 : -1, $"{message}, area {area}, without a GPU");
                renderer.ForgetTiles(); // The tiles of the first area come from the atlas, and the ones of the second from their edges
            }
        }

        RenderResult Draw(BitmapRenderer renderer, byte[] pixels, PixelArea area)
            => renderer.Render(new BitmapSpan(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels, stride), recorder, options with { Area = area });
    }
}
