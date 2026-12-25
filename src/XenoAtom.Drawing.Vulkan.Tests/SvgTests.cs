using XenoAtom.Drawing.Testing.Svg;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws the test suite of resvg, and compares it with the pictures of resvg.</summary>
[TestClass]
public sealed class SvgTests
{
    [TestMethod]
    public void Suite_AgreesWithResvg()
    {
        GpuTarget? target = null;
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        // XENOATOM_DRAWING_SVG_OUTPUT is a folder for all results and for pictures of what differs
        var results = SvgSuite.Run((picture, size) =>
        {
            target ??= new(size.Width, size.Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm);
            return target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, picture, new() { BlendSpace = BlendSpace.EncodedSrgb }));
        }, Environment.GetEnvironmentVariable("XENOATOM_DRAWING_SVG_OUTPUT"));
        target?.Dispose();

        Assert.AreEqual("", string.Join(Environment.NewLine, results.Where(result => result.Outcome == SvgOutcome.Different).Select(result => $"{result.Name}: {result.Text}")));

        // Without the counts, nobody would see that the reader gives up a file
        int Count(SvgOutcome outcome) => results.Count(result => result.Outcome == outcome);
        Assert.AreEqual((583, 13, 377, 211), (Count(SvgOutcome.Same), Count(SvgOutcome.Explained), Count(SvgOutcome.Waiting), Count(SvgOutcome.NotSupported)));
    }
}
