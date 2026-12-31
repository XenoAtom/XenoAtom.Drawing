// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Gpu;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A video as an image: the frames of a decoder in YUV, which the GPU converts to the colors of a picture.</summary>
/// <remarks>
/// <para>
/// <b>Frames.</b> Record a <see cref="Picture"/> with the video once, and call <see cref="SetPlanes(in VideoPlanes)"/> for each frame, on any thread. Each frame of a
/// renderer shows the last planes. Before the first ones, the picture is black, or transparent with <see cref="HasAlpha"/>. Only a new call counts as a
/// change for a <see cref="RedrawHistory"/>.
/// </para>
/// <para>
/// <b>Colors.</b> They are those of <see cref="VideoConverter"/>, which does the same without a GPU. The renderer keeps them in a texture as small as
/// <see cref="VideoFormat.BitmapFormat"/>: with 8 bits for usual video, and with floats of 16 bits for HDR, more bits and more colors.
/// </para>
/// <para>
/// <b>Size and format.</b> They never change. If a stream goes on with others, create a new image, and put it into the same <see cref="ImageSlot"/>.
/// A video is not drawn if it is larger than a texture of the GPU, or if a plane in memory has more bytes than a shader can read, which is 128 MB on some GPUs.
/// <see cref="RenderResult.OmittedBy"/> then has <see cref="RenderLimitKinds.Memory"/>.
/// </para>
/// <para>
/// This image needs no disposal, and works with several renderers and devices as long as the planes are in memory. In a program without a GPU, use
/// <see cref="VideoConverter"/> with a <see cref="WritableBitmap"/> instead.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var video = new VideoImage(new Size32(1920, 1080), new VideoFormat());
/// recorder.DrawImage(video, new RectF64(0, 0, 640, 360));
/// video.SetPlanes(new VideoPlanes(planeY, 1920, planeUV, 1920));
/// </code>
/// </example>
public sealed class VideoImage : ImageSource
{
    // Two windows with a history each can give back their frames together, and also what they draw.
    private const int MaxFreeFrames = 4;

    private readonly Lock _lock = new();
    private readonly List<VideoFrame> _freeFrames = [];
    private readonly VideoLayout _layout;
    private VideoFrame _frame;
    private long _frameCount = 1;

    // As in an ImageSlot: a frame that nobody has read can be replaced with the same revision.
    private long _revision = 1;
    private bool _isSeen;

    /// <summary>Creates a video whose planes have only visible pixels.</summary>
    /// <param name="size">The width and the height of a frame, at least one pixel.</param>
    /// <param name="format">What the numbers in the planes mean.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive or larger than a bitmap can be, or a value of the format does not exist.</exception>
    /// <exception cref="ArgumentException">The profile of the format is not one for red, green and blue, cannot be converted, or has tables.</exception>
    public VideoImage(Size32 size, in VideoFormat format) : this(VideoLayout.CheckSize(size, nameof(size)), new Rect32(Point32.Zero, size), format)
    {
    }

    /// <summary>
    /// Creates a video whose planes are larger than its picture. A decoder often gives planes of 1920 × 1088 pixels for a picture of 1920 × 1080.
    /// </summary>
    /// <param name="planeSize">The size of the brightness, at least one pixel.</param>
    /// <param name="visibleArea">The part of it that is the picture. What is outside never has an effect on the pixels inside.</param>
    /// <param name="format">What the numbers in the planes mean.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not positive or larger than a bitmap can be, the area is empty or not inside of it, or a value of the format does not exist.
    /// </exception>
    /// <exception cref="ArgumentException">The profile of the format is not one for red, green and blue, cannot be converted, or has tables.</exception>
    public VideoImage(Size32 planeSize, Rect32 visibleArea, in VideoFormat format)
    {
        _layout = new(planeSize, visibleArea, format);
        if (format.Profile.Tables is not null)
        {
            throw new ArgumentException($"The profile {format.Profile.Name} has tables, and the GPU converts only curves and a matrix. {nameof(VideoConverter)} can convert it.", nameof(format));
        }
        _frame = new(this) { Revision = _frameCount };
    }

