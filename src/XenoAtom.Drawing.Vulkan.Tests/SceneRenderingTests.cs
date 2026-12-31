using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws the scenes of the benchmarks with the CPU and with the GPU, and compares the pixels.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class SceneRenderingTests
{
    private const int Width = 480;
    private const int Height = 320;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void EachScene_LooksTheSame(BlendSpace blendSpace)
    {
        // All of a scene, which makes everything in it small, and its middle in the size of the benchmarks.
        Matrix3x2F64[] places = [Matrix3x2F64.CreateScale((double)Width / Scene.Width), Matrix3x2F64.CreateTranslation((Width - Scene.Width) / 2, (Height - Scene.Height) / 2)];
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var failures = "";
        foreach (var scene in Scene.CreateAll())
        {
            var canvas = new RecorderCanvas();
            scene.Load(canvas);
            scene.Draw(canvas, default);
            var picture = canvas.Recorder.Finish();

            // Each renderer rounds a line at the borders of its own tiles. Where 16 samples decide, one that lies on the line can then be on its other side.
            // They decide where contours overlap, and at every edge of a seamless layer: there, 16 to 25 pixels differ, by up to 8 steps.
            var limit = scene.Name == "Seamless map" ? 40 : 15;
            foreach (var place in places)
            {
                // Without the pattern against bands, which only a target with 8 or 10 bits gets. Several shadows over each other add it several times.
                var options = new RenderOptions { Background = Colors.White, BlendSpace = blendSpace, Transform = place };
                var differences = BitmapRendererTests.Compare(target, renderer, picture, options, BitmapFormat.RgbaF16Linear);
                var line = $"{scene.Name}, {(place == places[0] ? "all of it" : "the middle")}: {differences.Count} pixels differ, {differences.LargeCount} by more than 5, {differences.Largest} at most, {differences.Message}";
                TestContext.WriteLine(line);
                failures += differences.Count > limit || differences.LargeCount > 5 ? line + "\n" : "";
            }
        }
        Assert.AreEqual("", failures);
    }
}
