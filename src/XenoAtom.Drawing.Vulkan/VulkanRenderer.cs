// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Gpu;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws pictures with a <see cref="GraphicsDevice"/>.</summary>
/// <remarks>
/// <para>
/// Keep one renderer for all frames, and the <see cref="GeometryPath"/>, <see cref="Bitmap"/> and <see cref="Picture"/> objects too: what a
/// frame draws again is still on the GPU. A path can also be at another place if it moved by whole pixels. One thread at a time can use a
/// renderer. For many new paths, it takes threads of the thread pool to help.
/// </para>
/// <para>
/// Give the framebuffer a depth target. It is not needed for a right picture, but with it the GPU skips what opaque shapes hide, which can
/// halve its time. The renderer clears it.
/// </para>
/// <para>
/// The color target has a format with sRGB, such as <see cref="PixelFormat.B8_G8_R8_A8_UNorm_SRgb"/>, or one with floats, which get linear
/// light. Other formats with 8, 10 or 16 bits, such as <see cref="PixelFormat.B8_G8_R8_A8_UNorm"/>, get the numbers of sRGB. Because the GPU
/// cannot blend these in linear light, the picture is first drawn into another target, unless <see cref="RenderOptions.BlendSpace"/> says
/// that the numbers themselves are mixed. For a target without floats, the numbers of a color are clipped to the range from 0 to 1 before that.
/// </para>
/// </remarks>
public sealed class VulkanRenderer : IDisposable
{
    private readonly GpuRenderer _renderer;

    /// <summary>Creates a renderer.</summary>
    /// <param name="device">The device.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    public VulkanRenderer(GraphicsDevice device) => _renderer = new(device);

    /// <summary>Creates a renderer with budgets for its caches.</summary>
    /// <param name="device">The device shared by all targets of this renderer.</param>
    /// <param name="budgets">What to keep between frames. Each unset budget uses the usual limit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    public VulkanRenderer(GraphicsDevice device, in CacheBudgets budgets) => _renderer = new(device, budgets);

    /// <summary>Records the commands that draw a picture into a framebuffer.</summary>
    /// <remarks>
    /// <para>
    /// The command buffer can be submitted later, more than once, or never, also after the renderer is disposed. Only what the renderer
    /// prepares for its tiles and images is submitted at once, with commands of its own.
    /// </para>
    /// <para>
    /// The pixels of a <see cref="WritableBitmap"/> are the ones that it has now. If another thread writes to it, this call waits.
    /// </para>
    /// <para>
    /// If the picture draws something or has a <see cref="RenderOptions.Background"/>, the command buffer has the framebuffer afterwards, with the
    /// viewport, the scissor and the render area of all its pixels, but another pipeline and other resources than before.
    /// </para>
    /// <para>
    /// With a <see cref="RenderOptions.Area"/>, the pixels in it are the same as after a frame without it, and the others keep what they have. The
    /// framebuffer must still have the pixels of an earlier frame: an image of a swapchain has the ones of the last time when it was shown.
    /// </para>
    /// </remarks>
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target. Or the options have an area without a background, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// This option needs a sampleable 2D texture with one layer and one level, in its own format, which mixes in the given blend space.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, Picture picture, in RenderOptions options) => _renderer.Render(commands, framebuffer, picture, options);

    /// <summary>Records the commands that draw what is in a recorder into a framebuffer.</summary>
    /// <inheritdoc cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target. Or the options have an area without a background, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// This option needs a sampleable 2D texture with one layer and one level, in its own format, which mixes in the given blend space.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder, in RenderOptions options) => _renderer.Render(commands, framebuffer, recorder, options);

    /// <summary>Frees the memory that the next frame can get again: tiles, images, layers and lists. The pipelines stay.</summary>
    /// <remarks>
    /// <para>
    /// Call it when the window is hidden or minimized, or when the system asks for memory. A renderer only looks for old things when it draws, so
    /// without this call, it keeps what the last frames had. Complete frames at full quality have the same pixels after a trim.
    /// The next frame takes as long as a first one, except for the pipelines.
    /// </para>
    /// <para>
    /// The GPU can still draw the frames before: what they need goes when they are done. A command buffer can be submitted again, so it also
    /// keeps what its recording needs, until the next <see cref="CommandBuffer.Begin()"/>. Call <see cref="CommandBuffer.Reset"/> on the ones of
    /// the last frames to free this too.
    /// </para>
    /// </remarks>
    /// <exception cref="GraphicsException">The device fails, or has no memory for the small buffers that the renderer always has. It can still draw.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    public void Trim() => _renderer.Trim();

    /// <inheritdoc />
    public void Dispose() => _renderer.Dispose();

    /// <summary>Records the commands that draw a picture over what is in a framebuffer. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, Picture picture) => _renderer.Render(commands, framebuffer, picture);

    /// <summary>Records the commands that draw what is in a recorder, over what is in a framebuffer. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder) => _renderer.Render(commands, framebuffer, recorder);

