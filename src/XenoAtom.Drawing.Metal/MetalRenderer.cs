// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Pomme;
using XenoAtom.Drawing.Gpu;
using XenoAtom.Drawing.Metal.Graphics;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Metal;

/// <summary>Draws pictures with Metal.</summary>
/// <remarks>
/// <para>
/// Keep one renderer for all frames, and the <see cref="GeometryPath"/>, <see cref="Bitmap"/> and <see cref="Picture"/> objects too: what a
/// frame draws again is still on the GPU. A path can also be at another place if it moved by whole pixels. One thread at a time can use a
/// renderer. For many new paths, it takes threads of the thread pool to help.
/// </para>
/// <para>
/// The target is a texture with <c>MTLTextureUsageRenderTarget</c>, such as the one of a <c>CAMetalDrawable</c>. Its format has sRGB, such as
/// <c>MTLPixelFormatBGRA8Unorm_sRGB</c>, or floats, which get linear light. Other formats with 8, 10 or 16 bits, such as <c>MTLPixelFormatBGRA8Unorm</c>, get
/// the numbers of sRGB. Because the GPU cannot blend these in linear light, the picture is first drawn into another target, unless
/// <see cref="RenderOptions.BlendSpace"/> says that the numbers themselves are mixed. For a target without floats, the numbers of a color are clipped to the
/// range from 0 to 1 before that.
/// </para>
/// <para>
/// This needs a Mac with Apple silicon and macOS 26 or later. The types of Metal are the ones of Pomme. They only have the pointer of an object, so an object of
/// another library works too: <c>new MTLTextureProtocol(pointer)</c>.
/// </para>
/// </remarks>
public sealed class MetalRenderer : IDisposable
{
    // Windows that take turns can have so many sizes before a depth is created again.
    private const int MaxDepths = 4;

    private readonly GraphicsDevice _device;
    private readonly GpuRenderer _renderer;
    private readonly CommandBuffer _commands;
    private readonly Texture _target;
    private readonly Framebuffer _framebuffer;
    private readonly List<Texture> _depths = [];
    private bool _isDisposed;

    /// <summary>Creates a renderer for the GPU of this computer, with a command queue of its own.</summary>
    /// <exception cref="PlatformNotSupportedException">The computer has no GPU with Metal, or none of Apple.</exception>
    /// <exception cref="MetalException">Metal cannot create what the renderer needs.</exception>
    public MetalRenderer() : this(CreateDevice(), default(CacheBudgets))
    {
    }

    /// <summary>Creates a renderer with a command queue of its own.</summary>
    /// <param name="device">The GPU.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    /// <exception cref="PlatformNotSupportedException">The GPU is not one of Apple.</exception>
    /// <exception cref="MetalException">Metal cannot create what the renderer needs.</exception>
    public MetalRenderer(MTLDeviceProtocol device) : this(device, default)
    {
    }

    /// <summary>Creates a renderer with a command queue of its own, and with budgets for its caches.</summary>
    /// <param name="device">The GPU.</param>
    /// <param name="budgets">What to keep between frames. Each unset budget uses the usual limit.</param>
    /// <inheritdoc cref="MetalRenderer(MTLDeviceProtocol)" path="/exception" />
    public MetalRenderer(MTLDeviceProtocol device, in CacheBudgets budgets) : this(CreateDevice(device), budgets)
    {
    }

    /// <summary>Creates a renderer that draws with a command queue of the application.</summary>
    /// <remarks>
    /// This is the one to use when the picture goes into a texture that other commands also write or read. The queue then executes all of them in their order, and nobody
    /// needs an event.
    /// </remarks>
    /// <param name="queue">The queue. The renderer keeps it until <see cref="Dispose"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="queue"/> is null.</exception>
    /// <exception cref="PlatformNotSupportedException">The GPU of the queue is not one of Apple.</exception>
    /// <exception cref="MetalException">Metal cannot create what the renderer needs.</exception>
    public MetalRenderer(MTLCommandQueueProtocol queue) : this(queue, default)
    {
    }

