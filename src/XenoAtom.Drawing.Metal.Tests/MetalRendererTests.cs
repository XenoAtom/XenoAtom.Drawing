using System.Runtime.CompilerServices;
using Pomme;
using XenoAtom.Drawing.Testing;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests the public renderer, with the textures, the command buffers and the queue of an application.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed unsafe class MetalRendererTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static MTLDeviceProtocol Native => GpuDevice.Instance.Native;

    /// <summary>Skips the test where there is no Metal, before it creates an object of macOS.</summary>
    [TestInitialize]
    public void Initialize() => _ = Native;

    [TestMethod]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB)]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA8Unorm)]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGRA8Unorm)]
    public void Render_DrawsIntoATextureOfTheApplication(MTLPixelFormat format)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        var picture = CreatePicture(1);
        var expected = ToBytes(picture.ToBitmap(new(Width, Height), new() { Background = Colors.White }), format);
        using var target = new TestTarget(format, Width, Height);
        application.Submit(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Texture, picture, new() { Background = Colors.White })));
        AssertAreClose(expected, target.GetPixels());
    }

    [TestMethod]
    public void Render_IsBetweenTheEncodersOfTheApplication()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, Width / 2, Height), Colors.Blue);
        application.Submit(commands =>
        {
            Clear(commands, target.Texture, MTLClearColorMake(1, 0, 0, 1));
            renderer.Render(commands, target.Texture, recorder);
            Clear(commands, target.Texture, null);
        });
        var pixels = target.GetPixels();
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, pixels[..4]);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels[^4..]);
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var other = new MetalRenderer(Native);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var unsupported = new TestTarget(MTLPixelFormat.MTLPixelFormatR32Uint, Width, Height);
        using var notATarget = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height, usage: MTLTextureUsage.MTLTextureUsageShaderRead);
        var picture = CreatePicture(1);
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetalRenderer(default(MTLDeviceProtocol)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MetalRenderer(default(MTLCommandQueueProtocol)));
        application.Submit(commands =>
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Render(default, target.Texture, picture));
            Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Render(commands, default, picture));
            Assert.ThrowsExactly<ArgumentNullException>(() => renderer.Render(commands, target.Texture, (Picture)null!));
            Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, unsupported.Texture, picture));
            Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, notATarget.Texture, picture));
            Assert.ThrowsExactly<ArgumentException>(() => other.Render(commands, target.Texture, picture));
            Assert.ThrowsExactly<ArgumentException>(() => { _ = renderer.PrepareAsync(picture, MTLPixelFormat.MTLPixelFormatR32Uint, default); });

            // An error leaves the renderer and the command buffer as they were.
            renderer.Render(commands, target.Texture, picture, new() { Background = Colors.White });
            commands.Enqueue();
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(commands, target.Texture, picture));
        });
        AssertAreClose(ToBytes(picture.ToBitmap(new(Width, Height), new() { Background = Colors.White }), MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB), target.GetPixels());
        renderer.Dispose();
        application.Submit(commands => Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.Render(commands, target.Texture, picture)));
    }

    // The renderer cannot see whether an application commits its command buffer. If it never does, the memory of the frame has to come back all the same.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CommandBuffersThatAreNeverCommitted_KeepNoMemory(bool hasUnretainedReferences)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        var used = new List<ulong>();
        for (var i = 0; i < 60; i++)
        {
            using (new AutoreleasePool())
            {
                var commands = hasUnretainedReferences ? application.Queue.CommandBufferWithUnretainedReferences() : application.Queue.CommandBuffer();
                renderer.Render(commands, target.Texture, CreatePicture(i % 3), new() { Background = Colors.White });
            }
            used.Add(renderer.Memory.UsedBytes);
        }
        Assert.IsLessThanOrEqualTo(used.Take(10).Max(), used.Skip(10).Max(), string.Join(", ", used));
        application.Submit(commands => renderer.Render(commands, target.Texture, CreatePicture(1), new() { Background = Colors.White }));
        AssertAreClose(ToBytes(CreatePicture(1).ToBitmap(new(Width, Height), new() { Background = Colors.White }), MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB), target.GetPixels());
    }

    // A command buffer can wait for long, also after the renderer is disposed, and what it draws must not be freed or change before that.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void CommandBuffersThatAreCommittedLate_HaveTheirPixels(bool hasUnretainedReferences, bool measuresGpuTime)
    {
        using var application = new TestApplication();
        using var other = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        var targets = new TestTarget[4];
        var late = new MTLCommandBufferProtocol[targets.Length];
        using (var renderer = new MetalRenderer(application.Queue) { MeasuresGpuTime = measuresGpuTime })
        {
            for (var i = 0; i < targets.Length; i++)
            {
                targets[i] = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
                using var pool = new AutoreleasePool();
                late[i] = hasUnretainedReferences ? application.Queue.CommandBufferWithUnretainedReferences() : application.Queue.CommandBuffer();
                objc_retain(new(late[i].Handle));
                renderer.Render(late[i], targets[i].Texture, CreatePicture(i), new() { Background = Colors.White });
            }
            for (var i = 0; i < 20; i++)
            {
                application.Submit(commands => renderer.Render(commands, other.Texture, CreatePicture(10 + i), new() { Background = Colors.Black }));
                if (i == 10)
                {
                    renderer.Trim();
                }
            }
        }
        for (var i = late.Length - 1; i >= 0; i--)
        {
            late[i].Commit();
            late[i].WaitUntilCompleted();
            Assert.AreEqual(MTLCommandBufferStatus.MTLCommandBufferStatusCompleted, late[i].Status());
            objc_release(new(late[i].Handle));
            AssertAreClose(ToBytes(CreatePicture(i).ToBitmap(new(Width, Height), new() { Background = Colors.White }), MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB), targets[i].GetPixels());
            targets[i].Dispose();
        }
    }

    // What the commands need is then the only thing left of the renderer. It goes with the command buffer, whether the GPU executes it or not.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void CommandBuffersThatOutliveTheRenderer_KeepNoMemory(bool hasUnretainedReferences, bool isCommitted)
    {
        using var application = new TestApplication();
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        var used = new List<ulong>();
        for (var i = 0; i < 24; i++)
        {
            using (new AutoreleasePool())
            {
                var commands = hasUnretainedReferences ? application.Queue.CommandBufferWithUnretainedReferences() : application.Queue.CommandBuffer();
                using (var renderer = new MetalRenderer(application.Queue) { MeasuresGpuTime = true })
                {
                    renderer.Render(commands, target.Texture, CreatePicture(i % 3), new() { Background = Colors.White });
                }
                if (isCommitted)
                {
                    commands.Commit();
                    commands.WaitUntilCompleted();
                    Assert.AreEqual(MTLCommandBufferStatus.MTLCommandBufferStatusCompleted, commands.Status());
                }
            }
            used.Add(GpuDevice.Instance.Native.CurrentAllocatedSize());
        }

        // Metal frees some of it later. A renderer has more than 256 KB for a frame.
        Assert.IsLessThan(used.Take(8).Max() + 8 * 128 * 1024, used.TakeLast(4).Min(), string.Join(", ", used));
    }

    // The command buffer has its own times, which come from another part of Metal.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GpuTimes_FitIntoThoseOfTheCommandBuffer(bool hasDraws)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue) { MeasuresGpuTime = true };
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width * 8, Height * 8);
        var picture = hasDraws ? CreatePicture(1) : new PictureRecorder().Finish();
        var times = new GpuFrameTime[1];
        for (var i = 0; i < 20; i++)
        {
            var whole = TimeSpan.Zero;
            application.Submit(commands =>
            {
                renderer.Render(commands, target.Texture, picture, new() { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(8 - i * 0.1) });
                commands.Commit();
                commands.WaitUntilCompleted();
                whole = TimeSpan.FromSeconds(commands.GPUEndTime() - commands.GPUStartTime());
            }, isCommitted: true);
            Assert.AreEqual(1, renderer.ReadGpuTimes(times), $"Frame {i} has no time");
            Assert.IsGreaterThan(TimeSpan.Zero, times[0].Time);
            Assert.IsLessThanOrEqualTo(whole + TimeSpan.FromMicroseconds(1), times[0].Time);
        }
    }

    [TestMethod]
    public void TexturesOfOtherTypes_Throw()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var pool = new AutoreleasePool();
        foreach (var type in new[] { MTLTextureType.MTLTextureType1D, MTLTextureType.MTLTextureType1DArray, MTLTextureType.MTLTextureType2DArray, MTLTextureType.MTLTextureTypeCube, MTLTextureType.MTLTextureType3D })
        {
            var descriptor = MTLTextureDescriptor.New();
            descriptor.SetTextureType(type);
            descriptor.SetPixelFormat(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB);
            descriptor.SetWidth(16);
            descriptor.SetHeight(type is MTLTextureType.MTLTextureType1D or MTLTextureType.MTLTextureType1DArray ? 1u : 16u);
            descriptor.SetUsage(type is MTLTextureType.MTLTextureType1D or MTLTextureType.MTLTextureType1DArray
                ? MTLTextureUsage.MTLTextureUsageShaderRead : MTLTextureUsage.MTLTextureUsageShaderRead | MTLTextureUsage.MTLTextureUsageRenderTarget);
            var texture = Native.NewTextureWithDescriptor(descriptor);
            objc_release(new(descriptor.Handle));
            Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(texture, BitmapAlpha.Opaque), type.ToString());
            application.Submit(commands => Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, texture, CreatePicture(1)), type.ToString()));
            objc_release(new(texture.Handle));
        }
    }

    // The texture unit decodes the colors before it exchanges them with the alpha, and no shader can undo this.
    [TestMethod]
    public void AViewThatExchangesColorsAndAlpha_NeedsAFormatWithoutSrgb()
    {
        foreach (var format in new[] { MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, MTLPixelFormat.MTLPixelFormatRGBA8Unorm })
        {
            using var target = new TestTarget(format, 16, 16);
            var view = target.Texture.NewTextureViewWithPixelFormatTextureTypeLevelsSlicesSwizzle(format, MTLTextureType.MTLTextureType2D, new(0, 1), new(0, 1), new()
            {
                red = MTLTextureSwizzle.MTLTextureSwizzleAlpha,
                green = MTLTextureSwizzle.MTLTextureSwizzleGreen,
                blue = MTLTextureSwizzle.MTLTextureSwizzleBlue,
                alpha = MTLTextureSwizzle.MTLTextureSwizzleRed,
            });
            if (format == MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB)
            {
                Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(view, BitmapAlpha.PremultipliedEncoded));
            }
            else
            {
                new TextureImage(view, BitmapAlpha.PremultipliedEncoded).Dispose();
            }
            objc_release(new(view.Handle));
        }
    }

    [TestMethod]
    public void TargetsOfSeveralSizes_TakeTurns()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        for (var i = 0; i < 24; i++)
        {
            var size = new Size32(40 + i * 5 % 35 * 4, 30 + i % 6 * 10);
            using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, size.Width, size.Height);
            var picture = CreatePicture(i % 4);
            application.Submit(commands => renderer.Render(commands, target.Texture, picture, new() { Background = Colors.White }));
            AssertAreClose(ToBytes(picture.ToBitmap(size, new() { Background = Colors.White }), MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB), target.GetPixels());
        }
    }

    [TestMethod]
    public void TexturesOfTheApplication_AreImages()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var source = new TestTarget(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, 40, 30);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var image = new TextureImage(source.Texture, BitmapAlpha.PremultipliedLinear);
        Assert.AreEqual(source.Texture.Handle, image.NativeTexture.Handle);
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, RectF64.FromSize(10, 20, 40, 30));
        foreach (var color in new[] { MTLClearColorMake(0, 1, 0, 1), MTLClearColorMake(1, 0, 0, 1) })
        {
            // The queue draws the image after the application has written its pixels, in the same command buffer.
            application.Submit(commands =>
            {
                Clear(commands, source.Texture, color);
                renderer.Render(commands, target.Texture, recorder, new() { Background = Colors.Black });
            });
            var pixels = target.GetPixels();
            CollectionAssert.AreEqual(new byte[] { (byte)(color.red * 255), (byte)(color.green * 255), 0, 255 }, pixels.AsSpan((30 * Width + 30) * 4, 4).ToArray());
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255 }, pixels.AsSpan((5 * Width + 5) * 4, 4).ToArray());
        }
        application.Submit(commands => Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, source.Texture, recorder)));
    }

    [TestMethod]
    public void Frames_AllocateNothing()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, Width, Height);
        var picture = CreatePicture(1);
        var options = new RenderOptions { Background = Colors.White };
        for (var i = 0; i < 60; i++)
        {
            Frame();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            Frame();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Frame()
        {
            using var pool = new AutoreleasePool();
            var commands = application.Queue.CommandBuffer();
            renderer.Render(commands, target.Texture, picture, options);
            commands.Commit();
            commands.WaitUntilCompleted();
        }
    }

    // Shapes, curves, a gradient and a layer with a blur.
    private static Picture CreatePicture(int seed)
    {
        var random = new Random(seed);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 12; i++)
        {
            var color = Color.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            var place = RectF64.FromSize(random.Next(120), random.Next(90), 10 + random.Next(60), 10 + random.Next(50));
            if ((i & 1) == 0)
            {
                recorder.FillRect(place, color);
            }
            else
            {
                recorder.FillEllipse(place, color);
            }
        }
        return recorder.Finish();
    }

    private static byte[] ToBytes(Bitmap bitmap, MTLPixelFormat format)
    {
        var pixels = bitmap.Pixels.ToArray();
        if (format is MTLPixelFormat.MTLPixelFormatBGRA8Unorm or MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB)
        {
            for (var i = 0; i < pixels.Length; i += 4)
            {
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            }
        }
        return pixels;
    }

    private static void AssertAreClose(byte[] expected, byte[] actual)
    {
        Assert.HasCount(expected.Length, actual);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(2, Math.Abs(expected[i] - actual[i]), $"Byte {i} is {actual[i]} and not {expected[i]}");
        }
    }

    // A pass of the application, which keeps the pixels without a color.
    private static void Clear(MTLCommandBufferProtocol commands, MTLTextureProtocol texture, MTLClearColor? color)
    {
        var pass = MTLRenderPassDescriptor.RenderPassDescriptor();
        var target = pass.ColorAttachments().ObjectAtIndexedSubscript(0);
        target.AsMTLRenderPassAttachmentDescriptor.SetTexture(texture);
        target.AsMTLRenderPassAttachmentDescriptor.SetLoadAction(color is null ? MTLLoadAction.MTLLoadActionLoad : MTLLoadAction.MTLLoadActionClear);
        target.AsMTLRenderPassAttachmentDescriptor.SetStoreAction(MTLStoreAction.MTLStoreActionStore);
        target.SetClearColor(color ?? default);
        commands.RenderCommandEncoderWithDescriptor(pass).AsMTLCommandEncoderProtocol.EndEncoding();
    }
}