    /// <summary>Draws a picture into a new bitmap, and waits for the GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="picture">What to draw.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, Size32 size) => _renderer.RenderToBitmap(picture, size);

    /// <summary>Draws a picture into a new bitmap, and waits for the GPU.</summary>
    /// <remarks>
    /// <para>
    /// This is for files and tests, not for the frames of a window: each call creates a texture, waits until the GPU has drawn into it, and copies its
    /// pixels. For frames, or with a command buffer of your own, call <see cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)"/>.
    /// </para>
    /// <para>
    /// As with <see cref="Picture.ToBitmap(Size32, in RenderOptions)"/>, which needs no GPU, the format is <see cref="BitmapFormat.Rgba8Srgb"/>. Without a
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
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, Size32 size, in RenderOptions options) => _renderer.RenderToBitmap(picture, size, options);

    /// <summary>Draws a picture into a new bitmap, waits for the GPU, and says whether everything is in it.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="picture">What to draw.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <param name="result">Gets whether everything was drawn, and with full quality, or which limits were reached.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, Size32 size, in RenderOptions options, out RenderResult result) => _renderer.RenderToBitmap(picture, size, options, out result);

    /// <summary>Draws what is in a recorder into a new bitmap, and waits for the GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size) => _renderer.RenderToBitmap(recorder, size);

    /// <summary>Draws what is in a recorder into a new bitmap, and waits for the GPU.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size, in RenderOptions options) => _renderer.RenderToBitmap(recorder, size, options);

    /// <summary>Draws what is in a recorder into a new bitmap, waits for the GPU, and says whether everything is in it.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale and its background.</param>
    /// <param name="result">Gets whether everything was drawn, and with full quality, or which limits were reached.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size, in RenderOptions options, out RenderResult result) => _renderer.RenderToBitmap(recorder, size, options, out result);

    /// <summary>Creates a transparent surface that mixes linear light and submits its own commands.</summary>
    /// <param name="size">The width and height in pixels.</param>
    /// <returns>A surface that draws with this renderer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or exceeds the limit of the device.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or device is disposed.</exception>
    /// <exception cref="GraphicsException">The device fails or cannot create the surface.</exception>
    public DrawingSurface CreateSurface(Size32 size) => _renderer.CreateSurface(size);

    /// <summary>Creates a surface that keeps its pixels on this device. Dispose it before the renderer.</summary>
    /// <param name="size">The width and height in pixels.</param>
    /// <param name="options">How to store and mix the colors.</param>
    /// <returns>A surface that draws with this renderer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or exceeds the limit of the device.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The blend space does not exist.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or device is disposed.</exception>
    /// <exception cref="GraphicsException">The device fails or cannot create the surface.</exception>
    public DrawingSurface CreateSurface(Size32 size, in SurfaceOptions options) => _renderer.CreateSurface(size, options);

    /// <summary>Creates the pipelines that a picture needs, on another thread, so that the first frame with it does not wait for them.</summary>
    /// <param name="picture">The picture. All in it counts: layers with their filters and blend modes, planes, pictures, videos, and what its image slots show now.</param>
    /// <param name="cancellationToken">Stops preparing remaining pipelines. A pipeline already being created finishes first.</param>
    /// <returns>A task that ends when all is there. It has the exception if something cannot be created.</returns>
    /// <remarks>
    /// <para>
    /// The next frame should have a target with the same format and the same options as the last one, because the pipelines are the ones for these. The last frame can
    /// also be one that a <see cref="DrawingSurface"/> has drawn. A program that draws into targets of several kinds gives the next one to
    /// <see cref="PrepareAsync(Picture, OutputDescription, in RenderOptions, CancellationToken)"/>.
    /// </para>
    /// <para>
    /// Before the first frame, nothing is known of the target. This method then only prepares the layers and the filters, in linear light, for a target with numbers
    /// from 0 to 1. The other overload also prepares the target.
    /// </para>
    /// <para>
    /// Without this call, or before its task ends, frames are right too: they create what they need, and the first one takes longer. An error in the task stops no
    /// later frame, which tries it again. The call itself only reads the picture, and belongs on the thread that renders. If all is there, its task has ended.
    /// Two rare things are always left to the frame: what the glyphs of a color font need, and an <see cref="RenderOptions.Area"/> with a transparent background.
    /// </para>
    /// <para>
    /// The pipelines stay until <see cref="Dispose"/>, which waits for the one that is being created. A task that has not created the others then ends with an
    /// <see cref="ObjectDisposedException"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Task PrepareAsync(Picture picture, CancellationToken cancellationToken = default) => _renderer.PrepareAsync(picture, cancellationToken);

    /// <summary>Creates the pipelines that a picture needs in a target, on another thread, so that the first frame does not wait for them.</summary>
    /// <param name="picture">The picture, as for <see cref="PrepareAsync(Picture, CancellationToken)"/>, whose remarks count here too.</param>
    /// <param name="target">The target of the frame: <see cref="Framebuffer.OutputDescription"/>, or that of a swapchain.</param>
    /// <param name="options">The options of the frame.</param>
    /// <param name="cancellationToken">Stops preparing remaining pipelines. A pipeline already being created finishes first.</param>
    /// <returns>A task that ends when all is there. It has the exception if something cannot be created.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">A frame cannot have this target, or not with these options.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Task PrepareAsync(Picture picture, OutputDescription target, in RenderOptions options, CancellationToken cancellationToken = default) => _renderer.PrepareAsync(picture, target, options, cancellationToken);

    /// <summary>Gets the number of the last frame: 1 for the first call that draws a picture with this renderer, and 0 before it.</summary>
    /// <remarks>
    /// Read it after a call to know which <see cref="GpuFrameTime"/> belongs to it. What draws into a new bitmap or a <see cref="DrawingSurface"/> is a frame
    /// too. A surface can need several for a recording with many blend modes. A call that throws before it begins to draw, such as for a wrong argument, is none.
    /// </remarks>
    public long FrameNumber => _renderer.FrameNumber;

    /// <summary>Gets or sets whether each frame fills <see cref="LastStatistics"/>. At first, it does not, and then a frame takes as long as if this did not exist.</summary>
    /// <remarks>Set it between two frames. The numbers change no pixel, and to collect them allocates nothing.</remarks>
    public bool CollectsStatistics
    {
        get => _renderer.CollectsStatistics;
        set => _renderer.CollectsStatistics = value;
    }

    /// <summary>
    /// Gets what the last frame did, or <see langword="null"/> without <see cref="CollectsStatistics"/>, before the first frame, or if an exception has ended the last one.
    /// </summary>
    /// <remarks>The renderer replaces them with the next frame. They are complete when the commands are recorded, before the GPU draws them.</remarks>
    public RenderStatistics? LastStatistics => _renderer.LastStatistics;

    /// <summary>Gets whether the GPU and its driver can measure times, so that <see cref="MeasuresGpuTime"/> can be set.</summary>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="GraphicsDeviceLostException">The device is lost.</exception>
    public bool CanMeasureGpuTime => _renderer.CanMeasureGpuTime;

    /// <summary>Gets or sets whether the GPU measures how long it takes for each frame, for <see cref="ReadGpuTimes"/>. At first, it does not.</summary>
    /// <remarks>
    /// A measured frame begins and ends with a time that the GPU writes. This ends the rendering pass of the caller, so what is drawn before and after the
    /// picture is not in one pass with it. That can take a GPU that draws in tiles a little longer. The pixels are the same. Do not submit a measured frame again
    /// while the GPU still draws it, because both would write the same times.
    /// </remarks>
    /// <exception cref="NotSupportedException">It is set to <see langword="true"/>, but <see cref="CanMeasureGpuTime"/> is <see langword="false"/>.</exception>
    /// <exception cref="ObjectDisposedException">It is set, and the renderer is disposed.</exception>
    /// <exception cref="GraphicsDeviceLostException">It is set to <see langword="true"/>, and the device is lost.</exception>
    public bool MeasuresGpuTime
    {
        get => _renderer.MeasuresGpuTime;
        set => _renderer.MeasuresGpuTime = value;
    }

    /// <summary>Reads how long the GPU took for the frames that it has finished since the last call. This never waits.</summary>
    /// <remarks>
    /// <para>
    /// The GPU draws a frame after it is submitted, so the times come some frames later. Some drivers, such as MoltenVK, show a time only a moment after the commands have
    /// ended, also if you have waited for them. <see cref="GpuFrameTime.FrameNumber"/> says to which frame a time belongs.
    /// Each time is given once. Call this in each frame, or when you need the times: the renderer keeps the last 64.
    /// </para>
    /// <para>
    /// A frame can have no time. This is so if its commands are never submitted, if nothing is drawn because its area is empty, or if 16 earlier frames have command buffers that
    /// were not begun again or reset. After that, a frame without a time still counts among these 16 for 8 more measured frames, because its time can come late. If the same commands are submitted several times, the time is the one of a single submission.
    /// </para>
    /// <para>
    /// A time contains the commands that the renderer records into the command buffer of the caller, which can also convert a video or draw a picture image. It does
    /// not contain what the renderer submits itself, such as new images and glyphs. Other programs that use the GPU at the same time can make it longer.
    /// </para>
    /// </remarks>
    /// <param name="times">Gets the times in the order of the frames. If there are more, the next call gives the others. A later call can also give the late time of an earlier frame.</param>
    /// <returns>How many times were written, or 0 if there is none yet.</returns>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="GraphicsDeviceLostException">The device is lost.</exception>
    public int ReadGpuTimes(Span<GpuFrameTime> times) => _renderer.ReadGpuTimes(times);
}
