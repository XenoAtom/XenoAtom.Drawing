using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the sizes and the memory of the textures of layers.</summary>
[TestClass]
public sealed class LayerTargetsTests
{
    [TestMethod]
    public void ExactLength_IsTheNextSumOfTwoPowersOfTwo()
    {
        var next = 0u;
        for (var length = 1u << 14; length > 0; length--)
        {
            next = BitOperations.PopCount(length) <= 2 ? length : next;
            Assert.AreEqual(next, LayerTargets.GetExactLength(length), $"{length}");
        }
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 1000)]
    public void SmallLayerPages_ReuseTheirRoundedTextures(int width, int height)
    {
        var size = new Size32(1920, 1080);
        var plan = new LayerPlan();
        using var targets = new LayerTargets(GpuTarget.Device);
        for (var i = 0; i < 3; i++)
        {
            targets.BeginFrame();
            plan.Begin(size);
            Assert.IsTrue(plan.TryBeginLayer(new(width, height), 0, false, out _, out _));
            plan.EndLayer(1);
            plan.Complete(2);
            Assert.IsTrue(targets.TryTakeAll(plan, size));
            Assert.AreEqual(1, targets.Count);
        }
    }

    [TestMethod]
    public void TargetsWithTheSameSize_ShareADepth()
    {
        // As pages do, each one clears it. It lives as long as one of them.
        using var target = new GpuTarget(16, 16);
        var first = new WorkingTarget(GpuTarget.Device, 32, 16, PixelFormat.R16_G16_B16_A16_Float);
        var second = new WorkingTarget(GpuTarget.Device, 32, 16, PixelFormat.R16_G16_B16_A16_Float, sibling: first);
        var depth = first.Framebuffer.DepthTarget!.Value.Target;
        Assert.AreSame(depth, second.Framebuffer.DepthTarget!.Value.Target);
        Assert.AreNotSame(first.Texture, second.Texture);
        target.Draw<uint>(commands =>
        {
            Clear(commands, first);
            Clear(commands, second);
            Clear(commands, first);
        });
        first.Dispose();
        Assert.IsFalse(depth.IsDisposed);
        target.Draw<uint>(commands => Clear(commands, second));
        second.Dispose();
        Assert.IsTrue(depth.IsDisposed);

        static void Clear(CommandBuffer commands, WorkingTarget target)
        {
            commands.SetFramebuffer(target.Framebuffer);
            commands.ClearColorTarget(0, RgbaFloat.Red);
            commands.ClearDepthStencil(0);
        }
    }

    [TestMethod]
    public void PlacesInAnExactLength_StayTheSameAfterADivision()
    {
        // Filter.glsl reads at multiples of 1/1024 of a pixel.
        var random = new RandomNumbers(1);
        for (var length = 1u; length <= 1 << 13; length = LayerTargets.GetExactLength(length + 1))
        {
            Assert.AreEqual(0, CountErrors(length), $"{length}");
        }
        Assert.IsGreaterThan(100, CountErrors(112));
        Assert.IsGreaterThan(100, CountErrors(1080));

        int CountErrors(uint length)
        {
            var count = 0;
            for (var i = 0; i < 20_000; i++)
            {
                var place = random.NextInt((int)length * 1024) / 1024f;
                var share = place / length;
                count += share * length == place ? 0 : 1;
            }
            return count;
        }
    }
}
