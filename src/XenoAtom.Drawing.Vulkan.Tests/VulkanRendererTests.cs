using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The public methods of the renderer. What they draw is tested in the other classes.</summary>
[TestClass]
public sealed class VulkanRendererTests
{
    [TestMethod]
    public void Render_WithoutOptions_IsTheDefault()
    {
        using var target = new GpuTarget(32, 16);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new RectF64(2, 1, 28, 14), Colors.Orange);
        var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        CollectionAssert.AreEqual(expected, target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder)));
        var picture = recorder.Finish();
        CollectionAssert.AreEqual(expected, target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture)));
        Assert.AreNotEqual(Vector4.Zero, expected[8 * 32 + 16]);
    }
}
