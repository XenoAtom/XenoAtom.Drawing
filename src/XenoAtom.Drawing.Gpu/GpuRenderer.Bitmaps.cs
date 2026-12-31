// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Gpu;

internal sealed partial class GpuRenderer
{
    /// <summary>See the member with this name of the public renderer.</summary>
    public Bitmap RenderToBitmap(Picture picture, Size32 size) => RenderToBitmap(picture, size, default);

    /// <summary>See the member with this name of the public renderer.</summary>
    public Bitmap RenderToBitmap(Picture picture, Size32 size, in RenderOptions options) => RenderToBitmap(picture, size, options, out _);

    /// <summary>See the member with this name of the public renderer.</summary>
    public Bitmap RenderToBitmap(Picture picture, Size32 size, in RenderOptions options, out RenderResult result)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return RenderToBitmap(picture.Content, size, options, options.GetSlots(picture), out result);
    }

    /// <summary>See the member with this name of the public renderer.</summary>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size) => RenderToBitmap(recorder, size, default);

    /// <summary>See the member with this name of the public renderer.</summary>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size, in RenderOptions options) => RenderToBitmap(recorder, size, options, out _);

    /// <summary>See the member with this name of the public renderer.</summary>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size, in RenderOptions options, out RenderResult result)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return RenderToBitmap(recorder.Content, size, options, options.GetSlots(recorder), out result);
    }

    private Bitmap RenderToBitmap(in PictureContent content, Size32 size, in RenderOptions options, FrameSlots? slots, out RenderResult result)
    {
        options.CheckNewSrgbBitmap();
        const BitmapFormat format = BitmapFormat.Rgba8Srgb;
        ObjectDisposedException.ThrowIf(_isDisposed, typeof(PublicRenderer));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        CheckLimit(size.Width);
        CheckLimit(size.Height);
        var pixels = BitmapMemory.Allocate(size, format, BitmapAlpha.Straight);

        var description = TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
        using var texture = _device.CreateTexture(description);
        using var framebuffer = _device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var staging = _device.CreateTexture(description with { Usage = TextureUsage.Staging });
        using var commands = _device.CreateCommandBuffer();
        commands.Begin();
        result = Render(commands, framebuffer, content, options with { Background = options.Background ?? default(Color) }, slots); // A new target is transparent too
        commands.CopyTexture(texture, staging);
        commands.End();
        _device.Submit(commands).Wait();

        var stride = size.Width * format.BytesPerPixel;
        var mapped = _device.Map<byte>(staging, MapMode.Read);
        BitmapMemory.CopyRows(mapped.Span, (int)mapped.MappedResource.RowPitch, pixels, stride, stride, size.Height);
        _device.Unmap(staging);
        return PixelKernels.IsOpaque8(pixels)
            ? Bitmap.FromArray(pixels, size, format, BitmapAlpha.Opaque)
            : Bitmap.FromArray(pixels, size, format, BitmapAlpha.PremultipliedLinear).ConvertTo(format, BitmapAlpha.Straight);

        void CheckLimit(int value)
        {
            var limit = _device.Adapter.Limits.MaxRenderTargetSize;
            if (value > limit)
            {
                throw new ArgumentOutOfRangeException(nameof(size), value, $"This device can draw into at most {limit} pixels in each direction.");
            }
        }
    }
}
