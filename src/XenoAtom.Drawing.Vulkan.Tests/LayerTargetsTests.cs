using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the sizes and the memory of the textures of layers.</summary>
[TestClass]
[TestCategory("Part2")]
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
    [DataRow(1)]
    [DataRow(5)]
    public void Zoom_ReusesLayerPagesAfterTwoCycles(int steps)
    {
        var size = new Size32(3072, 2048);
        var plan = new LayerPlan();
        using var targets = new LayerTargets(GpuTarget.Device);
        Cycle();
        Cycle();
        var count = targets.Count;
        var bytes = AllocatedBytes.Count(static () => { }, Cycle);
        Assert.AreEqual(0L, bytes);
        Assert.AreEqual(count, targets.Count);

        void Cycle()
        {
            for (var i = 0; i < 500; i++)
            {
                var layer = ZoomSize(i);
                targets.BeginFrame();
                plan.Begin(size);
                // A layer alone, or a blur that halves it at each step.
                for (var step = steps - 1; step >= 0; step--)
                {
                    var pixels = new Size32(layer.Width >> step, layer.Height >> step);
                    Assert.IsTrue(plan.TryBeginLayer(pixels, 0, false, out var page, out _));
                    page.HasFilter = steps > 1;
                }
                for (var draw = 1; draw <= steps; draw++)
                {
                    plan.EndLayer(draw);
                }
                plan.Complete(steps + 1);
                Assert.IsTrue(targets.TryTakeAll(plan, size));
            }
        }
    }

    // From 10 % to 100 % and back, 250 frames each way.
    private static Size32 ZoomSize(int frame)
    {
        var scale = 0.1 + 0.9 * Math.Min(frame, 500 - frame) / 250;
        return new((int)Math.Round(3072 * scale), (int)Math.Round(2048 * scale));
    }

    [TestMethod]
    public void ABlurPastTheWindow_CanGrowInBothDirections()
    {
        var size = new Size32(192, 128);
        var plan = new LayerPlan();
        using var targets = new LayerTargets(GpuTarget.Device);
        for (var i = 0; i < 2; i++)
        {
            targets.BeginFrame();
            plan.Begin(size);
            Assert.IsTrue(plan.TryBeginLayer(new(192 + i, 129 + i), 0, false, out var page, out _));
            page.HasFilter = true;
            plan.EndLayer(1);
            plan.Complete(2);
            Assert.IsTrue(targets.TryTakeAll(plan, size));
            Assert.AreEqual(1, targets.Count);
            var texture = page.Target!.Texture;
            Assert.AreEqual(texture.Width, LayerTargets.GetExactLength(texture.Width));
            Assert.AreEqual(texture.Height, LayerTargets.GetExactLength(texture.Height));
        }
    }

    [TestMethod]
    public void Zoom_ReusesPlanePagesAfterTwoCycles()
    {
        using var planes = new PlaneTargets(GpuTarget.Device);
        Cycle();
        Cycle();
        var count = planes.Count;
        Assert.AreEqual(0L, AllocatedBytes.Count(static () => { }, Cycle));
        Assert.AreEqual(count, planes.Count);

        void Cycle()
        {
            for (var i = 0; i < 500; i++)
            {
                planes.BeginFrame();
                Assert.IsNotNull(planes.TryTake(ZoomSize(i), 2));
            }
        }
    }

    [TestMethod]
    public void SmallerFrames_ReleaseTheLargerPagesAfter600Frames()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        using var planes = new PlaneTargets(GpuTarget.Device);
        layers.BeginFrame();
        planes.BeginFrame();
        var small = new Size32(160, 160);
        var smallLayer = layers.TryTake(small, hasDepth: true)!;
        var smallPlane = planes.TryTake(small, 1)!;
        var layer = layers.TryTake(new(256, 256), hasDepth: true)!;
        var plane = planes.TryTake(new(256, 256), 1)!;
        for (var i = 0; i < 600; i++)
        {
            layers.BeginFrame();
            planes.BeginFrame();
            Assert.AreSame(smallLayer, layers.TryTake(small, hasDepth: true));
            Assert.AreSame(smallPlane, planes.TryTake(small, 1));
        }
        Assert.IsFalse(layer.Texture.IsDisposed || plane.ImageTexture.Texture.IsDisposed);
        layers.BeginFrame();
        planes.BeginFrame();
        Assert.IsTrue(layer.Texture.IsDisposed && plane.ImageTexture.Texture.IsDisposed);
        Assert.AreEqual(1, layers.Count);
        Assert.AreEqual(1, planes.Count);
    }

    [TestMethod]
    public void ALayerGrowingWithItsWindow_DoesNotKeepEverySize()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        var plan = new LayerPlan();
        for (var i = 0; i <= 48 + ListUse.FrameCount; i++)
        {
            var size = new Size32(768 + Math.Min(i, 47), 768);
            layers.BeginFrame();
            plan.Begin(size);
            Assert.IsTrue(plan.TryBeginLayer(size, 0, false, out _, out _));
            plan.EndLayer(1);
            plan.Complete(2);
            Assert.IsTrue(layers.TryTakeAll(plan, size));
            Assert.IsLessThanOrEqualTo(12, layers.Count);
        }
        Assert.AreEqual(1, layers.Count);
    }

    [TestMethod]
    public void ANewPage_KeepsIncompatibleSizesAndDepths()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        layers.BeginFrame();
        var wide = layers.TryTake(new(256, 112), hasDepth: false)!;
        var depth = layers.TryTake(new(128, 112), hasDepth: true)!;
        var tiny = layers.TryTake(new(48, 112), hasDepth: false)!;
        var exact = layers.TryTake(new(128, 128), hasDepth: false)!;
        for (var i = 0; i < 8; i++)
        {
            layers.BeginFrame();
        }
        layers.BeginFrame();
        Assert.IsNotNull(layers.TryTake(new(224, 224), hasDepth: false));
        Assert.IsFalse(wide.Texture.IsDisposed || depth.Texture.IsDisposed || tiny.Texture.IsDisposed || exact.Texture.IsDisposed);
    }

    [TestMethod]
    public void GrowthAndExpiry_KeepProtectedPages()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        using var planes = new PlaneTargets(GpuTarget.Device);
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        commands.Begin();
        layers.BeginFrame();
        planes.BeginFrame();
        var complete = layers.TryTake(new(128, 128), hasDepth: true)!;
        var read = planes.TryTake(new(128, 128), 1)!;
        read.ImageTexture.Readers.Add(commands.CurrentRecording);
        layers.BeginFrame(FrameExtent.Large);
        var large = layers.TryTake(new(160, 160), hasDepth: true)!;
        for (var i = 0; i <= ListUse.FrameCount; i++)
        {
            layers.BeginFrame(FrameExtent.Small);
            planes.BeginFrame();
            if (i == 9)
            {
                Assert.IsNotNull(layers.TryTake(new(192, 192), hasDepth: true));
                Assert.IsNotNull(planes.TryTake(new(192, 192), 1));
            }
        }
        Assert.IsFalse(complete.Texture.IsDisposed || large.Texture.IsDisposed || read.ImageTexture.Texture.IsDisposed);
        commands.Reset();
        planes.BeginFrame();
        Assert.IsTrue(read.ImageTexture.Texture.IsDisposed);
    }

    [TestMethod]
    public void FailedLayerAllocation_ReleasesOnlyOlderSpares()
    {
        using var device = new TrackedDevice();
        using var layers = new LayerTargets(device.Device);
        layers.BeginFrame();
        var old = layers.TryTake(new(16, 16), hasDepth: true)!;
        layers.BeginFrame();
        var complete = layers.TryTake(new(32, 32), hasDepth: true)!;
        layers.BeginFrame(FrameExtent.Large);
        var large = layers.TryTake(new(48, 48), hasDepth: true)!;
        layers.BeginFrame(FrameExtent.Small);
        var previous = layers.TryTake(new(64, 64), hasDepth: true)!;
        layers.BeginFrame(FrameExtent.Small);
        var current = layers.TryTake(new(80, 80), hasDepth: true)!;
        layers.Return(current);

        Assert.IsTrue(device.Fail(0, () => Assert.IsNull(layers.TryTake(new(128, 128), hasDepth: true))));
        Assert.IsTrue(old.Texture.IsDisposed);
        Assert.IsFalse(complete.Texture.IsDisposed || large.Texture.IsDisposed || previous.Texture.IsDisposed || current.Texture.IsDisposed);
    }

    [TestMethod]
    public void FailedPlaneAllocation_KeepsReadersAndRecentPages()
    {
        using var planes = new PlaneTargets(GpuTarget.Device);
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        commands.Begin();
        planes.BeginFrame();
        var old = planes.TryTake(new(16, 16), 1)!;
        var read = planes.TryTake(new(16, 16), 1)!;
        read.ImageTexture.Readers.Add(commands.CurrentRecording);
        planes.BeginFrame();
        var previous = planes.TryTake(new(32, 32), 1)!;
        planes.BeginFrame();

        // A 64 × 64 texture has at most seven levels.
        Assert.IsNull(planes.TryTake(new(64, 64), 8));
        Assert.IsTrue(old.ImageTexture.Texture.IsDisposed);
        Assert.IsFalse(read.ImageTexture.Texture.IsDisposed || previous.ImageTexture.Texture.IsDisposed);
        commands.Reset();
    }

    [TestMethod]
    public void TwoSimultaneousLayers_SettleAfterOneLargerPageReplacesBoth()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        Cycle();
        Assert.AreEqual(1, layers.Count);
        Cycle();
        Assert.AreEqual(2, layers.Count);
        Assert.AreEqual(0L, AllocatedBytes.Count(static () => { }, Cycle));
        Assert.AreEqual(2, layers.Count);

        void Cycle()
        {
            layers.BeginFrame();
            var first = layers.TryTake(new(128, 128), hasDepth: true);
            var second = layers.TryTake(new(129, 128), hasDepth: true);
            Assert.IsNotNull(first);
            Assert.IsNotNull(second);
            Assert.AreNotSame(first, second);
            for (var i = 0; i < 9; i++)
            {
                layers.BeginFrame();
            }
            Assert.IsNotNull(layers.TryTake(new(192, 192), hasDepth: true));
        }
    }

    [TestMethod]
    public void AByteBudgetCanDropTheOtherSizesOfAnAnimation()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        var small = layers.TryTake(new(128, 128), hasDepth: true)!;
        layers.Return(small);
        layers.BeginFrame();
        var large = layers.TryTake(new(192, 192), hasDepth: true)!;
        layers.Return(large);
        Assert.AreEqual(2, layers.Count);
        Assert.AreEqual(0L, layers.TrimTo(192 * 192 * 12));
        Assert.IsTrue(small.Texture.IsDisposed);
        Assert.AreSame(large, layers.TryTake(new(128, 128), hasDepth: true));
    }

    [TestMethod]
    public void WithoutTheTextureOfAResult_AllItsReadersAreLeftOut()
    {
        // A step reads it, and the target shows the step and the result. Another layer stays.
        var size = new Size32(64, 64);
        var plan = new LayerPlan();
        var images = new ImageBatches(4);
        using var targets = new LayerTargets(GpuTarget.Device);
        targets.BeginFrame();
        images.Begin();
        plan.Begin(size);
        var (filter, shown, other) = (plan.AddGroup(), plan.AddGroup(), plan.AddGroup());
        Assert.IsTrue(plan.TryBeginResult(new(16, 16), 0, isSeamless: false, [], out var resultPage, out _));
        var result = plan.EndResult(1);
        Assert.IsTrue(plan.TryBeginResult(new(16, 16), 1, isSeamless: false, [result], out var stepPage, out _));
        Show(1, resultPage, filter);
        plan.Read(result, 1);
        var step = plan.EndResult(2);
        Show(2, stepPage, filter);
        plan.Read(step, 2);
        Show(3, resultPage, shown);
        plan.Read(result, 3);
        Assert.IsTrue(plan.TryBeginLayer(new(16, 16), 4, isSeamless: false, out var otherPage, out _));
        plan.EndLayer(5);
        Show(5, otherPage, other);
        plan.Complete(6);
        Assert.IsTrue(targets.TryTakeAll(plan, size));

        resultPage.Target = null;
        var (paints, draws) = (new HashSet<int>(), new List<int>());
        images.RemoveLayersWithoutTarget(paints, draws);
        plan.LeaveOut(draws);
        CollectionAssert.AreEqual(new[] { 1, 3 }, draws);
        CollectionAssert.AreEquivalent(new[] { 1, 3 }, paints.ToArray());
        var count = 0;
        foreach (ref readonly var pass in plan.Passes)
        {
            foreach (ref readonly var use in plan.GetUses(pass))
            {
                Assert.AreEqual(use.Group != other, use.IsLeftOut, $"{use.FirstDraw}");
                count++;
            }
        }
        Assert.AreEqual(4, count);

        // Each draw has the paint with its number.
        void Show(int draw, LayerPage page, int group)
        {
            images.Add(draw, page, draw, 1);
            plan.AddUse(new() { Way = BlendWay.Filter, FirstDraw = draw, EndDraw = draw + 1, Group = group });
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
