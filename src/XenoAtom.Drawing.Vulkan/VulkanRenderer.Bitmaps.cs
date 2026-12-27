// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

public sealed partial class VulkanRenderer
{
    /// <summary>Draws a picture into a new bitmap, and waits for the GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, int, int, in RenderOptions)" path="/remarks" />
    /// <param name="picture">What to draw.</param>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is not positive, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, int width, int height) => RenderToBitmap(picture, width, height, default);

    /// <summary>Draws a picture into a new bitmap, and waits for the GPU.</summary>
    /// <remarks>
    /// <para>
    /// This is for files and tests, not for the frames of a window: each call creates a texture, waits until the GPU has drawn into it, and copies its
    /// pixels. For frames, or with a command buffer of your own, call <see cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)"/>.
    /// </para>
    /// <para>
    /// As with <see cref="Picture.ToBitmap(int, int, in RenderOptions)"/>, which needs no GPU, the format is <see cref="BitmapFormat.Rgba8Srgb"/>. Without a
    /// <see cref="RenderOptions.Background"/>, the bitmap is transparent where the picture draws nothing. A new bitmap is transparent outside of the
    /// <see cref="RenderOptions.Area"/>, and needs no <see cref="RenderOptions.Background"/> for it. Its alpha is <see cref="BitmapAlpha.Straight"/>, as
    /// a PNG has it, or <see cref="BitmapAlpha.Opaque"/> if all pixels are opaque.
    /// </para>
    /// <para>
    /// The GPU multiplies the colors by their alpha and rounds them to 8 bits. So a color is less exact the more transparent it is, which nobody sees
    /// when the bitmap is drawn.
    /// </para>
    /// </remarks>
    /// <param name="picture">What to draw.</param>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is not positive, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, int width, int height, in RenderOptions options) => RenderToBitmap(picture, width, height, options, out _);

    /// <summary>Draws a picture into a new bitmap, waits for the GPU, and says whether everything is in it.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, int, int, in RenderOptions)" path="/remarks" />
    /// <param name="picture">What to draw.</param>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <param name="result">Gets whether everything was drawn, and with full quality, or which limits were reached.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is not positive, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, int width, int height, in RenderOptions options, out RenderResult result)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return RenderToBitmap(picture.Content, width, height, options, options.GetSlots(picture), out result);
    }

    /// <summary>Draws what is in a recorder into a new bitmap, and waits for the GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, int, int, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is not positive, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, int width, int height) => RenderToBitmap(recorder, width, height, default);

    /// <summary>Draws what is in a recorder into a new bitmap, and waits for the GPU.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, int, int, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is not positive, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, int width, int height, in RenderOptions options) => RenderToBitmap(recorder, width, height, options, out _);

    /// <summary>Draws what is in a recorder into a new bitmap, waits for the GPU, and says whether everything is in it.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, int, int, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <param name="result">Gets whether everything was drawn, and with full quality, or which limits were reached.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is not positive, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, int width, int height, in RenderOptions options, out RenderResult result)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return RenderToBitmap(recorder.Content, width, height, options, options.GetSlots(recorder), out result);
    }

    private Bitmap RenderToBitmap(in PictureContent content, int width, int height, in RenderOptions options, FrameSlots? slots, out RenderResult result)
    {
        options.CheckFrame();
        const BitmapFormat format = BitmapFormat.Rgba8Srgb;
        if (!options.Output.IsDefault && (options.Output.Primaries is not (ColorPrimaries.Automatic or ColorPrimaries.Srgb) || options.Output.Curve is not (OutputCurve.Automatic or OutputCurve.Srgb)))
        {
            throw new ArgumentException("RenderToBitmap creates an Rgba8Srgb bitmap and only accepts sRGB output.", nameof(options));
        }
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        CheckLimit(width, nameof(width));
        CheckLimit(height, nameof(height));
        var size = new Size32(width, height);
        var pixels = BitmapMemory.Allocate(size, format, BitmapAlpha.Straight);

        var description = TextureDescription.Texture2D((uint)width, (uint)height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
        using var texture = _device.CreateTexture(description);
        using var framebuffer = _device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var staging = _device.CreateTexture(description with { Usage = TextureUsage.Staging });
        using var commands = _device.CreateCommandBuffer();
        commands.Begin();
        result = Render(commands, framebuffer, content, options with { Background = options.Background ?? default(Color) }, slots); // A new target is transparent too
        commands.CopyTexture(texture, staging);
        commands.End();
        _device.Submit(commands).Wait();

        var stride = width * format.BytesPerPixel;
        var mapped = _device.Map<byte>(staging, MapMode.Read);
        BitmapMemory.CopyRows(mapped.Span, (int)mapped.MappedResource.RowPitch, pixels, stride, stride, height);
        _device.Unmap(staging);
        return PixelKernels.IsOpaque8(pixels)
            ? Bitmap.FromArray(pixels, size, format, BitmapAlpha.Opaque)
            : Bitmap.FromArray(pixels, size, format, BitmapAlpha.PremultipliedLinear).ConvertTo(format, BitmapAlpha.Straight);

        void CheckLimit(int value, string name)
        {
            var limit = _device.Adapter.Limits.MaxRenderTargetSize;
            if (value > limit)
            {
                throw new ArgumentOutOfRangeException(name, value, $"This device can draw into at most {limit} pixels in each direction.");
            }
        }
    }
}