    /// <summary>Gets what the numbers in the planes mean.</summary>
    public VideoFormat Format => _layout.Format;

    /// <summary>Gets the size of the picture.</summary>
    public override Size32 Size => VisibleArea.Size;

    /// <summary>Gets the size of the brightness, and of an alpha.</summary>
    public Size32 PlaneSize => _layout.PlaneSize;

    /// <summary>Gets the part of the planes that is the picture.</summary>
    public Rect32 VisibleArea => _layout.VisibleArea;

    /// <summary>
    /// Gets whether the frames can have an alpha, as some videos of the web do. By default, it is <c>false</c>: the video hides what is below it, and
    /// supplying an alpha plane to <see cref="SetPlanes"/> or <see cref="SetTextures"/> throws <see cref="ArgumentException"/>.
    /// </summary>
    public bool HasAlpha { get; init; }

    /// <summary>
    /// Gets the image for a renderer that cannot read the planes: one without a GPU, or one whose device does not have the textures. It is stretched to
    /// <see cref="Size"/>. The default is null: then such a renderer throws an exception.
    /// </summary>
    public Bitmap? Fallback { get; init; }

    /// <summary>Shows a frame whose planes are in memory. This method copies them.</summary>
    /// <remarks>
    /// It never waits for the GPU, and a frame that a renderer draws keeps its planes. The next frame shows the new ones, or with a <see cref="RedrawHistory"/>, the
    /// one after its next <see cref="RedrawHistory.Update(Picture, in RenderOptions)"/>.
    /// </remarks>
    /// <param name="planes">The planes, which can change after the call.</param>
    /// <exception cref="ArgumentException">A plane has too few bytes, or an alpha plane is given when <see cref="HasAlpha"/> is <c>false</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A stride is shorter than a row.</exception>
    public void SetPlanes(in VideoPlanes planes)
    {
        if (!HasAlpha && !planes.Alpha.IsEmpty)
        {
            throw new ArgumentException($"An alpha plane cannot be supplied when {nameof(HasAlpha)} is false.", nameof(planes));
        }
        _layout.Check(planes);
        var frame = GetFreeFrame();
        frame.Copy(planes, HasAlpha);
        Show(frame);
    }

    /// <summary>Shows a frame whose planes are textures of the application. Nothing is copied.</summary>
    /// <remarks>
    /// The contract is that of a <see cref="TextureImage"/>: the pixels count when the GPU executes the commands of the renderer, the textures belong to the application, and
    /// after one of them is disposed, a renderer takes the <see cref="Fallback"/>. So a decoder can use a texture again when the frames with it are over on the GPU, and after
    /// the next call of this method.
    /// </remarks>
    /// <param name="textures">The textures.</param>
    /// <exception cref="ArgumentException">
    /// A texture is missing, has another format or usage, is too small, belongs to another device than the first one, or an alpha texture is given when
    /// <see cref="HasAlpha"/> is <c>false</c>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">A texture is disposed.</exception>
    public void SetTextures(in VideoTextures textures)
    {
        var (y, u) = (textures.Y, textures.U);
        if (y is null || u is null)
        {
            throw new ArgumentException("The frame has no planes.", nameof(textures));
        }
        if (!HasAlpha && textures.Alpha is not null)
        {
            throw new ArgumentException($"An alpha plane cannot be supplied when {nameof(HasAlpha)} is false.", nameof(textures));
        }
        ObjectDisposedException.ThrowIf(textures.IsDisposed, typeof(TextureView));
        Check(y, y, _layout.PlaneSize, isPair: false);
        Check(u, y, _layout.ChromaPlaneSize, textures.HasPairs);
        if (textures.V is { } v)
        {
            Check(v, y, _layout.ChromaPlaneSize, isPair: false);
        }
        if (textures.Alpha is { } alpha)
        {
            Check(alpha, y, _layout.PlaneSize, isPair: false);
        }
        var frame = GetFreeFrame();
        frame.Set(textures, HasAlpha);
        Show(frame);
    }

