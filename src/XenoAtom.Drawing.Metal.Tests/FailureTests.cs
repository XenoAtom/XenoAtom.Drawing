using System.Diagnostics;
using System.Runtime.CompilerServices;
using Pomme;
using static Pomme.Foundation;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests what the application gets to know when the GPU cannot complete a command buffer.</summary>
/// <remarks>The error is a real one: a pass of the application has more triangles than the GPU can collect for a depth without memory.</remarks>
[TestClass]
[TestCategory("Part2")]
internal sealed unsafe class FailureTests
{
    private const int Width = 160;
    private const int Height = 120;
    private const int TooManyTriangles = 20_000_000;

    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    private static MTLDeviceProtocol Native => GpuDevice.Instance.Native;

    /// <summary>Skips the test where there is no Metal, before it creates an object of macOS.</summary>
    [TestInitialize]
    public void Initialize() => _ = Native;

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AFailedCommandBuffer_IsCounted(bool hasUnretainedReferences, bool isReleasedEarly)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var pass = new FailingPass();
        var picture = CreatePicture(Colors.Blue);
        Submit(fails: false);
        WaitForQueue(application.Queue);
        Assert.AreEqual(0, renderer.FailureCount);

        Submit(fails: true);
        WaitForQueue(application.Queue);
        var clock = Stopwatch.StartNew();
        while (renderer.FailureCount == 0 && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            Thread.Sleep(1);
        }
        Assert.AreEqual(1, renderer.FailureCount);
        Assert.IsFalse(renderer.IsDeviceLost);

