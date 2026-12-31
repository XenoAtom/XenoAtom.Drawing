using System.Numerics;

namespace XenoAtom.Drawing.Gpu.Tests;

internal sealed partial class VideoImageTests
{
    [TestMethod]
    [DataRow(PixelFormat.NV12, 8)]
    [DataRow(PixelFormat.P010, 10)]
    public void PlanesOfOneTexture_AreLikeTwoTextures(PixelFormat textureFormat, int bitDepth)
    {
        if (!Device.GetPixelFormatSupport(textureFormat, TextureKind.Texture2D, TextureUsage.Sampled, out var properties))
        {
            Assert.Inconclusive($"The device does not have {textureFormat}.");
        }
        var random = new Random(3);
        var format = new VideoFormat { BitDepth = bitDepth, UsesUpperBits = bitDepth > 8 };
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(Width, Height);
        foreach (var size in new Size32[] { new(2, 2), new(30, 18), s_size })
        {
            using var frame = TestVideo.CreateRandom(random, size, format, hasPairs: true, hasAlpha: false);
            var video = new VideoImage(size, format);
            video.SetTextures(frame.CreateTextures(Device));
            var expected = Draw(renderer, target, video);
            video.SetTextures(frame.CreatePlanarTexture(Device, textureFormat, Math.Min(2, properties.MaxArrayLayers)));
            CollectionAssert.AreEqual(expected, Draw(renderer, target, video), $"{size}");
        }
    }

    [TestMethod]
    public void TexturesFromElsewhere_AreReadOnlyByTheCommandsOfAFrame()
    {
        // The images stand for those of a decoder. XenoAtom.Graphics refuses any submission that uses them without acquiring them, such as one of the renderer.
        var description = TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled | TextureUsage.RenderTarget);
        var descriptionUV = description with { Width = Width / 2, Height = Height / 2, Format = PixelFormat.R8_G8_UNorm };
        using var imageY = Device.CreateTexture(description);
        using var imageUV = Device.CreateTexture(descriptionUV);
        using var y = Device.WrapTexture(description, imageY.Handle);
        using var uv = Device.WrapTexture(descriptionUV, imageUV.Handle);
        using var viewY = Device.CreateTextureView(y);
        using var viewUV = Device.CreateTextureView(uv);
        using var framebufferY = Device.CreateFramebuffer(new FramebufferDescription(null, y));
        using var framebufferUV = Device.CreateFramebuffer(new FramebufferDescription(null, uv));
        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device);
        var (video, outside) = (new VideoImage(s_size, default), new ExternalTextureState(TextureLayout.General));
        ExternalTextureTransfer[] transfers = [new(y, outside), new(uv, outside)];
        foreach (var value in new[] { 60, 180 })
        {
            using var decoder = Device.CreateCommandBuffer();
            decoder.Begin();
            decoder.SetFramebuffer(framebufferY);
            decoder.ClearColorTarget(0, new(value / 255f, 0, 0, 1));
            decoder.SetFramebuffer(framebufferUV);
            decoder.ClearColorTarget(0, new(128 / 255f, 128 / 255f, 0, 1));
            decoder.End();
            Device.Submit(new SubmitDescription
            {
                CommandBuffers = [decoder],
                AcquiredTextures = [new(y, ExternalTextureState.Discarded), new(uv, ExternalTextureState.Discarded)],
                ReleasedTextures = transfers,
            });
            video.SetTextures(new(viewY, viewUV));

            // The second frame shows the same planes, and needs smaller levels.
            var recorder = new PictureRecorder();
            recorder.DrawImage(video, s_all);
            for (var i = 0; i < 2; i++)
            {
                target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, recorder, default));
                AssertGray(value, target.Submit<Vector4>(new SubmitDescription { CommandBuffers = [target.Commands], AcquiredTextures = transfers, ReleasedTextures = transfers }));
                recorder.DrawImage(video, new(0, 0, 8, 6), new() { Filter = ImageFilter.LinearMipmap });
            }
        }
    }
}