    /// <inheritdoc />
    public override string ToString() => $"{nameof(VideoImage)} {Size.Width} × {Size.Height}, {Format.BitDepth} bits, {Format.Matrix}, {Format.Profile.Name}";

    /// <inheritdoc />
    internal override bool IsOpaque => !HasAlpha && Fallback is not { IsOpaque: false };

    /// <inheritdoc />
    internal override ImageColors Colors => Format.BitmapFormat.Colors;

    /// <inheritdoc />
    internal override bool IsSlot => true;

    /// <summary>Gets whether its colors need 16 bits for each number.</summary>
    internal bool IsFloat => Format.BitmapFormat.NeedsFloat;

    /// <summary>Gets which samples belong to the picture.</summary>
    internal ref readonly VideoLayout Layout => ref _layout;

    /// <inheritdoc />
    /// <remarks>The frame that is shown now does not change until its <see cref="VideoFrame.EndRead"/>.</remarks>
    internal override SlotState ReadSlot()
    {
        lock (_lock)
        {
            _isSeen = true;
            _frame.Readers++;
            return new(_frame, new(Point32.Zero, Size), _revision);
        }
    }

    /// <summary>Says that one of the readers of a frame does not need it any more.</summary>
    internal void EndRead(VideoFrame frame)
    {
        lock (_lock)
        {
            frame.Readers--;
            KeepIfFree(frame);
        }
    }

    // Finds a frame that nobody reads. The caller is the only one who has it.
    private VideoFrame GetFreeFrame()
    {
        lock (_lock)
        {
            if (_freeFrames.Count > 0)
            {
                var frame = _freeFrames[^1];
                _freeFrames.RemoveAt(_freeFrames.Count - 1);
                return frame;
            }
        }
        return new(this);
    }

    private void Show(VideoFrame frame)
    {
        lock (_lock)
        {
            var last = _frame;
            frame.Revision = ++_frameCount;
            (_frame, _revision, _isSeen) = (frame, _revision + (_isSeen ? 1 : 0), false);
            KeepIfFree(last);
        }
    }

    private void KeepIfFree(VideoFrame frame)
    {
        if (frame.Readers == 0 && frame != _frame)
        {
            frame.Clear();
            if (_freeFrames.Count < MaxFreeFrames)
            {
                _freeFrames.Add(frame);
            }
        }
    }

    private void Check(TextureView view, TextureView first, Size32 size, bool isPair)
    {
        const string name = "textures";
        var texture = view.Target;
        if (texture.Kind != TextureKind.Texture2D || texture.SampleCount != TextureSampleCount.Count1 || view.ArrayLayers != 1
            || (texture.Usage & (TextureUsage.Sampled | TextureUsage.Cubemap)) != TextureUsage.Sampled)
        {
            throw new ArgumentException($"A plane needs a 2D texture with one layer, one sample for each pixel, and {nameof(TextureUsage)}.{nameof(TextureUsage.Sampled)}.", name);
        }
        var format = (Format.BytesPerSample, isPair) switch
        {
            (1, false) => PixelFormat.R8_UNorm,
            (1, true) => PixelFormat.R8_G8_UNorm,
            (_, false) => PixelFormat.R16_UNorm,
            _ => PixelFormat.R16_G16_UNorm,
        };
        if (view.Format != format)
        {
            throw new ArgumentException($"A plane has the format {view.Format} instead of {format}.", name);
        }
        var (width, height) = (Math.Max(1, texture.Width >> (int)view.BaseMipLevel), Math.Max(1, texture.Height >> (int)view.BaseMipLevel));
        if (width < size.Width || height < size.Height)
        {
            throw new ArgumentException($"A plane has {width} × {height} samples, but needs {size.Width} × {size.Height}.", name);
        }
        if (texture.Device != first.Target.Device)
        {
            throw new ArgumentException("The planes belong to different devices.", name);
        }
    }
}
