using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
        using (var renderer = new MetalRenderer(application.Queue))
        {
            if (measuresGpuTime)
            {
                MeasureGpuTime(renderer);
            }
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
        var recorder = new PictureRecorder();
        for (var i = 0; i < 40_000; i++)
        {
            recorder.FillRect(RectF64.FromSize(i % Width, i / 7 % Height, 3, 3), Color.FromSrgb((byte)i, 90, 120));
        }
        var picture = recorder.Finish();
        var used = new List<ulong>();
        for (var i = 0; i < 24; i++)
        {
            using (new AutoreleasePool())
            {
                var commands = hasUnretainedReferences ? application.Queue.CommandBufferWithUnretainedReferences() : application.Queue.CommandBuffer();
                using (var renderer = new MetalRenderer(application.Queue))
                {
                    renderer.MeasuresGpuTime = renderer.CanMeasureGpuTime;
                    renderer.Render(commands, target.Texture, picture, new() { Background = Colors.White });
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

        // Each command buffer that keeps its memory adds 5 MB, so that there are 65 MB more at the end. Less than that is no leak: Metal frees some of it later,
        // the device gets 8 MB more at any time, but once in a process, and the driver of a virtual Mac keeps 1 MB of its own (AppleParavirtDescriptorHeap) for
        // each four renderers.
        Assert.IsLessThan(used.Take(8).Max() + 16 * 1024 * 1024, used.TakeLast(4).Min(), string.Join(", ", used));
    }

    // Metal destroys a completed command buffer on a thread of its own. Nothing it needs may go before that ends, or the validation ends the process.
    [TestMethod]
    public void TargetsThatAreDisposedAfterTheCommit_OutliveTheCommandBuffer()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        MeasureGpuTime(renderer);
        var picture = CreatePicture(1);
        var times = new GpuFrameTime[1];
        for (var i = 0; i < 3000; i++)
        {
            using (var target = new SurfaceTexture(renderer.Device, new Size32(Width, Height)))
            using (new AutoreleasePool())
            {
                var commands = application.Queue.CommandBufferWithUnretainedReferences();
                renderer.Render(commands, target.Texture, picture);
                commands.Commit();
            }
            for (var j = 0; renderer.ReadGpuTimes(times) == 0 && j < 100_000; j++) // Looks for the command buffers that are gone
            {
            }
        }
    }

    // A thread of an application can have no pool, or one that lives for long. What Metal returns without a retain would then stay there.
    [TestMethod]
    public void Calls_LeaveNothingInThePoolOfTheThread()
    {
        using var application = new TestApplication();
        using var pool = new AutoreleasePool();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var source = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var image = new TextureImage(source.Texture, BitmapAlpha.Opaque);
        using var surface = renderer.CreateSurface(new Size32(Width, Height));
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, RectF64.FromSize(0, 0, Width, Height));
        var picture = recorder.Finish();
        var commands = default(MTLCommandBufferProtocol);
        for (var i = 0; i < 3; i++)
        {
            commands = application.Queue.CommandBuffer();
            Check("Render", () => renderer.Render(commands, target.Texture, picture));
            commands.Commit();
            commands.WaitUntilCompleted();
            Check("RenderToBitmap", () => renderer.RenderToBitmap(picture, new Size32(Width, Height)));
            Check("Trim", renderer.Trim);
            Check("MetalRenderer", () => new MetalRenderer(renderer.Device).Dispose());
            Check("MetalRenderer of a queue", () => new MetalRenderer(application.Queue).Dispose());
            Check("SurfaceTexture", () => new SurfaceTexture(renderer.Device, new Size32(Width, Height)).Dispose());
            Check("TextureImage", () => new TextureImage(source.Texture, BitmapAlpha.Opaque).Dispose());
            Check("DrawingSurface", () => renderer.CreateSurface(new Size32(Width, Height)).Dispose());
            Check("DrawingSurface.Render", () => surface.Render(i == 1 ? CreatePicture(i) : picture));
            Check("DrawingSurface.Write", () => surface.Write(new Rect32(1, 1, 3, 3), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, new byte[36]));
            Check("DrawingSurface.BeginRead", () =>
            {
                using var read = surface.BeginRead(new Rect32(1, 1, 3, 3), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded);
                read.CopyTo(new byte[36]);
                Assert.IsTrue(read.IsCompleted);
            });
        }

        static void Check(string name, Action action)
        {
            using var pool = new AutoreleasePool(); // Otherwise the runtime can join an object with an equal one before it
            var place = GetPlaceInPool();
            action();
            Assert.AreEqual(place, GetPlaceInPool(), name);
        }

        // The runtime of Objective-C has a stack for each thread, and a new pool begins at its end.
        static nint GetPlaceInPool()
        {
            var place = objc_autoreleasePoolPush();
            objc_autoreleasePoolPop(place);
            return place;
        }

        [DllImport("libobjc.dylib")]
        static extern nint objc_autoreleasePoolPush();

        [DllImport("libobjc.dylib")]
        static extern void objc_autoreleasePoolPop(nint place);
    }

    [TestMethod]
    public void RenderersWithTheDefaultDevice_KeepNoReferenceToIt()
    {
        using var renderer = new MetalRenderer();
        var count = CoreFoundation.CFGetRetainCount((void*)renderer.Device.Handle);
        for (var i = 0; i < 20; i++)
        {
            new MetalRenderer().Dispose();
        }
        Assert.IsLessThan(count + 10, CoreFoundation.CFGetRetainCount((void*)renderer.Device.Handle));
    }

    // The device has several command buffers of its own that the GPU still executes.
    [TestMethod]
    public void ADeviceThatIsDisposedEarly_KeepsNoCommandBuffer()
    {
        const int Count = 8;
        var weak = stackalloc ObjCObject[Count];
        new Span<ObjCObject>(weak, Count).Clear();
        using (new AutoreleasePool())
        {
            var device = GraphicsAdapter.Get(GpuDevice.Instance.Native).CreateDevice();
            using (var texture = device.CreateTexture(TextureDescription.Texture2D(4096, 4096, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.RenderTarget)))
            {
                for (var i = 0; i < Count; i++)
                {
                    using var commands = device.CreateCommandBuffer();
                    commands.Begin();
                    commands.ClearTexture(texture);
                    commands.End();
                    objc_storeWeak(weak + i, new(commands.CurrentRecording.Recording!.Native.Handle));
                    device.Submit(commands);
                }
            }
            device.Dispose();
        }
        for (var i = 0; i < Count; i++)
        {
            // Metal can destroy them a little later, on a thread of its own.
            Assert.IsTrue(SpinWait.SpinUntil(() => IsEmpty(weak + i), 1000), $"The command buffer {i} is still there");
        }

        static bool IsEmpty(ObjCObject* weak)
        {
            using var pool = new AutoreleasePool();
            return objc_loadWeak(weak).Handle == 0;
        }
    }

    // The command buffer has its own times, which come from another part of Metal.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GpuTimes_FitIntoThoseOfTheCommandBuffer(bool hasDraws)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        MeasureGpuTime(renderer);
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
    [DataRow(false)]
    [DataRow(true)]
    public void AViewThatExchangesColorsAndAlpha_NeedsAFormatWithoutSrgb(bool primariesFirst)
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
                Assert.ThrowsExactly<ArgumentException>(() => Create(BitmapAlpha.PremultipliedEncoded, false));
            }
            else
            {
                using var encoded = Create(BitmapAlpha.PremultipliedEncoded, false);
                Assert.AreEqual(ImageColors.DisplayP3 | ImageColors.EncodedAlpha, encoded.Colors);
            }
            using (var opaque = Create(BitmapAlpha.Opaque, true))
            {
                Assert.AreEqual(format == MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB ? ImageColors.DisplayP3 : ImageColors.DisplayP3 | ImageColors.EncodedAlpha, opaque.Colors);
            }
            objc_release(new(view.Handle));

            TextureImage Create(BitmapAlpha alpha, bool encoded) => primariesFirst
                ? new(view, alpha) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = encoded }
                : new(view, alpha) { IsSrgbEncoded = encoded, Primaries = ColorPrimaries.DisplayP3 };
        }
    }

    // Metal gives the channels of a view of a view in terms of the texture below both.
    [TestMethod]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGRA8Unorm, "BGRA", 0, 0, 255)]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGRA8Unorm, "RRRA", 255, 255, 255)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, "BGRA", 0, 0, 255)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA8Unorm, "AR0R", 0, 255, 0)]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGR10A2Unorm, "G1R0", 0, 255, 255)]
    [DataRow(MTLPixelFormat.MTLPixelFormatB5G6R5Unorm, "RGB0", 255, 0, 0)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRG11B10Float, "BGR0", 0, 0, 255)]
    public void AnOpaqueImage_KeepsTheChannelsOfAView(MTLPixelFormat format, string channels, int red, int green, int blue)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var source = new TestTarget(format, 16, 16);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, 16, 16);
        var view = source.Texture.NewTextureViewWithPixelFormatTextureTypeLevelsSlicesSwizzle(format, MTLTextureType.MTLTextureType2D, new(0, 1), new(0, 1), new()
        {
            red = GetChannel(channels[0]),
            green = GetChannel(channels[1]),
            blue = GetChannel(channels[2]),
            alpha = GetChannel(channels[3]),
        });
        foreach (var isEncoded in format == MTLPixelFormat.MTLPixelFormatRG11B10Float ? new[] { false } : [false, true])
        {
            using var image = new TextureImage(view, BitmapAlpha.Opaque) { IsSrgbEncoded = isEncoded };
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, RectF64.FromSize(0, 0, 16, 16));
            application.Submit(commands =>
            {
                Clear(commands, source.Texture, MTLClearColorMake(1, 0, 0, 0));
                renderer.Render(commands, target.Texture, recorder, new() { Background = Colors.Gray });
            });
            CollectionAssert.AreEqual(new byte[] { (byte)red, (byte)green, (byte)blue, 255 }, target.GetPixels().AsSpan((8 * 16 + 8) * 4, 4).ToArray(), $"{isEncoded}");
        }
        objc_release(new(view.Handle));

        static MTLTextureSwizzle GetChannel(char channel) => channel switch
        {
            '0' => MTLTextureSwizzle.MTLTextureSwizzleZero,
            '1' => MTLTextureSwizzle.MTLTextureSwizzleOne,
            'R' => MTLTextureSwizzle.MTLTextureSwizzleRed,
            'G' => MTLTextureSwizzle.MTLTextureSwizzleGreen,
            'B' => MTLTextureSwizzle.MTLTextureSwizzleBlue,
            _ => MTLTextureSwizzle.MTLTextureSwizzleAlpha,
        };
    }

    [TestMethod]
    public void ATenBitP3Capture_IgnoresStoredAlphaThroughThePublicApi()
    {
        using var source = GpuDevice.Instance.CreateTexture(TextureDescription.Texture2D(4, 1, 1, 1, PixelFormat.B10_G10_R10_A2_UNorm, TextureUsage.Sampled));
        uint[] pixels = [512u << 20 | 256u << 10 | 128u, 1u << 30 | 512u << 20 | 256u << 10 | 128u,
            2u << 30 | 512u << 20 | 256u << 10 | 128u, 3u << 30 | 512u << 20 | 256u << 10 | 128u];
        GpuDevice.Instance.UpdateTexture(source, pixels, 0, 0, 0, 4, 1, 1, 0, 0);
        using var image = new TextureImage(source.Native, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true };
        using var renderer = new GpuRenderer(GpuDevice.Instance);
        using var target = new GpuTarget(4, 1);
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, 4, 1));
        var expected = Color.FromDisplayP3(512 / 1023.0, 256 / 1023.0, 128 / 1023.0).ToPremultiplied();
        foreach (var color in target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default)))
        {
            Assert.IsLessThan(0.003f, System.Numerics.Vector4.Distance(expected, color));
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
        Assert.AreEqual(source.Texture.Handle, image.Texture.Handle);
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

    private static void MeasureGpuTime(MetalRenderer renderer)
    {
        if (!renderer.CanMeasureGpuTime)
        {
            Assert.Inconclusive("The GPU of a virtual Mac cannot measure times.");
        }
        renderer.MeasuresGpuTime = true;
    }

    // Rectangles and ellipses that cover each other.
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
