using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Pomme;
using static Pomme.CoreFoundation;
using static Pomme.CoreGraphics;
using static Pomme.CoreVideo;
using static Pomme.IOSurface;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests the surfaces and the pixel buffers of macOS, as targets, as images and as frames of a video.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed unsafe partial class SurfaceTests
{
    private const int Width = 64;
    private const int Height = 48;

    private static readonly Color[] s_patches = [Colors.Black, Colors.White, Colors.Red, Colors.Lime, Colors.Blue, Colors.Yellow, Color.FromSrgb(120, 60, 200), Color.FromSrgb(90, 160, 90)];

    private static MTLDeviceProtocol Native => GpuDevice.Instance.Native;

    /// <summary>Skips the test where there is no Metal, before it creates an object of macOS.</summary>
    [TestInitialize]
    public void Initialize() => _ = Native;

    [TestMethod]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB)]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGR10A2Unorm)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA16Float)]
    public void ASurface_IsATargetAndAnImage(MTLPixelFormat format)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var surface = new SurfaceTexture(Native, new Size32(Width, Height), format);
        Assert.AreEqual(new Size32(Width, Height), surface.Size);
        var options = new RenderOptions { Background = Colors.Black };
        application.Submit(commands => renderer.Render(commands, surface.Texture, CreatePatches(), options));

        // The same surface, as another library or another process gets it. With 10 bits, the renderer has encoded the colors itself.
        using var other = new SurfaceTexture(Native, surface.Surface);
        Assert.AreEqual(surface.Size, other.Size);
        Assert.AreEqual(format, other.Texture.PixelFormat());
        using var image = new TextureImage(other.Texture, format == MTLPixelFormat.MTLPixelFormatBGR10A2Unorm ? BitmapAlpha.PremultipliedEncoded : BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, Width, Height));
        AssertPatches(renderer.RenderToBitmap(recorder, new(Width, Height), options), 1);

        if (format == MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB)
        {
            // Who reads the surface on the CPU finds the usual numbers
            Assert.AreEqual(0, IOSurfaceLock(surface.Surface, IOSurfaceLockOptions.kIOSurfaceLockReadOnly, null));
            var pixel = (byte*)IOSurfaceGetBaseAddress(surface.Surface) + 30 * IOSurfaceGetBytesPerRow(surface.Surface) + 40 * 4;
            var color = new Span<byte>(pixel, 4).ToArray();
            IOSurfaceUnlock(surface.Surface, IOSurfaceLockOptions.kIOSurfaceLockReadOnly, null);
            CollectionAssert.AreEqual(new byte[] { 200, 60, 120, 255 }, color);
        }
    }

    // Another library can want the numbers without a conversion, or give a surface that does not say what its pixels are.
    [TestMethod]
    public void AFormatOfTheCaller_ReplacesTheOneOfTheSurface()
    {
        using var buffer = new PixelBuffer(kCVPixelFormatType_32BGRA);
        using var ofBuffer = new SurfaceTexture(Native, buffer.Native, MTLPixelFormat.MTLPixelFormatBGRA8Unorm);
        using var ofSurface = new SurfaceTexture(Native, ofBuffer.Surface, MTLPixelFormat.MTLPixelFormatBGRA8Unorm);
        Assert.AreEqual(MTLPixelFormat.MTLPixelFormatBGRA8Unorm, ofBuffer.Texture.PixelFormat());
        Assert.AreEqual(MTLPixelFormat.MTLPixelFormatBGRA8Unorm, ofSurface.Texture.PixelFormat());
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceTexture(Native, buffer.Native, MTLPixelFormat.MTLPixelFormatRGBA16Float)); // More bytes for a pixel
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceTexture(Native, ofBuffer.Surface, MTLPixelFormat.MTLPixelFormatR32Uint));
    }

    // Each search for a surface gives another object.
    [TestMethod]
    public void ASurfaceThatIsFoundAgain_IsNotReadAndWrittenAtOnce()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new SurfaceTexture(Native, new Size32(Width, Height));
        var found = IOSurfaceLookup(IOSurfaceGetID(target.Surface));
        Assert.AreNotEqual(0, found.Handle);
        using var same = new SurfaceTexture(Native, found);
        CFRelease((void*)found.Handle);
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(same.Texture, BitmapAlpha.Opaque), new(0, 0, Width, Height));
        application.Submit(commands => Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, target.Texture, recorder)));
    }

    [TestMethod]
    public void APixelBufferWithoutASurface_CannotBeShown()
    {
        using var first = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        var video = VideoImage.FromPixelBuffer(Native, first.Native);
        using var other = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange, hasSurface: false);
        Assert.IsTrue(video.CanShow(first.Native));
        Assert.IsFalse(video.CanShow(other.Native));
        Assert.ThrowsExactly<ArgumentException>(() => video.SetPixelBuffer(Native, other.Native));
    }

    // What a window does, for each of its color modes. A layer also has drawables if no window shows it.
    [TestMethod]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, OutputCurve.Srgb)]
    [DataRow(MTLPixelFormat.MTLPixelFormatBGR10A2Unorm, OutputCurve.Pq)]
    [DataRow(MTLPixelFormat.MTLPixelFormatRGBA16Float, OutputCurve.Linear)]
    public void TheDrawablesOfALayer_AreTargets(MTLPixelFormat format, OutputCurve curve)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var pool = new AutoreleasePool();
        var layer = QuartzCore.CAMetalLayer.New();
        layer.SetDevice(Native);
        layer.SetPixelFormat(format);
        var options = new RenderOptions { Background = Colors.Black, Output = new OutputColor { Curve = curve } };
        var picture = CreatePatches();
        for (var i = 0; i < 8; i++)
        {
            var size = i < 4 ? 1 : 2; // The window gets larger
            layer.SetFramebufferOnly(i % 4 != 3);
            layer.SetDrawableSize(new() { width = Width * size, height = Height * size });
            using var frame = new AutoreleasePool();
            var drawable = layer.NextDrawable();
            Assert.AreNotEqual(0, drawable.Handle);
            var commands = application.Queue.CommandBuffer();
            Assert.AreEqual(default(RenderResult), renderer.Render(commands, drawable.Texture(), picture, options with { Transform = Matrix3x2F64.CreateScale(size) }));
            commands.PresentDrawable(drawable.AsMTLDrawableProtocol);
            commands.Commit();
            commands.WaitUntilCompleted();
            Assert.AreEqual(MTLCommandBufferStatus.MTLCommandBufferStatusCompleted, commands.Status());
            if (i % 4 == 3 && curve == OutputCurve.Srgb)
            {
                var pixel = new byte[4];
                fixed (byte* first = pixel)
                {
                    drawable.Texture().GetBytesBytesPerRowFromRegionMipmapLevel(first, 4, MTLRegionMake2D((nuint)(40 * size), (nuint)(30 * size), 1, 1), 0);
                }
                CollectionAssert.AreEqual(new byte[] { 200, 60, 120, 255 }, pixel);
            }
        }
        ObjCRuntime.objc_release(new(layer.Handle));
    }

    [TestMethod]
    public void APixelBufferWithColors_IsATargetAndAnImage()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var buffer = new PixelBuffer(kCVPixelFormatType_32BGRA);
        var surface = new SurfaceTexture(Native, buffer.Native);
        application.Submit(commands => renderer.Render(commands, surface.Texture, CreatePatches()));
        CollectionAssert.AreEqual(new byte[] { 200, 60, 120, 255 }, buffer.GetPixel(40, 30));
        Assert.AreEqual(2, buffer.RetainCount);
        surface.Dispose();
        surface.Dispose();
        Assert.AreEqual(1, buffer.RetainCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Texture);
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Surface);
    }

    // VideoToolbox writes the planes, so the colors do not depend on code of this library.
    [TestMethod]
    [DataRow("420v")]
    [DataRow("420f")]
    [DataRow("422v")]
    [DataRow("422f")]
    [DataRow("444v")]
    [DataRow("444f")]
    [DataRow("x420")]
    [DataRow("xf20")]
    [DataRow("x422")]
    [DataRow("xf22")]
    [DataRow("x444")]
    [DataRow("xf44")]
    [DataRow("sv22")]
    [DataRow("sv44")]
    [DataRow("y420")]
    [DataRow("f420")]
    [DataRow("v0a8")]
    [DataRow("&8v0")]
    [DataRow("&8f0")]
    [DataRow("-8v0")]
    [DataRow("-8f0")]
    public void EachFormatOfAVideo_HasItsColors(string format)
    {
        using var renderer = new MetalRenderer(Native);
        using var source = CreatePatchBuffer();
        foreach (var matrix in new[] { "ITU_R_709_2", "ITU_R_601_4" })
        {
            using var buffer = new PixelBuffer(GetCode(format));
            buffer.Attach("CVImageBufferYCbCrMatrix", matrix);
            buffer.Attach("CVImageBufferColorPrimaries", "ITU_R_709_2");
            buffer.Attach("CVImageBufferTransferFunction", "ITU_R_709_2");
            Transfer(source, buffer, matrix);
            var video = VideoImage.FromPixelBuffer(Native, buffer.Native);
            Assert.AreEqual(matrix == "ITU_R_709_2" ? VideoMatrix.Bt709 : VideoMatrix.Bt601, video.Format.Matrix);
            Assert.AreEqual(ColorProfile.Srgb, video.Format.Profile);
            Assert.IsTrue(video.CanShow(buffer.Native));
            var recorder = new PictureRecorder();
            recorder.DrawImage(video, new(0, 0, Width, Height));
            AssertPatches(renderer.RenderToBitmap(recorder, new(Width, Height), new() { Background = Colors.Gray }), format[0] == '-' ? 6 : 3);
        }
    }

    // VideoToolbox and the decoders of macOS multiply the encoded colors by the alpha, and an attachment can say that they do not.
    [TestMethod]
    public void AVideoWithAnAlpha_LooksLikeItsSource()
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var source = new PixelBuffer(kCVPixelFormatType_32BGRA);
        source.Attach("CVImageBufferColorPrimaries", "ITU_R_709_2");
        source.Attach("CVImageBufferTransferFunction", "ITU_R_709_2");
        using var surface = new SurfaceTexture(Native, source.Native, MTLPixelFormat.MTLPixelFormatBGRA8Unorm);
        application.Submit(commands => renderer.Render(commands, surface.Texture, CreatePatches(0.4), new() { Background = Colors.Transparent, BlendSpace = BlendSpace.EncodedSrgb }));

        using var buffer = new PixelBuffer(GetCode("v0a8"));
        buffer.Attach("CVImageBufferYCbCrMatrix", "ITU_R_709_2");
        Transfer(source, buffer, "ITU_R_709_2");
        var video = VideoImage.FromPixelBuffer(Native, buffer.Native);
        Assert.IsTrue(video.HasAlpha && video.Format.IsAlphaPremultiplied);
        using var texture = new SurfaceTexture(Native, source.Native);
        var (expected, actual) = (Draw(new TextureImage(texture.Texture, BitmapAlpha.PremultipliedEncoded)), Draw(video));
        for (var i = 0; i < s_patches.Length; i++)
        {
            var start = ((i / 4 * 24 + 12) * Width + i % 4 * 16 + 8) * 4;
            for (var channel = 0; channel < 4; channel++)
            {
                Assert.IsLessThanOrEqualTo(4, Math.Abs(expected[start + channel] - actual[start + channel]),
                    $"Patch {i}: {string.Join(", ", actual[start..(start + 4)])} instead of {string.Join(", ", expected[start..(start + 4)])}");
            }
        }

        buffer.Attach("AlphaChannelMode", "StraightAlpha");
        Assert.IsFalse(video.CanShow(buffer.Native));
        Assert.IsFalse(VideoImage.FromPixelBuffer(Native, buffer.Native).Format.IsAlphaPremultiplied);

        byte[] Draw(ImageSource image)
        {
            var drawing = new PictureRecorder();
            drawing.DrawImage(image, new(0, 0, Width, Height));
            return renderer.RenderToBitmap(drawing, new(Width, Height), new() { Background = Colors.White }).Pixels.ToArray();
        }
    }

    [TestMethod]
    public void TheAttachments_GiveTheFormat()
    {
        using var buffer = new PixelBuffer(kCVPixelFormatType_420YpCbCr10BiPlanarVideoRange);
        Assert.AreEqual(new VideoFormat { BitDepth = 10, UsesUpperBits = true }, VideoImage.FromPixelBuffer(Native, buffer.Native).Format);

        buffer.Attach("CVImageBufferYCbCrMatrix", "ITU_R_2020");
        buffer.Attach("CVImageBufferColorPrimaries", "ITU_R_2020");
        buffer.Attach("CVImageBufferTransferFunction", "SMPTE_ST_2084_PQ");
        buffer.Attach("CVImageBufferChromaLocationTopField", "TopLeft");
        var format = new VideoFormat { BitDepth = 10, UsesUpperBits = true, Matrix = VideoMatrix.Bt2020, Profile = ColorProfile.FromCicp(9, 16), ChromaPosition = ChromaPosition.TopLeft };
        var video = VideoImage.FromPixelBuffer(Native, buffer.Native);
        Assert.AreEqual(format, video.Format);
        Assert.AreEqual(new Rect32(0, 0, Width, Height), video.VisibleArea);

        // 24 bytes: the primaries and the white, then the brightest and the darkest light in steps of 0.0001
        var display = new byte[24];
        (display[17], display[18]) = (0x98, 0x96); // 1000 cd/m²: 0x00989680
        display[19] = 0x80;
        buffer.Attach("MasteringDisplayColorVolume", display);
        Assert.AreEqual(1000, VideoImage.FromPixelBuffer(Native, buffer.Native).Format.PeakLuminance);
        buffer.Attach("ContentLightLevelInfo", [0x03, 0x20, 0, 100]);
        Assert.AreEqual(format with { PeakLuminance = 800 }, VideoImage.FromPixelBuffer(Native, buffer.Native).Format);
        Assert.IsFalse(video.CanShow(buffer.Native));

        buffer.Attach("CVImageBufferTransferFunction", "ITU_R_2100_HLG");
        buffer.Attach("ContentLightLevelInfo", [1]); // Damaged
        buffer.Attach("MasteringDisplayColorVolume", [1, 2]);
        Assert.AreEqual(format with { Profile = ColorProfile.FromCicp(9, 18) }, VideoImage.FromPixelBuffer(Native, buffer.Native).Format);

        buffer.Attach("CVImageBufferYCbCrMatrix", "SMPTE_240M_1995");
        Assert.ThrowsExactly<ArgumentException>(() => VideoImage.FromPixelBuffer(Native, buffer.Native));
    }

    [TestMethod]
    public void TheCleanAperture_IsTheVisibleArea()
    {
        // 48 × 32 pixels, whose middle is 4 to the right and 6 below the one of the planes
        using var buffer = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        buffer.AttachCleanAperture(48, 32, 4, 6);
        var video = VideoImage.FromPixelBuffer(Native, buffer.Native);
        Assert.AreEqual(Rect32.FromSize(12, 14, 48, 32), video.VisibleArea);
        Assert.AreEqual(new Size32(48, 32), video.Size);
        Assert.IsTrue(video.CanShow(buffer.Native));
        using var other = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        Assert.IsFalse(video.CanShow(other.Native));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AVideo_KeepsAPixelBufferUntilTheGpuHasReadIt(bool hasUnretainedReferences)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, Width, Height);
        using var source = CreatePatchBuffer();
        using var first = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        using var second = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        Transfer(source, first, "ITU_R_709_2");
        Transfer(source, second, "ITU_R_709_2");
        var video = VideoImage.FromPixelBuffer(Native, first.Native);
        Assert.AreEqual(2, first.RetainCount);
        var recorder = new PictureRecorder();
        recorder.DrawImage(video, new(0, 0, Width, Height));
        using (new AutoreleasePool())
        {
            var commands = hasUnretainedReferences ? application.Queue.CommandBufferWithUnretainedReferences() : application.Queue.CommandBuffer();
            renderer.Render(commands, target.Texture, recorder);

            // The next frame is there before the application commits the last one, which other frames follow.
            video.SetPixelBuffer(Native, second.Native);
            Assert.IsGreaterThan(1, first.RetainCount);
            commands.Commit();
            commands.WaitUntilCompleted();
        }
        var pixels = target.GetPixels();
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255 }, pixels.AsSpan((12 * Width + 24) * 4, 4).ToArray());
        application.Submit(commands => renderer.Render(commands, target.Texture, recorder));
        application.Submit(commands => renderer.Render(commands, target.Texture, recorder));
        Assert.AreEqual(1, first.RetainCount);
        video.SetPlanes(new(new byte[Width * Height], Width, new byte[Width * Height / 2], Width));
        application.Submit(commands => renderer.Render(commands, target.Texture, recorder));
        application.Submit(commands => renderer.Render(commands, target.Texture, recorder));
        Assert.AreEqual(1, second.RetainCount);
    }

    [TestMethod]
    public void AVideoThatIsCollected_LetsGoOfItsPixelBuffer()
    {
        using var buffer = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        Create(buffer);
        for (var i = 0; i < 10 && buffer.RetainCount > 1; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.AreEqual(1, buffer.RetainCount);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Create(PixelBuffer buffer)
        {
            _ = VideoImage.FromPixelBuffer(Native, buffer.Native);
            Assert.AreEqual(2, buffer.RetainCount);
        }
    }

    [TestMethod]
    [DataRow("420v")]
    [DataRow("x420")]
    [DataRow("v0a8")]
    public void FramesOfAVideo_AllocateNothing(string format)
    {
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var target = new TestTarget(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, Width, Height);
        PixelBuffer[] buffers = [new(GetCode(format)), new(GetCode(format)), new(GetCode(format))];
        var video = VideoImage.FromPixelBuffer(Native, buffers[0].Native);
        var recorder = new PictureRecorder();
        recorder.DrawImage(video, new(0, 0, Width, Height));
        var picture = recorder.Finish();
        for (var i = 0; i < 60; i++)
        {
            Frame(i);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            Frame(i);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
        foreach (var buffer in buffers)
        {
            buffer.Dispose();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Frame(int i)
        {
            using var pool = new AutoreleasePool();
            if (video.CanShow(buffers[i % 3].Native))
            {
                video.SetPixelBuffer(Native, buffers[i % 3].Native);
            }
            var commands = application.Queue.CommandBuffer();
            renderer.Render(commands, target.Texture, picture);
            commands.Commit();
            commands.WaitUntilCompleted();
        }
    }

    [TestMethod]
    public void PlanesOfTheApplication_AreAVideo()
    {
        using var renderer = new MetalRenderer(Native);
        using var y = new TestTarget(MTLPixelFormat.MTLPixelFormatR8Unorm, Width, Height);
        using var u = new TestTarget(MTLPixelFormat.MTLPixelFormatR8Unorm, Width / 2, Height / 2);
        using var v = new TestTarget(MTLPixelFormat.MTLPixelFormatR8Unorm, Width / 2, Height / 2);
        using var uv = new TestTarget(MTLPixelFormat.MTLPixelFormatRG8Unorm, Width / 2, Height / 2);
        Fill(y, Width, 1, 235);
        Fill(u, Width / 2, 1, 128);
        Fill(v, Width / 2, 1, 128);
        Fill(uv, Width / 2, 2, 128);
        var video = new VideoImage(new(Width, Height), default) { HasAlpha = true };
        var recorder = new PictureRecorder();
        recorder.DrawImage(video, new(0, 0, Width, Height));
        foreach (var (alpha, show) in new (byte, Action)[]
        {
            (255, () => video.SetTextures(y.Texture, uv.Texture)), (255, () => video.SetTextures(y.Texture, u.Texture, v.Texture, default)),
            (235, () => video.SetTextures(y.Texture, uv.Texture, default, y.Texture)), (235, () => video.SetTextures(y.Texture, u.Texture, v.Texture, y.Texture)),
        })
        {
            show();
            var pixel = renderer.RenderToBitmap(recorder, new(Width, Height)).Pixels[..4].ToArray();
            CollectionAssert.AreEqual(new byte[] { 255, 255, 255, alpha }, pixel);
            video.SetPlanes(new(new byte[Width * Height], Width, new byte[Width * Height / 2], Width));
        }
        Assert.ThrowsExactly<ArgumentNullException>(() => video.SetTextures(default, uv.Texture));
        Assert.ThrowsExactly<ArgumentNullException>(() => video.SetTextures(y.Texture, default));
        Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(y.Texture, u.Texture)); // One number instead of a pair
        Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(u.Texture, uv.Texture)); // Too small

        static void Fill(TestTarget target, int width, int bytesPerPixel, byte value)
        {
            var pixels = new byte[width * bytesPerPixel * Height];
            pixels.AsSpan().Fill(value);
            fixed (byte* first = pixels)
            {
                target.Texture.ReplaceRegionMipmapLevelWithBytesBytesPerRow(MTLRegionMake2D(0, 0, (nuint)width, target.Texture.Height()), 0, first, (nuint)(width * bytesPerPixel));
            }
        }
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        using var buffer = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        using var alpha = new PixelBuffer(kCVPixelFormatType_420YpCbCr8VideoRange_8A_TriPlanar);
        using var full = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarFullRange);
        using var colors = new PixelBuffer(kCVPixelFormatType_32BGRA);
        using var packed = new PixelBuffer(kCVPixelFormatType_422YpCbCr8);
        using var small = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange, Width / 2);
        using var memory = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange, hasSurface: false);
        using var memoryColors = new PixelBuffer(kCVPixelFormatType_32BGRA, hasSurface: false);
        var video = VideoImage.FromPixelBuffer(Native, buffer.Native);
        Assert.ThrowsExactly<ArgumentNullException>(() => VideoImage.FromPixelBuffer(default, buffer.Native));
        Assert.ThrowsExactly<ArgumentNullException>(() => VideoImage.FromPixelBuffer(Native, default));
        Assert.ThrowsExactly<ArgumentNullException>(() => video.SetPixelBuffer(default, buffer.Native));
        Assert.ThrowsExactly<ArgumentNullException>(() => video.SetPixelBuffer(Native, default));
        Assert.ThrowsExactly<ArgumentNullException>(() => video.CanShow(default));
        foreach (var other in new[] { alpha, full, colors, packed, small, memory })
        {
            Assert.ThrowsExactly<ArgumentException>(() => video.SetPixelBuffer(Native, other.Native));
            Assert.AreEqual(1, other.RetainCount);
        }
        Assert.IsFalse(video.CanShow(alpha.Native) || video.CanShow(full.Native) || video.CanShow(small.Native));
        Assert.ThrowsExactly<ArgumentException>(() => video.CanShow(colors.Native));
        Assert.ThrowsExactly<ArgumentException>(() => VideoImage.FromPixelBuffer(Native, memory.Native));

        Assert.ThrowsExactly<ArgumentNullException>(() => new SurfaceTexture(default, new Size32(1, 1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SurfaceTexture(Native, default(IOSurfaceRef)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SurfaceTexture(Native, default(CVBufferRef)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SurfaceTexture(Native, new Size32(0, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SurfaceTexture(Native, new Size32(1, 16385)));
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceTexture(Native, new Size32(1, 1), MTLPixelFormat.MTLPixelFormatR8Unorm));
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceTexture(Native, buffer.Native));
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceTexture(Native, memoryColors.Native));
        Assert.ThrowsExactly<ArgumentException>(() => new SurfaceTexture(Native, CVPixelBufferGetIOSurface(buffer.Native)));
    }

    [TestMethod]
    public void AVideo_DoesNotShowACompressedBufferOfAnotherFormat()
    {
        using var buffer = new PixelBuffer(kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange);
        using var compressed = new PixelBuffer(GetCode("&xv0"));
        var video = VideoImage.FromPixelBuffer(Native, buffer.Native);
        Assert.ThrowsExactly<ArgumentException>(() => video.SetPixelBuffer(Native, compressed.Native));
        Assert.AreEqual(1, compressed.RetainCount);
    }

    // Four columns and two rows
    private static Picture CreatePatches(double alpha = 1)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < s_patches.Length; i++)
        {
            recorder.FillRect(RectF64.FromSize(i % 4 * 16, i / 4 * 24, 16, 24), s_patches[i].WithAlpha(alpha));
        }
        return recorder.Finish();
    }

    private static PixelBuffer CreatePatchBuffer()
    {
        var buffer = new PixelBuffer(kCVPixelFormatType_32BGRA);
        buffer.Attach("CVImageBufferColorPrimaries", "ITU_R_709_2");
        buffer.Attach("CVImageBufferTransferFunction", "ITU_R_709_2");
        using var application = new TestApplication();
        using var renderer = new MetalRenderer(application.Queue);
        using var surface = new SurfaceTexture(Native, buffer.Native);
        application.Submit(commands => renderer.Render(commands, surface.Texture, CreatePatches()));
        return buffer;
    }

    // The middle of each one, where no other color has an effect
    private static void AssertPatches(Bitmap bitmap, int tolerance)
    {
        for (var i = 0; i < s_patches.Length; i++)
        {
            var pixel = bitmap.Pixels.Slice(((i / 4 * 24 + 12) * Width + i % 4 * 16 + 8) * 4, 4);
            var expected = CreateBytes(s_patches[i]);
            for (var channel = 0; channel < 4; channel++)
            {
                Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(pixel[channel] - expected[channel]),
                    $"Patch {i}: {string.Join(", ", pixel.ToArray())} instead of {string.Join(", ", expected)}");
            }
        }

        static byte[] CreateBytes(Color color)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 1, 1), color);
            return recorder.Finish().ToBitmap(new(1, 1)).Pixels.ToArray();
        }
    }

    private static uint GetCode(string format) => (uint)(format[0] << 24 | format[1] << 16 | format[2] << 8 | format[3]);

    private static void Transfer(PixelBuffer source, PixelBuffer destination, string matrix)
    {
        Assert.AreEqual(0, VTPixelTransferSessionCreate(0, out var session));
        using var key = new NativeString("DestinationYCbCrMatrix");
        using var value = new NativeString(matrix);
        Assert.AreEqual(0, VTSessionSetProperty(session, key.Handle, value.Handle));
        Assert.AreEqual(0, VTPixelTransferSessionTransferImage(session, source.Native.Handle, destination.Native.Handle));
        CFRelease((void*)session);
    }

    [LibraryImport("/System/Library/Frameworks/VideoToolbox.framework/VideoToolbox")]
    private static partial int VTPixelTransferSessionCreate(nint allocator, out nint session);

    [LibraryImport("/System/Library/Frameworks/VideoToolbox.framework/VideoToolbox")]
    private static partial int VTPixelTransferSessionTransferImage(nint session, nint source, nint destination);

    [LibraryImport("/System/Library/Frameworks/VideoToolbox.framework/VideoToolbox")]
    private static partial int VTSessionSetProperty(nint session, nint key, nint value);

    private sealed class NativeString(string text) : IDisposable
    {
        public nint Handle { get; } = Create(text);

        public void Dispose() => CFRelease((void*)Handle);

        private static nint Create(string text)
        {
            fixed (char* characters = text)
            {
                return CFStringCreateWithCharacters(default, (ushort*)characters, text.Length).Handle;
            }
        }
    }

    private sealed class PixelBuffer : IDisposable
    {
        public PixelBuffer(uint format, int width = Width, bool hasSurface = true)
        {
            var (keys, values) = (kCFTypeDictionaryKeyCallBacks, kCFTypeDictionaryValueCallBacks);
            var attributes = CFDictionaryCreateMutable(default, 0, &keys, &values);
            var empty = CFDictionaryCreateMutable(default, 0, &keys, &values);
            if (hasSurface)
            {
                CFDictionarySetValue(attributes, (void*)kCVPixelBufferIOSurfacePropertiesKey.Handle, (void*)empty.Handle);
            }
            CVBufferRef buffer;
            var result = CVPixelBufferCreate(default, (nuint)width, Height, format, new(attributes.Handle), &buffer);
            CFRelease((void*)attributes.Handle);
            CFRelease((void*)empty.Handle);
            if (result == kCVReturnInvalidPixelFormat && (char)(format >> 24) is '&' or '-')
            {
                Assert.Inconclusive("A virtual Mac has no compressed surfaces.");
            }
            Assert.AreEqual(0, result);
            Native = buffer;
        }

        public CVBufferRef Native { get; }

        public long RetainCount => CFGetRetainCount((void*)Native.Handle);

        public byte[] GetPixel(int x, int y)
        {
            CVPixelBufferLockBaseAddress(Native, (CVPixelBufferLockFlags)1);
            var pixel = new Span<byte>((byte*)CVPixelBufferGetBaseAddress(Native) + y * (long)CVPixelBufferGetBytesPerRow(Native) + x * 4, 4).ToArray();
            CVPixelBufferUnlockBaseAddress(Native, (CVPixelBufferLockFlags)1);
            return pixel;
        }

        public void Attach(string key, string value)
        {
            using var text = new NativeString(value);
            Attach(key, text.Handle);
        }

        public void Attach(string key, byte[] value)
        {
            fixed (byte* bytes = value)
            {
                var data = CFDataCreate(default, bytes, value.Length);
                Attach(key, data.Handle);
                CFRelease((void*)data.Handle);
            }
        }

        public void AttachCleanAperture(double width, double height, double x, double y)
        {
            var (keys, values) = (kCFTypeDictionaryKeyCallBacks, kCFTypeDictionaryValueCallBacks);
            var area = CFDictionaryCreateMutable(default, 0, &keys, &values);
            foreach (var (name, number) in new[] { ("Width", width), ("Height", height), ("HorizontalOffset", x), ("VerticalOffset", y) })
            {
                using var key = new NativeString(name);
                var value = CFNumberCreate(default, CFNumberType.kCFNumberDoubleType, &number);
                CFDictionarySetValue(area, (void*)key.Handle, (void*)value.Handle);
                CFRelease((void*)value.Handle);
            }
            Attach("CVCleanAperture", area.Handle);
            CFRelease((void*)area.Handle);
        }

        public void Dispose() => CFRelease((void*)Native.Handle);

        private void Attach(string key, nint value)
        {
            using var name = new NativeString(key);
            CVBufferSetAttachment(Native, new(name.Handle), (void*)value, CVAttachmentMode.kCVAttachmentMode_ShouldPropagate);
        }
    }
}
