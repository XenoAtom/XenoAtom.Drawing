using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;

namespace XenoAtom.Drawing.Gpu.Tests;

[TestClass]
[TestCategory("Part3")]
internal sealed class CacheBudgetTests
{
    private static readonly Rect32 s_view = new(0, 0, 160, 112);
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    public void DefaultSizesMatchTheMemoryTable()
    {
        Assert.AreEqual(256L << 20, new ImageCache(16384).WindowLimits.Budget);
        Assert.AreEqual(64 << 20, GpuRenderer.MaxKeptEdges * Unsafe.SizeOf<TileEdge>());
        var lastSlot = AtlasStore.GetPlace(AtlasStore.MaxCapacity - 1);
        Assert.AreEqual(16 << 20, (lastSlot.X + TileBuilder.TileSize) * (lastSlot.Y + TileBuilder.TileSize));
        Assert.AreEqual(32 << 20, FrameBuilder.MaxKeptGlyphs * Unsafe.SizeOf<GpuInstance>());
        Assert.AreEqual(32 << 20, CellLists.DefaultMaxEntries * Unsafe.SizeOf<GpuCellEntry>());
        Assert.AreEqual(3 << 20, EdgeStore.DefaultMinCapacity * Unsafe.SizeOf<TileEdge>() + AtlasStore.DefaultMinCapacity * TileBuilder.TileSize * TileBuilder.TileSize);
    }

    [TestMethod]
    public void DefaultTargetPoolsReclaimOldTexturesWhenGrowing()
    {
        using var working = new WorkingTargets(GpuTarget.Device);
        var oldest = working.Get(16, 16, LayerTargets.Format);
        for (uint i = 1; i < 4; i++)
        {
            working.Get(16 + i, 16, LayerTargets.Format);
        }
        Assert.IsFalse(oldest.Texture.IsDisposed);
        working.Get(20, 16, LayerTargets.Format);
        Assert.IsTrue(oldest.Texture.IsDisposed);

        using var layers = new LayerTargets(GpuTarget.Device);
        using var planes = new PlaneTargets(GpuTarget.Device);
        layers.BeginFrame();
        planes.BeginFrame();
        var layer = layers.TryTake(new(128, 128), hasDepth: false)!;
        var plane = planes.TryTake(new(128, 128), 1)!;
        for (var i = 0; i < 10; i++)
        {
            layers.BeginFrame();
            planes.BeginFrame();
        }
        // A smaller page cannot replace the old one.
        layers.TryTake(new(16, 16), hasDepth: false);
        planes.TryTake(new(16, 16), 1);
        Assert.IsFalse(layer.Texture.IsDisposed);
        Assert.IsFalse(plane.ImageTexture.Texture.IsDisposed);
        layers.BeginFrame();
        planes.BeginFrame();
        Assert.IsNotNull(layers.TryTake(new(192, 192), hasDepth: false));
        Assert.IsNotNull(planes.TryTake(new(192, 192), 1));
        Assert.IsTrue(layer.Texture.IsDisposed);
        Assert.IsTrue(plane.ImageTexture.Texture.IsDisposed);
    }

