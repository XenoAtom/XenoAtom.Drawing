using System.Runtime.Versioning;
using Pomme;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Metal;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace Gallery;

/// <summary>Draws pictures into bitmaps with Metal.</summary>
[SupportedOSPlatform("macos26.0")]
internal sealed class MetalTarget : IDisposable
{
    private readonly MetalRenderer _renderer = new();

    /// <summary>Draws a picture into a bitmap with 8 bits in sRGB.</summary>
    public Bitmap Draw(PictureRecorder recorder, Size32 size, in RenderOptions options) => _renderer.RenderToBitmap(recorder, size, options);

    /// <summary>Draws a picture into a bitmap with the colors of Display P3.</summary>
    public unsafe Bitmap DrawDisplayP3(PictureRecorder recorder, Size32 size, in RenderOptions options)
    {
        using var pool = new AutoreleasePool();
        var descriptor = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB, (nuint)size.Width, (nuint)size.Height, false);
        descriptor.SetUsage(MTLTextureUsage.MTLTextureUsageRenderTarget);
        descriptor.SetStorageMode(MTLStorageMode.MTLStorageModeShared);
        var texture = _renderer.Device.NewTextureWithDescriptor(descriptor);
        try
        {
            var commands = _renderer.CommandQueue.CommandBuffer();
            _renderer.Render(commands, texture, recorder, options with { Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3 } });
            commands.Commit();
            commands.WaitUntilCompleted();
            var stride = size.Width * 4;
            var pixels = new byte[stride * size.Height];
            fixed (byte* first = pixels)
            {
                texture.GetBytesBytesPerRowFromRegionMipmapLevel(first, (nuint)stride, MTLRegionMake2D(0, 0, (nuint)size.Width, (nuint)size.Height), 0);
            }
            return new Bitmap(size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, pixels, stride);
        }
        finally
        {
            objc_release(new(texture.Handle));
        }
    }

    public void Dispose() => _renderer.Dispose();
}