    /// <summary>Creates a renderer that draws with a command queue of the application, and with budgets for its caches.</summary>
    /// <param name="queue">The queue. The renderer keeps it until <see cref="Dispose"/>.</param>
    /// <param name="budgets">What to keep between frames. Each unset budget uses the usual limit.</param>
    /// <inheritdoc cref="MetalRenderer(MTLCommandQueueProtocol)" path="/remarks|/exception" />
    public MetalRenderer(MTLCommandQueueProtocol queue, in CacheBudgets budgets) : this(CreateDevice(queue), budgets)
    {
    }

    private MetalRenderer(GraphicsDevice device, in CacheBudgets budgets)
    {
        _device = device;
        try
        {
            _renderer = new(device, budgets);
            _commands = device.CreateCommandBuffer();
            _target = new(device);
            _framebuffer = device.CreateFramebuffer(new(null, _target));
        }
        catch
        {
            _commands?.Dispose();
            _renderer?.Dispose();
            device.Dispose();
            throw;
        }
    }

    /// <summary>Gets the GPU. It belongs to the renderer: retain it to use it for longer.</summary>
    public MTLDeviceProtocol Device => _device.Native;

    /// <summary>
    /// Gets the command queue. A command buffer for <see cref="Render(MTLCommandBufferProtocol, MTLTextureProtocol, Picture, in RenderOptions)"/> has to come from it.
    /// It belongs to the renderer: retain it to use it for longer.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    public MTLCommandQueueProtocol CommandQueue
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _device.Queue;
        }
    }

    /// <summary>Records the commands that draw a picture into a texture.</summary>
    /// <remarks>
    /// <para>
    /// The commands are added to the command buffer, and the application commits it. It can also never do so. Only what the renderer prepares for its tiles and images
    /// is committed at once, with command buffers of its own. So it must not be enqueued yet: these would then come too late.
    /// </para>
    /// <para>
    /// The pixels of a <see cref="WritableBitmap"/> are the ones that it has now. If another thread writes to it, this call waits.
    /// </para>
    /// <para>
    /// Every encoder of the renderer is ended when this returns, and the target can be the one of the next encoder.
    /// </para>
    /// <para>
    /// With a <see cref="RenderOptions.Area"/>, the pixels in it are the same as after a frame without it, and the others keep what they have. The
    /// target must still have the pixels of an earlier frame: a texture of a <c>CAMetalLayer</c> has any.
    /// </para>
    /// </remarks>
    /// <param name="commands">The command buffer, from the <see cref="CommandQueue"/>. It is not enqueued or committed yet, and has no open encoder.</param>
    /// <param name="target">Where to draw: a 2D texture with one level, one layer and one sample.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The target is not a 2D texture with one level, one layer and one sample, or has a format or a usage that is not supported. Or the command buffer belongs to
    /// another queue. Or the picture has a
    /// <see cref="TextureImage"/> with this target. Or the options have an area without a background, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// This option needs a texture with <c>MTLTextureUsageShaderRead</c>, whose format mixes in the given blend space.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The command buffer is already enqueued or committed. Or this thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.
    /// </exception>
    /// <exception cref="MetalException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(MTLCommandBufferProtocol commands, MTLTextureProtocol target, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        using var pool = new AutoreleasePool(); // The thread can have none, and Metal also needs one for itself
        var framebuffer = Begin(commands, target);
        try
        {
            return _renderer.Render(_commands, framebuffer, picture, options);
        }
        finally
        {
            End();
        }
    }

    /// <summary>Records the commands that draw what is in a recorder into a texture.</summary>
    /// <inheritdoc cref="Render(MTLCommandBufferProtocol, MTLTextureProtocol, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, from the <see cref="CommandQueue"/>. It is not enqueued or committed yet, and has no open encoder.</param>
    /// <param name="target">Where to draw: a 2D texture with one level, one layer and one sample.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The target is not a 2D texture with one level, one layer and one sample, or has a format or a usage that is not supported. Or the command buffer belongs to
    /// another queue. Or the picture has a
    /// <see cref="TextureImage"/> with this target. Or the options have an area without a background, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// This option needs a texture with <c>MTLTextureUsageShaderRead</c>, whose format mixes in the given blend space.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The command buffer is already enqueued or committed. Or this thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.
    /// </exception>
    /// <exception cref="MetalException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(MTLCommandBufferProtocol commands, MTLTextureProtocol target, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        using var pool = new AutoreleasePool(); // The thread can have none, and Metal also needs one for itself
        var framebuffer = Begin(commands, target);
        try
        {
            return _renderer.Render(_commands, framebuffer, recorder, options);
        }
        finally
        {
            End();
        }
    }

    /// <summary>Frees the memory that the next frame can get again: tiles, images, layers and lists. The pipelines stay.</summary>
    /// <remarks>
    /// <para>
    /// Call it when the window is hidden or minimized, or when the system asks for memory. A renderer only looks for old things when it draws, so
    /// without this call, it keeps what the last frames had. Complete frames at full quality have the same pixels after a trim.
    /// The next frame takes as long as a first one, except for the pipelines.
    /// </para>
    /// <para>
    /// The GPU can still draw the frames before: what they need goes when they are done.
    /// </para>
    /// </remarks>
    /// <exception cref="MetalException">The device fails, or has no memory for the small buffers that the renderer always has. It can still draw.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    public void Trim()
    {
        _renderer.Trim();
        foreach (var depth in _depths)
        {
            depth.Dispose();
        }
        _depths.Clear();
        _device.Trim();
    }

    /// <summary>Frees everything. This waits until the GPU has done what the renderer has committed itself, and what an application has recorded can still be committed.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }
        _isDisposed = true;
        _renderer.Dispose();
        _commands.Dispose();
        _framebuffer.Dispose();
        foreach (var depth in _depths)
        {
            depth.Dispose();
        }
        _device.Dispose();
    }

    /// <summary>Records the commands that draw a picture over what is in a texture. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="Render(MTLCommandBufferProtocol, MTLTextureProtocol, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, from the <see cref="CommandQueue"/>. It is not enqueued or committed yet, and has no open encoder.</param>
    /// <param name="target">Where to draw: a 2D texture with one level, one layer and one sample.</param>
    /// <param name="picture">What to draw.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The target is not a 2D texture with one level, one layer and one sample, or has a format or a usage that is not supported. Or the command buffer belongs to
    /// another queue. Or the picture has a
    /// <see cref="TextureImage"/> with this target.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The command buffer is already enqueued or committed. Or this thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.
    /// </exception>
    /// <exception cref="MetalException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(MTLCommandBufferProtocol commands, MTLTextureProtocol target, Picture picture) => Render(commands, target, picture, default);

    /// <summary>Records the commands that draw what is in a recorder, over what is in a texture. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="Render(MTLCommandBufferProtocol, MTLTextureProtocol, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, from the <see cref="CommandQueue"/>. It is not enqueued or committed yet, and has no open encoder.</param>
    /// <param name="target">Where to draw: a 2D texture with one level, one layer and one sample.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The target is not a 2D texture with one level, one layer and one sample, or has a format or a usage that is not supported. Or the command buffer belongs to
    /// another queue. Or the picture has a
    /// <see cref="TextureImage"/> with this target.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The command buffer is already enqueued or committed. Or this thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.
    /// </exception>
    /// <exception cref="MetalException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(MTLCommandBufferProtocol commands, MTLTextureProtocol target, PictureRecorder recorder) => Render(commands, target, recorder, default);

    /// <summary>Draws a picture into a new bitmap, and waits for the GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="picture">What to draw.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="MetalException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, Size32 size) => RenderToBitmap(picture, size, default, out _);

    /// <summary>Draws a picture into a new bitmap, and waits for the GPU.</summary>
    /// <remarks>
    /// <para>
    /// This is for files and tests, not for the frames of a window: each call creates a texture, waits until the GPU has drawn into it, and copies its
    /// pixels. For frames, or with a command buffer of your own, call <see cref="Render(MTLCommandBufferProtocol, MTLTextureProtocol, Picture, in RenderOptions)"/>.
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
    /// <exception cref="MetalException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, Size32 size, in RenderOptions options) => RenderToBitmap(picture, size, options, out _);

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
    /// <exception cref="MetalException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(Picture picture, Size32 size, in RenderOptions options, out RenderResult result)
    {
        using var pool = new AutoreleasePool();
        return _renderer.RenderToBitmap(picture, size, options, out result);
    }

    /// <summary>Draws what is in a recorder into a new bitmap, and waits for the GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="RenderToBitmap(Picture, Size32, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentNullException">The recorder is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions, or is larger than what the device can draw into.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="MetalException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size) => RenderToBitmap(recorder, size, default, out _);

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
    /// <exception cref="MetalException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size, in RenderOptions options) => RenderToBitmap(recorder, size, options, out _);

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
    /// <exception cref="MetalException">The device is lost, or has no memory for the texture.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public Bitmap RenderToBitmap(PictureRecorder recorder, Size32 size, in RenderOptions options, out RenderResult result)
    {
        using var pool = new AutoreleasePool();
        return _renderer.RenderToBitmap(recorder, size, options, out result);
    }

    /// <summary>Creates a transparent surface that mixes linear light and submits its own commands.</summary>
    /// <param name="size">The width and height in pixels.</param>
    /// <returns>A surface that draws with this renderer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or exceeds the limit of the device.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or device is disposed.</exception>
    /// <exception cref="MetalException">The device fails or cannot create the surface.</exception>
    public DrawingSurface CreateSurface(Size32 size) => _renderer.CreateSurface(size);

    /// <summary>Creates a surface that keeps its pixels on this device. Dispose it before the renderer.</summary>
    /// <param name="size">The width and height in pixels.</param>
    /// <param name="options">How to store and mix the colors.</param>
    /// <returns>A surface that draws with this renderer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or exceeds the limit of the device.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The blend space does not exist.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or device is disposed.</exception>
    /// <exception cref="MetalException">The device fails or cannot create the surface.</exception>
    public DrawingSurface CreateSurface(Size32 size, in SurfaceOptions options) => _renderer.CreateSurface(size, options);

    /// <summary>Creates the pipelines that a picture needs, on another thread, so that the first frame with it does not wait for them.</summary>
    /// <param name="picture">The picture. All in it counts: layers with their filters and blend modes, planes, pictures, videos, and what its image slots show now.</param>
    /// <param name="cancellationToken">Stops preparing remaining pipelines. A pipeline already being created finishes first.</param>
    /// <returns>A task that ends when all is there. It has the exception if something cannot be created.</returns>
    /// <remarks>
    /// <para>
    /// The next frame should have a target with the same format and the same options as the last one, because the pipelines are the ones for these. The last frame can
    /// also be one that a <see cref="DrawingSurface"/> has drawn. A program that draws into targets of several kinds gives the next one to
    /// <see cref="PrepareAsync(Picture, MTLPixelFormat, in RenderOptions, CancellationToken)"/>.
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
    /// <param name="target">The format of the target of the frame.</param>
    /// <param name="options">The options of the frame.</param>
    /// <param name="cancellationToken">Stops preparing remaining pipelines. A pipeline already being created finishes first.</param>
    /// <returns>A task that ends when all is there. It has the exception if something cannot be created.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">A frame cannot have this target, or not with these options.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Task PrepareAsync(Picture picture, MTLPixelFormat target, in RenderOptions options, CancellationToken cancellationToken = default)
    {
        var format = FormatHelpers.FromMetal(target) ?? throw new ArgumentException($"A renderer cannot draw into the format {target}.", nameof(target));
        return _renderer.PrepareAsync(picture, new(new OutputAttachmentDescription(DepthFormat), new OutputAttachmentDescription(format)), options, cancellationToken);
    }

    /// <summary>Gets the number of the last frame: 1 for the first call that draws a picture with this renderer, and 0 before it.</summary>
    /// <remarks>
    /// Read it after a call to know which <see cref="GpuFrameTime"/> belongs to it. What draws into a new bitmap or a <see cref="DrawingSurface"/> is a frame
    /// too. A surface can need several for a recording with many blend modes. A call that throws before it begins to draw, such as for a wrong argument, is none.
    /// </remarks>
    public long FrameNumber => _renderer.FrameNumber;

    /// <summary>Gets how many command buffers with commands of this renderer the GPU could not complete. This is 0 for a program without an error.</summary>
    /// <remarks>
    /// <para>
    /// Compare it with its last value, such as before you decide that a window needs no new frame. If it has grown, the pixels of a frame are missing or wrong: draw
    /// the whole window again, and the pixels of each <see cref="DrawingSurface"/>. The next frame prepares its tiles and images again. An error of other commands in
    /// the same command buffer counts too, and one command buffer can count more than once.
    /// </para>
    /// <para>
    /// The GPU draws a frame after it is submitted, so a failure comes some time later, also when the application has already released the command buffer. Any thread
    /// can read this. It keeps its value after <see cref="Dispose"/>.
    /// </para>
    /// </remarks>
    public int FailureCount
    {
        get
        {
            _device.Refresh(); // For what the renderer submits itself
            return _device.Failures.Count;
        }
    }

    /// <summary>Gets whether the GPU was removed, or does not accept commands of this program any more. Another renderer, with a new queue, can work.</summary>
    /// <remarks>What the renderer draws then throws a <see cref="MetalDeviceLostException"/>. Any thread can read this, also after <see cref="Dispose"/>.</remarks>
    public bool IsDeviceLost
    {
        get
        {
            _device.Refresh();
            return _device.Failures.IsLost;
        }
    }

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
    /// <exception cref="MetalDeviceLostException">The device is lost.</exception>
    public bool CanMeasureGpuTime => _renderer.CanMeasureGpuTime;

    /// <summary>Gets or sets whether the GPU measures how long it takes for each frame, for <see cref="ReadGpuTimes"/>. At first, it does not.</summary>
    /// <remarks>
    /// A measured frame begins and ends with a time that the GPU writes. The pixels are the same.
    /// </remarks>
    /// <exception cref="NotSupportedException">It is set to <see langword="true"/>, but <see cref="CanMeasureGpuTime"/> is <see langword="false"/>.</exception>
    /// <exception cref="ObjectDisposedException">It is set, and the renderer is disposed.</exception>
    /// <exception cref="MetalDeviceLostException">It is set to <see langword="true"/>, and the device is lost.</exception>
    public bool MeasuresGpuTime
    {
        get => _renderer.MeasuresGpuTime;
        set => _renderer.MeasuresGpuTime = value;
    }

    /// <summary>Reads how long the GPU took for the frames that it has finished since the last call. This never waits.</summary>
    /// <remarks>
    /// <para>
    /// The GPU draws a frame after it is submitted, so the times come some frames later. <see cref="GpuFrameTime.FrameNumber"/> says to which frame a time belongs.
    /// Each time is given once. Call this in each frame, or when you need the times: the renderer keeps the last 64.
    /// </para>
    /// <para>
    /// A frame can have no time. This is so if its commands are never submitted, if nothing is drawn because its area is empty, or if 16 earlier frames are not completed.
    /// </para>
    /// <para>
    /// A time contains the commands that the renderer records into the command buffer of the caller, which can also convert a video or draw a picture image. It does
    /// not contain what the renderer submits itself, such as new images and glyphs. Other programs that use the GPU at the same time can make it longer.
    /// </para>
    /// </remarks>
    /// <param name="times">Gets the times in the order of the frames. If there are more, the next call gives the others. A later call can also give the late time of an earlier frame.</param>
    /// <returns>How many times were written, or 0 if there is none yet.</returns>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="MetalDeviceLostException">The device is lost.</exception>
    public int ReadGpuTimes(Span<GpuFrameTime> times) => _renderer.ReadGpuTimes(times);

    /// <summary>Gets the renderer behind this one, for tests.</summary>
    internal GpuRenderer Renderer => _renderer;

    /// <summary>Gets the memory that the renderer has, for tests.</summary>
    internal GraphicsMemoryStatistics Memory => _device.GetMemoryStatistics();

    // The format of the depth of WorkingTargets, for the same reason.
    private const PixelFormat DepthFormat = PixelFormat.R32_Float;

    private static GraphicsDevice CreateDevice()
    {
        _ = CoreGraphics.CGMainDisplayID(); // A program without a window has to load this framework before it asks for the GPU
        var device = MTLCreateSystemDefaultDevice();
        if (device.Handle == 0)
        {
            throw new PlatformNotSupportedException("This computer has no GPU with Metal.");
        }
        try
        {
            return CreateDevice(device);
        }
        finally
        {
            ObjCRuntime.objc_release(new(device.Handle)); // The adapter keeps it
        }
    }

    private static GraphicsDevice CreateDevice(MTLDeviceProtocol device)
    {
        if (device.Handle == 0)
        {
            throw new ArgumentNullException(nameof(device));
        }
        return GetAdapter(device).CreateDevice();
    }

    private static GraphicsDevice CreateDevice(MTLCommandQueueProtocol queue)
    {
        if (queue.Handle == 0)
        {
            throw new ArgumentNullException(nameof(queue));
        }
        using var pool = new AutoreleasePool();
        return new(GetAdapter(queue.Device()), queue, new());
    }

    private static GraphicsAdapter GetAdapter(MTLDeviceProtocol device)
        => GraphicsAdapter.IsSupported(device) ? GraphicsAdapter.Get(device) : throw new PlatformNotSupportedException("The renderer needs a GPU of Apple silicon.");

    // Checks the arguments, and makes the target look like one of the renderer.
    private Framebuffer Begin(MTLCommandBufferProtocol commands, MTLTextureProtocol target)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (commands.Handle == 0)
        {
            throw new ArgumentNullException(nameof(commands));
        }
        var description = ExternalTexture.GetDescription(target, nameof(target));
        if ((description.Usage & TextureUsage.RenderTarget) == 0 || description.MipLevels != 1)
        {
            throw new ArgumentException("The target has to be a 2D texture with one level and MTLTextureUsageRenderTarget.", nameof(target));
        }
        if (commands.Status() != MTLCommandBufferStatus.MTLCommandBufferStatusNotEnqueued)
        {
            throw new InvalidOperationException("The command buffer is already enqueued or committed. What the renderer prepares for the picture would come too late.");
        }
        if (commands.CommandQueue().Handle != _device.Queue.Handle)
        {
            throw new ArgumentException("The command buffer belongs to another queue than the renderer.", nameof(commands));
        }
        _target.Show(target, description);
        try
        {
            _framebuffer.SetDepth(description.SampleCount == TextureSampleCount.Count1 ? GetDepth(description.Width, description.Height) : null);
            _commands.Begin(commands);
        }
        catch
        {
            Forget();
            throw;
        }
        return _framebuffer;
    }

    private void End()
    {
        try
        {
            _commands.End();
        }
        catch
        {
            _commands.Reset(); // So that the next frame can begin
            throw;
        }
        finally
        {
            Forget();
        }
    }

    private void Forget() => _target.Show(default, _target.Description);

    // The GPU skips what opaque shapes hide. No pass needs the depth of another one, so all targets of a size share it.
    private Texture GetDepth(uint width, uint height)
    {
        for (var i = _depths.Count - 1; i >= 0; i--)
        {
            var depth = _depths[i];
            if (depth.Width == width && depth.Height == height)
            {
                if (i != _depths.Count - 1)
                {
                    _depths.RemoveAt(i);
                    _depths.Add(depth);
                }
                return depth;
            }
        }
        if (_depths.Count == MaxDepths)
        {
            _depths[0].Dispose();
            _depths.RemoveAt(0);
        }
        var created = _device.CreateTexture(TextureDescription.Texture2D(width, height, 1, 1, DepthFormat, TextureUsage.DepthStencil));
        _depths.Add(created);
        return created;
    }
}