    [TestMethod]
    public void ShapeBudget_FreesSparePagesBeforeTheCurrentTiles()
    {
        var budget = (AtlasStore.IsSupported(GpuTarget.Device) ? 7L : 5L) << 20;
        using var target = new GpuTarget(s_view.Width, s_view.Height, hasDepth: true);
        using var renderer = new GpuRenderer(GpuTarget.Device, new CacheBudgets { Shapes = budget });
        using var other = new GpuRenderer(GpuTarget.Device);
        // Keep three recordings that read different buffers, and submit them at the end. The fourth buffer is current.
        using var first = GpuTarget.Device.CreateCommandBuffer();
        using var second = GpuTarget.Device.CreateCommandBuffer();
        using var third = GpuTarget.Device.CreateCommandBuffer();
        var recordings = new[] { first, second, third };
        var expected = new Vector4[recordings.Length][];
        for (var i = 0; i < recordings.Length; i++)
        {
            var picture = Triangle(40 + i * 30);
            expected[i] = target.Draw(commands => Draw(other, target, commands, picture));
            target.Record(recordings[i], commands => Draw(renderer, target, commands, picture));
            renderer.ForgetTiles();
        }
        Assert.IsGreaterThan(budget, renderer.CachedShapeBytes);
        var fourth = Triangle(130);
        target.Draw(commands => Draw(renderer, target, commands, fourth));
        Assert.IsLessThanOrEqualTo(budget, renderer.CachedShapeBytes);
        Assert.IsGreaterThan(0, renderer.TileCount);
        for (var i = 0; i < recordings.Length; i++)
        {
            CollectionAssert.AreEqual(expected[i], target.Submit<Vector4>(recordings[i]));
        }

        static void Draw(GpuRenderer renderer, GpuTarget target, CommandBuffer commands, Picture picture) => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, s_options).IsComplete);

        static Picture Triangle(int right)
        {
            var recorder = new PictureRecorder();
            recorder.Fill(new PathBuilder().AddPolygon(new(5, 5), new(right, 30), new(20, 90)).Build(), Colors.Teal);
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void SpareTargetsCountSharedDepthOnceAndIncludePlaneLevels()
    {
        using var layers = new LayerTargets(GpuTarget.Device);
        var first = layers.TryTake(new(128, 128), hasDepth: true)!;
        var second = layers.TryTake(new(128, 128), hasDepth: true)!;
        layers.Return(first);
        layers.Return(second);
        const long pixels = 128 * 128;
        var depth = GpuBackend.HasDepthMemory(first.Framebuffer.DepthTarget!.Value.Target) ? pixels * 4 : 0;
        Assert.AreEqual(0L, layers.TrimTo(pixels * (8 + 8) + depth));
        Assert.AreEqual(2, layers.Count);
        Assert.AreEqual(0L, layers.TrimTo(pixels * 8 + depth));
        Assert.AreEqual(1, layers.Count);
        Assert.AreSame(second, layers.TryTake(new(128, 128), hasDepth: true));
        using (var commands = GpuTarget.Device.CreateCommandBuffer())
        using (var renderer = new GpuRenderer(GpuTarget.Device))
        {
            commands.Begin();
            Assert.AreEqual(default(RenderResult), renderer.Render(commands, second.Framebuffer, new PictureRecorder(), s_options));
            commands.End();
            GpuTarget.Device.Submit(commands).Wait();
        }
        layers.Return(second);
        layers.TrimTo(pixels * 8 + depth - 1);
        Assert.AreEqual(0, layers.Count);

        using var planes = new PlaneTargets(GpuTarget.Device);
        var page = planes.TryTake(new(128, 128), 2)!;
        var bytes = ImageLevels.GetBytes(page.ImageTexture.Size, page.ImageTexture.Levels, isFloat: true);
        Assert.IsGreaterThan(pixels * 8, bytes);
        Assert.AreEqual(0L, planes.TrimTo(bytes));
        Assert.AreSame(page, planes.TryTake(new(128, 128), 2));
        planes.TrimTo(bytes - 1);
        Assert.IsTrue(page.ImageTexture.Texture.IsDisposed);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(1L)]
    [DataRow(65536L)]
    [DataRow(long.MaxValue)]
    public void RebuildingTheCachesPreservesPixelsAndRecordings(long bytes)
    {
        var budgets = new CacheBudgets { Images = bytes, Layers = bytes, Shapes = bytes };
        var picture = CreatePicture();
        var normal = new BitmapRenderer();
        var bitmap = new WritableBitmap(s_view.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var result = normal.Render(bitmap, picture, s_options);
        Assert.AreEqual(default(RenderResult), result);
        var expected = bitmap.ToBitmap().Pixels.ToArray();
        var cpu = new BitmapRenderer(budgets);
        using var target = new GpuTarget(s_view.Width, s_view.Height, format: PixelFormat.B8_G8_R8_A8_UNorm);
        using var reference = RendererPool.Rent(out var other);
        var gpuResult = default(RenderResult);
        var gpuExpected = target.Draw<uint>(commands => gpuResult = other.Render(commands, target.Framebuffer, picture, s_options));
        Assert.AreEqual(default(RenderResult), gpuResult);
        Assert.IsTrue(other.ImageCache.Pages.Any(page => page.Window is not null));
        Assert.IsGreaterThan(0L, other.CachedShapeBytes);
        Assert.IsGreaterThan(0, other.LayerTargetCount);
        using var gpu = new GpuRenderer(GpuTarget.Device, budgets) { HasExactPipelines = true };
        Assert.AreEqual(other.ImageCache.WindowLimits, gpu.ImageCache.WindowLimits);
        using var kept = GpuTarget.Device.CreateCommandBuffer();
        target.Record(kept, Draw);
        for (var i = 0; i < 3; i++)
        {
            if (i == 2)
            {
                gpu.Trim();
                cpu.Trim();
            }
            CollectionAssert.AreEqual(gpuExpected, target.Draw<uint>(Draw));
            Assert.AreEqual(result, cpu.Render(bitmap, picture, s_options));
            Assert.IsTrue(bitmap.ToBitmap().Pixels.SequenceEqual(expected));
            Assert.IsLessThanOrEqualTo(bytes, gpu.ImageCache.Bytes);
            Assert.IsLessThanOrEqualTo(bytes, gpu.CachedShapeBytes);
            Assert.IsLessThanOrEqualTo(bytes, cpu.CachedImageBytes);
            Assert.IsLessThanOrEqualTo(bytes, cpu.CachedLayerBytes);
            Assert.IsLessThanOrEqualTo(bytes, cpu.CachedShapeBytes);
            if (bytes <= 1)
            {
                Assert.AreEqual(0, gpu.LayerTargetCount);
                Assert.AreEqual(0, gpu.TileCount);
                Assert.AreEqual(0, gpu.AtlasTaken);
            }
            else if (bytes == long.MaxValue)
            {
                Assert.IsGreaterThan(0L, gpu.ImageCache.Bytes);
                Assert.IsGreaterThan(0L, gpu.CachedShapeBytes);
                Assert.IsGreaterThan(0, gpu.LayerTargetCount);
            }
        }
        var moved = s_options with { Transform = Matrix3x2F64.CreateTranslation(9, 3) };
        var changed = target.Draw<uint>(commands => gpu.Render(commands, target.Framebuffer, picture, moved));
        Assert.IsFalse(gpuExpected.AsSpan().SequenceEqual(changed));
        CollectionAssert.AreEqual(gpuExpected, target.Submit<uint>(kept));

        void Draw(CommandBuffer commands) => Assert.AreEqual(gpuResult, gpu.Render(commands, target.Framebuffer, picture, s_options));
    }

    [TestMethod]
    public void OnlyTheConfiguredCacheDropsItsContents()
    {
        using var target = new GpuTarget(s_view.Width, s_view.Height);
        var picture = CreatePicture();
        var bitmap = new WritableBitmap(s_view.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        foreach (var budgets in new CacheBudgets[] { new() { Images = 0 }, new() { Shapes = 0 }, new() { Layers = 0 } })
        {
            var cpu = new BitmapRenderer(budgets);
            Assert.AreEqual(default(RenderResult), cpu.Render(bitmap, picture, s_options));
            Assert.AreEqual(budgets.Images is null, cpu.CachedImageBytes > 0);
            Assert.AreEqual(budgets.Shapes is null, cpu.CachedShapeBytes > 0);
            Assert.AreEqual(budgets.Layers is null, cpu.CachedLayerBytes > 0);

            using var gpu = new GpuRenderer(GpuTarget.Device, budgets);
            target.Draw(commands => Assert.AreEqual(default(RenderResult), gpu.Render(commands, target.Framebuffer, picture, s_options)));
            Assert.AreEqual(budgets.Images is null, gpu.ImageCache.Bytes > 0);
            Assert.AreEqual(budgets.Shapes is null, gpu.CachedShapeBytes > 0);
            Assert.AreEqual(budgets.Layers is null, gpu.LayerTargetCount > 0);
        }
    }

    [TestMethod]
    public void TilesCanUseTheWholeShapeBudget()
    {
        using var target = new GpuTarget(s_view.Width, s_view.Height);
        var recorder = new PictureRecorder();
        recorder.Fill(new PathBuilder().AddPolygon(new(1, 1), new(8, 14), new(15, 2)).Build(), Colors.Teal);
        var picture = recorder.Finish();
        using var normal = new GpuRenderer(GpuTarget.Device);
        Draw(normal);
        var first = normal.CachedShapeBytes;
        Draw(normal); // A tile that comes back can also have a place in the atlas.
        var budget = normal.CachedShapeBytes;
        Assert.IsGreaterThan(4 * (budget / 13), first);
        using var renderer = new GpuRenderer(GpuTarget.Device, new CacheBudgets { Shapes = budget });
        Draw(renderer);
        Assert.IsGreaterThan(0, renderer.NewEdgeCount);
        Assert.AreEqual(first, renderer.CachedShapeBytes);
        Draw(renderer);
        Assert.AreEqual(0, renderer.NewEdgeCount);
        Assert.AreEqual(1, renderer.TileCount);
        Assert.AreEqual(budget, renderer.CachedShapeBytes);

        using var smaller = new GpuRenderer(GpuTarget.Device, new CacheBudgets { Shapes = first - 1 });
        Draw(smaller);
        Assert.AreEqual(0, smaller.TileCount);

        void Draw(GpuRenderer gpu)
            => target.Draw(commands => Assert.AreEqual(default(RenderResult), gpu.Render(commands, target.Framebuffer, picture, s_options)));
    }

    [TestMethod]
    public void OnlyOneOfManySmallTexturesFitsAfterTheDraw()
    {
        var cache = new ImageCache(16384, retainedBytes: 4);
        for (var frame = 0; frame < 3; frame++)
        {
            cache.BeginFrame();
            for (var i = 0; i < 4096; i++)
            {
                var image = new WritableBitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
                cache.GetImage(image, isFloat: false, isLive: true);
            }
            cache.EndFrame();
            Assert.IsGreaterThanOrEqualTo(4096, cache.Count);
            cache.TrimToBudget();
            Assert.AreEqual(1, cache.Count);
            Assert.AreEqual(4L, cache.Bytes);
            Assert.AreEqual(cache.TopFrame, cache.Pages[0].LastUse);
            ImageStore.DisposeOldPages(cache);
        }
    }

    [TestMethod]
    public void TheFrameAfterAFailureDrawsCorrectlyAndAppliesTheBudgets()
    {
        var device = GpuTarget.Device;
        using var target = new GpuTarget(s_view.Width, s_view.Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        var framebuffer = target.Framebuffer;
        var texture = framebuffer.ColorTargets[0].Target;
        var commands = target.Commands;
        using var renderer = new GpuRenderer(device, new CacheBudgets { Images = 0, Shapes = 0, Layers = 0 }) { HasExactPipelines = true };
        var picture = CreatePicture();
        var recorder = new PictureRecorder();
        recorder.Draw(picture);
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), new RectF64(0, 0, 10, 10));
        commands.Begin();
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, recorder, s_options));
        commands.End();
        commands.Reset();

        using var reference = RendererPool.Rent(out var other);
        var expected = target.Draw<uint>(c => other.Render(c, target.Framebuffer, picture, s_options));
        var actual = target.Draw<uint>(c => Assert.AreEqual(default(RenderResult), renderer.Render(c, target.Framebuffer, picture, s_options)));
        CollectionAssert.AreEqual(expected, actual);
        Assert.AreEqual(0L, renderer.ImageCache.Bytes);
        Assert.AreEqual(0, renderer.LayerTargetCount);
        Assert.AreEqual(0L, renderer.CachedShapeBytes);
    }

    [TestMethod]
    public void ASecondFrameCanFinishOnlyIfItKeptTheClipGrids()
    {
        // 256 grids of 128 by 128 tiles reach the limit on new cells. The last clip needs one more grid.
        const int side = 2048;
        var recorder = new PictureRecorder();
        for (var i = 0; i <= 256; i++)
        {
            var path = new PathBuilder().AddPolygon(new(i / 512.0, 0), new(side, 0), new(side, side)).Build();
            using var clip = recorder.Clip(path);
            recorder.FillRect(new(side - 32, 8, side - 8, 24), i == 256 ? Colors.Blue : Colors.Red);
        }
        var picture = recorder.Finish();
        using var target = new GpuTarget(side, side, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var normal = new GpuRenderer(GpuTarget.Device);
        var first = Draw(normal, out var missing);
        Assert.AreEqual(RenderLimitKinds.Shapes, missing.OmittedBy);
        var second = Draw(normal, out var complete);
        Assert.IsTrue(complete.IsComplete);
        Assert.AreNotEqual(first[16 * side + side - 16], second[16 * side + side - 16]);

        foreach (var bytes in new[] { 0L, 1L })
        {
            using var tiny = new GpuRenderer(GpuTarget.Device, new CacheBudgets { Shapes = bytes });
            for (var frame = 0; frame < 10; frame++)
            {
                var pixels = Draw(tiny, out var result);
                Assert.AreEqual(missing, result);
                Assert.IsTrue(first.AsSpan().SequenceEqual(pixels));
                Assert.AreEqual(0L, tiny.CachedShapeBytes);
                Assert.AreEqual(0, tiny.TileCount);
                Assert.AreEqual(EdgeStore.DefaultMinCapacity, tiny.EdgeCapacity);
            }
        }

        uint[] Draw(GpuRenderer renderer, out RenderResult result)
        {
            var drawn = default(RenderResult);
            var pixels = target.Draw<uint>(commands => drawn = renderer.Render(commands, target.Framebuffer, picture, s_options));
            target.Commands.Reset();
            result = drawn;
            return pixels;
        }
    }

    [TestMethod]
    public void AZeroLayerBudgetReleasesTheConversionTarget()
    {
        const int width = 1024, height = 768;
        using var target = new GpuTarget(width, height, format: PixelFormat.B8_G8_R8_A8_UNorm);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 42, 42), Colors.Teal);
        var picture = recorder.Finish();
        using var conversion = new WorkingTarget(GpuTarget.Device, width, height, PixelFormat.R16_G16_B16_A16_Float);
        var bytes = WorkingTarget.GetBytes([conversion]);
        Assert.IsGreaterThanOrEqualTo(bytes, Retained(bytes));
        Assert.IsLessThan(bytes, Retained(bytes - 1));
        Assert.IsLessThan(bytes, Retained(0));

        long Retained(long budget)
        {
            using var renderer = new GpuRenderer(GpuTarget.Device, new CacheBudgets { Layers = budget });
            target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
            target.Commands.Reset();
            var before = Used();
            renderer.Trim();
            return before - Used();
        }

        static long Used()
        {
            GpuTarget.Device.WaitForIdle();
            return (long)GpuTarget.Device.GetMemoryStatistics().UsedBytes;
        }
    }

    [TestMethod]
    public void DefaultBudgetsKeepSteadyFramesAllocationFree()
    {
        using var renderer = new GpuRenderer(GpuTarget.Device, new CacheBudgets()) { HasExactPipelines = true };
        using var target = new GpuTarget(s_view.Width, s_view.Height);
        var picture = CreatePicture();
        Draw();
        Assert.AreEqual(0L, AllocatedBytes.Count(Draw, Draw));

        void Draw()
        {
            for (var i = 0; i < 4; i++)
            {
                target.Commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(target.Commands, target.Framebuffer, picture, s_options);
                target.Commands.End();
                GpuTarget.Device.Submit(target.Commands).Wait();
            }
        }
    }

    private static Picture CreatePicture()
    {
        var recorder = new PictureRecorder();
        var random = new Random(19);
        var path = new PathBuilder().AddPolygon(new(5, 5), new(34, 41), new(51, 8)).Build();
        recorder.Fill(path, Colors.Gold);
        var image = new PictureImage(recorder.Finish(), s_view, s_view.Size);
        var large = TestImages.CreateRandom(random, new(65535, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        recorder.DrawImage(large, new(0, 0, 160, 32), new ImageOptions { Source = new RectF64(32733, 0, 32893, 32) });
        var photo = TestImages.CreateRandom(random, new(96, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var map = TestImages.CreateRandom(random, new(48, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var channel = new GainMapChannel { MinStops = -1, MaxStops = 2, Gamma = 1.5, BaseOffset = 0.01, AlternateOffset = 0.01 };
        var gainMap = new GainMapImage(photo, map, new() { Red = channel, Green = channel, Blue = channel, BaseHeadroom = 4, AlternateHeadroom = 1 });
        recorder.DrawImage(gainMap, new(95, 55, 143, 87), new ImageOptions { MaxHeadroom = 1 });
        recorder.DrawImage(image, new(50, 37, 130, 93));
        var font = new InventedFont(Colors.Teal)
            .Add(1, new PathBuilder().AddEllipse(new(50, 0, 450, 540)).Build())
            .Add(2, new InventedFont.Shape(1, new InventedFont.Solid(0, 1)));
        recorder.DrawGlyphs(new GlyphRun(font, 20, [1u, 2u], [new(10, 52), new(25, 52)]), Colors.Blue);
        recorder.DrawGlyphs(new GlyphRun(font, 90, [1u], [new(52, 104)]), Colors.Coral);
        using (recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            recorder.Fill(path, Colors.Red);
        }
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            recorder.Fill(path, Colors.Blue, Matrix3x2F64.CreateTranslation(79, 10));
        }
        recorder.Draw(ExpensivePictures.Find("planes")!.Create(1, s_view.Size));
        return recorder.Finish();
    }
}