        // The next frames are complete, and are not counted
        Submit(fails: false);
        WaitForQueue(application.Queue);
        Assert.AreEqual(1, renderer.FailureCount);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, target.GetPixels()[..4]);

        void Submit(bool fails)
        {
            using var pool = new AutoreleasePool();
            var commands = hasUnretainedReferences ? application.Queue.CommandBufferWithUnretainedReferences() : application.Queue.CommandBuffer();
            renderer.Render(commands, target.Texture, picture, s_options);
            if (fails)
            {
                pass.Record(commands);
            }
            commands.Commit();
            if (!isReleasedEarly)
            {
                commands.WaitUntilCompleted();
                Assert.AreEqual(fails ? MTLCommandBufferStatus.MTLCommandBufferStatusError : MTLCommandBufferStatus.MTLCommandBufferStatusCompleted, commands.Status());
            }
        }
    }

    [TestMethod]
    public void AFailedCommandBuffer_WithSeveralPictures_IsCountedOnceByEachRenderer()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var other = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var pass = new FailingPass();
        var picture = CreatePicture(Colors.Blue);
        for (var count = 1; count <= 2; count++)
        {
            using var pool = new AutoreleasePool();
            var commands = application.Queue.CommandBuffer();
            for (var i = 0; i < 3; i++)
            {
                renderer.Render(commands, target.Texture, picture, s_options);
            }
            other.Render(commands, target.Texture, picture, s_options);
            pass.Record(commands);

            // Metal calls the handlers in their order, so this one comes after those of the renderers
            using var isCounted = new ManualResetEventSlim();
            using var handler = new MTLCommandBufferHandler(_ => isCounted.Set());
            commands.AddCompletedHandler(handler);
            commands.Commit();
            Assert.IsTrue(isCounted.Wait(TimeSpan.FromSeconds(30)));
            Assert.AreEqual(MTLCommandBufferStatus.MTLCommandBufferStatusError, commands.Status());
            Assert.AreEqual((count, count), (renderer.FailureCount, other.FailureCount));
        }
    }

    [TestMethod]
    public void AFailureAfterTheRenderer_IsNotLost_AndDoesNotCrash()
    {
        using var application = new TestApplication();
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var pass = new FailingPass();
        using var pool = new AutoreleasePool();
        var commands = application.Queue.CommandBuffer();
        var renderer = new MetalRenderer(application.Queue);
        renderer.Render(commands, target.Texture, CreatePicture(Colors.Blue), s_options);
        renderer.Dispose();
        Assert.AreEqual(0, renderer.FailureCount);
        pass.Record(commands);
        commands.Commit();
        commands.WaitUntilCompleted();
        Assert.IsTrue(SpinWait.SpinUntil(() => renderer.FailureCount == 1, TimeSpan.FromSeconds(10)));
        Assert.IsFalse(renderer.IsDeviceLost);
    }

    /// <summary>The next frame can begin before Metal has called the handler of the device, and must not use the caches of a failed frame.</summary>
    [TestMethod]
    public void TheDevice_CountsAtOnce_AndNotAgainInTheHandler()
    {
        using var device = GpuDevice.Instance.Adapter.CreateDevice();
        using var pass = new FailingPass();
        using var recording = device.CreateCommandBuffer();
        using var pool = new AutoreleasePool();
        var commands = device.Queue.CommandBuffer();

        // Metal calls the handlers in their order, so the first one comes before the one of the device, and the last one after it
        var (countBefore, needsDepthMemory) = (0, false);
        using var isCounted = new ManualResetEventSlim();
        using var first = new MTLCommandBufferHandler(_ =>
        {
            device.Refresh();
            (countBefore, needsDepthMemory) = (device.Failures.Count, device.Failures.NeedsDepthMemory);
        });
        using var last = new MTLCommandBufferHandler(_ => isCounted.Set());
        commands.AddCompletedHandler(first);
        recording.Begin(commands);
        recording.End();
        pass.Record(commands);
        commands.AddCompletedHandler(last);
        commands.Commit();
        Assert.IsTrue(isCounted.Wait(TimeSpan.FromSeconds(30)));
        Assert.AreEqual((1, true), (countBefore, needsDepthMemory));
        Assert.AreEqual(1, device.Failures.Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AfterAFailure_SurfacesAndBitmapsAlsoBeginWithEmptyCaches(bool isSurface)
    {
        using var device = GpuDevice.Instance.Adapter.CreateDevice();
        using var renderer = new GpuRenderer(device);
        using var surface = renderer.CreateSurface(new Size32(Width, Height));
        var recorder = new PictureRecorder();
        for (var i = 0; i < 20; i++)
        {
            recorder.Fill(new PathBuilder().AddPolygon(new(i * 5, i * 2), new(i * 5 + 30 + i, 50), new(i * 4, 90)).Build(), Colors.Green);
        }
        var many = recorder.Finish();
        var few = CreatePicture(Colors.Blue);
        Draw(many);
        Draw(few);
        var count = renderer.TileCount;
        Assert.IsGreaterThanOrEqualTo(20, count);
        device.Failures.Add(MTLCommandBufferError.MTLCommandBufferErrorInternal);
        Draw(few);
        Assert.IsLessThan(20, renderer.TileCount);

        // Only once for each failure
        Draw(many);
        Draw(few);
        Assert.AreEqual(count, renderer.TileCount);

        void Draw(Picture picture)
        {
            if (isSurface)
            {
                surface.Render(picture);
            }
            else
            {
                renderer.RenderToBitmap(picture, new(Width, Height), s_options);
            }
        }
    }

    [TestMethod]
    public void ADeviceThatNobodyDisposes_CanBeCollected()
    {
        var device = Create();
        for (var i = 0; i < 10 && device.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(device.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Create() => new(GpuDevice.Instance.Adapter.CreateDevice());
    }

    private static void WaitForQueue(MTLCommandQueueProtocol queue)
    {
        using var pool = new AutoreleasePool();
        var commands = queue.CommandBuffer();
        commands.Commit();
        commands.WaitUntilCompleted();
    }

    private static Picture CreatePicture(Color color)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(RectF64.FromSize(0, 0, Width / 2, Height), color);
        recorder.FillEllipse(RectF64.FromSize(Width / 2, 10, 50, 50), Colors.Red);
        return recorder.Finish();
    }

    /// <summary>A pass of the application that the GPU cannot complete.</summary>
    private sealed class FailingPass : IDisposable
    {
        private const string Code = """
            #include <metal_stdlib>
            using namespace metal;
            struct Varyings
            {
                float4 position [[position]];
                float4 a, b, c, d;
            };
            vertex Varyings vertexMain(uint id [[vertex_id]])
            {
                uint triangle = id / 3;
                float2 corner = float2(id % 3 == 1, id % 3 == 2) * 0.1;
                float4 position = float4(float2(triangle % 997, triangle % 991) / 500 - 1 + corner, float(triangle % 1000) / 1000, 1);
                return { position, position * 2, position * 3, position * 4, position * 5 };
            }
            fragment float4 fragmentMain(Varyings input [[stage_in]]) { return input.a + input.b * input.c - input.d; }
            """;

        private static bool? s_fails;

        private readonly MTLRenderPipelineStateProtocol _pipeline;
        private readonly MTLDepthStencilStateProtocol _depthState;
        private readonly MTLTextureProtocol _color;
        private readonly MTLTextureProtocol _depth;

        /// <summary>Creates the pass, or ends the test if the GPU can complete it.</summary>
        public FailingPass()
        {
            using var pool = new AutoreleasePool();
            NSError error = default;
            var library = Native.NewLibraryWithSourceOptionsError(NSString.FromUtf8(System.Text.Encoding.UTF8.GetBytes(Code)), default, &error);
            Assert.AreNotEqual(0, library.Handle);
            var vertex = library.NewFunctionWithName(NSString.FromUtf8("vertexMain"u8));
            var fragment = library.NewFunctionWithName(NSString.FromUtf8("fragmentMain"u8));
            var descriptor = MTLRenderPipelineDescriptor.New();
            descriptor.SetVertexFunction(vertex);
            descriptor.SetFragmentFunction(fragment);
            descriptor.ColorAttachments().ObjectAtIndexedSubscript(0).SetPixelFormat(MTLPixelFormat.MTLPixelFormatRGBA8Unorm);
            descriptor.SetDepthAttachmentPixelFormat(MTLPixelFormat.MTLPixelFormatDepth32Float);
            _pipeline = Native.NewRenderPipelineStateWithDescriptorError(descriptor, &error);
            Assert.AreNotEqual(0, _pipeline.Handle);
            var test = MTLDepthStencilDescriptor.New();
            test.SetDepthCompareFunction(MTLCompareFunction.MTLCompareFunctionLess);
            test.SetDepthWriteEnabled(true);
            _depthState = Native.NewDepthStencilStateWithDescriptor(test);
            foreach (var handle in new[] { test.Handle, descriptor.Handle, vertex.Handle, fragment.Handle, library.Handle })
            {
                objc_release(new(handle));
            }
            _color = CreateTexture(MTLPixelFormat.MTLPixelFormatRGBA8Unorm, MTLStorageMode.MTLStorageModePrivate);
            _depth = CreateTexture(MTLPixelFormat.MTLPixelFormatDepth32Float, MTLStorageMode.MTLStorageModeMemoryless);

            if (!(s_fails ??= Fails()))
            {
                Dispose();
                Assert.Inconclusive("This GPU can draw the pass.");
            }
        }

        public void Record(MTLCommandBufferProtocol commands)
        {
            var pass = MTLRenderPassDescriptor.RenderPassDescriptor();
            var color = pass.ColorAttachments().ObjectAtIndexedSubscript(0).AsMTLRenderPassAttachmentDescriptor;
            color.SetTexture(_color);
            color.SetLoadAction(MTLLoadAction.MTLLoadActionClear);
            color.SetStoreAction(MTLStoreAction.MTLStoreActionStore);
            var depth = pass.DepthAttachment().AsMTLRenderPassAttachmentDescriptor;
            depth.SetTexture(_depth);
            depth.SetLoadAction(MTLLoadAction.MTLLoadActionClear);
            depth.SetStoreAction(MTLStoreAction.MTLStoreActionDontCare);
            var encoder = commands.RenderCommandEncoderWithDescriptor(pass);
            encoder.SetRenderPipelineState(_pipeline);
            encoder.SetDepthStencilState(_depthState);
            encoder.DrawPrimitivesVertexStartVertexCount(MTLPrimitiveType.MTLPrimitiveTypeTriangle, 0, TooManyTriangles * 3);
            encoder.AsMTLCommandEncoderProtocol.EndEncoding();
        }

        /// <summary>Tries the pass on a queue of its own: after two failures, macOS can ignore all that comes from a queue.</summary>
        private bool Fails()
        {
            var queue = Native.NewCommandQueue();
            var commands = queue.CommandBuffer();
            Record(commands);
            commands.Commit();
            commands.WaitUntilCompleted();
            objc_release(new(queue.Handle));
            return commands.Status() == MTLCommandBufferStatus.MTLCommandBufferStatusError;
        }

        public void Dispose()
        {
            foreach (var handle in new[] { _pipeline.Handle, _depthState.Handle, _color.Handle, _depth.Handle })
            {
                objc_release(new(handle));
            }
        }

        private static MTLTextureProtocol CreateTexture(MTLPixelFormat format, MTLStorageMode storage)
        {
            var descriptor = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(format, 1024, 1024, false);
            descriptor.SetUsage(MTLTextureUsage.MTLTextureUsageRenderTarget);
            descriptor.SetStorageMode(storage);
            return Native.NewTextureWithDescriptor(descriptor);
        }
    }
}
