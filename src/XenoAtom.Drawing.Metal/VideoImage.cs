// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using static Pomme.CoreVideo;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Metal;

public sealed partial class VideoImage
{
    private readonly List<VideoPlaneHolder> _freeHolders = [];

    /// <summary>Creates a video for a pixel buffer, such as the first one of a decoder, and shows it.</summary>
    /// <remarks>
    /// <para>
    /// The size, the visible area and the format come from the pixel buffer and its attachments. What these do not say is as in a <see cref="VideoFormat"/> with
    /// its default values. The curves of cameras (BT.709, BT.601 and BT.2020) count as the one of sRGB, because players show such video so.
    /// </para>
    /// <para>
    /// All formats with a plane for the brightness and one or two for the color differences are supported, except the compressed ones with 10 bits, which Metal cannot
    /// read. A decoder that prefers them gives another one if it is asked, such as <c>kCVPixelFormatType_420YpCbCr10BiPlanarVideoRange</c>.
    /// </para>
    /// </remarks>
    /// <param name="device">The device of the renderers.</param>
    /// <param name="pixelBuffer">The pixel buffer (<c>CVPixelBufferRef</c>). It needs an <c>IOSurface</c>, as all of a hardware decoder have.</param>
    /// <returns>The video. For the next frames, call <see cref="SetPixelBuffer"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="pixelBuffer"/> is null.</exception>
    /// <exception cref="ArgumentException">The pixel buffer has no <c>IOSurface</c>, or a renderer cannot convert its format or its colors.</exception>
    public static VideoImage FromPixelBuffer(MTLDeviceProtocol device, CVBufferRef pixelBuffer)
    {
        var layout = PixelBufferLayout.Get(pixelBuffer, nameof(pixelBuffer));
        var size = GetSize(pixelBuffer);
        var video = new VideoImage(size, PixelBufferLayout.GetVisibleArea(pixelBuffer, size), layout.GetFormat(pixelBuffer, nameof(pixelBuffer))) { HasAlpha = layout.HasAlpha };
        video.SetPixelBuffer(device, pixelBuffer);
        return video;
    }

    /// <summary>
    /// Gets whether a pixel buffer has an <c>IOSurface</c>, and the size, the visible area and the format of this video. If not, the stream has changed: create
    /// another video with <see cref="FromPixelBuffer"/>, and put it into the same <see cref="ImageSlot"/>.
    /// </summary>
    /// <param name="pixelBuffer">The pixel buffer (<c>CVPixelBufferRef</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="pixelBuffer"/> is null.</exception>
    /// <exception cref="ArgumentException">A renderer cannot convert the format or the colors of the pixel buffer.</exception>
    public bool CanShow(CVBufferRef pixelBuffer)
    {
        var layout = PixelBufferLayout.Get(pixelBuffer, nameof(pixelBuffer));
        var size = GetSize(pixelBuffer);
        return CVPixelBufferGetIOSurface(pixelBuffer).Handle != 0 && size == PlaneSize && layout.HasAlpha == HasAlpha && PixelBufferLayout.GetVisibleArea(pixelBuffer, size) == VisibleArea
            && layout.GetFormat(pixelBuffer, nameof(pixelBuffer)) == Format;
    }

    /// <summary>Shows a frame of a decoder, a camera or a screen capture, whose planes are in a pixel buffer of Core Video. Nothing is copied.</summary>
    /// <remarks>
    /// <para>
    /// The video keeps the pixel buffer until it shows another frame and the GPU has read this one, so that the pool of a decoder does not write into it. The
    /// caller can release it after the call. A pool with a fixed number of pixel buffers needs about three more for this.
    /// </para>
    /// <para>The colors are those of <see cref="Format"/>, and not of the attachments: <see cref="CanShow"/> compares them.</para>
    /// </remarks>
    /// <param name="device">The device of the renderers.</param>
    /// <param name="pixelBuffer">The pixel buffer (<c>CVPixelBufferRef</c>), with an <c>IOSurface</c> and the size of <see cref="PlaneSize"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="pixelBuffer"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The pixel buffer has another size, other samples or an alpha that <see cref="Format"/> and <see cref="HasAlpha"/> do not have, or no <c>IOSurface</c>.
    /// </exception>
    public void SetPixelBuffer(MTLDeviceProtocol device, CVBufferRef pixelBuffer)
    {
        if (device.Handle == 0)
        {
            throw new ArgumentNullException(nameof(device));
        }
        var layout = PixelBufferLayout.Get(pixelBuffer, nameof(pixelBuffer));
        var format = Format;
        if (GetSize(pixelBuffer) != PlaneSize || layout.Subsampling != format.Subsampling || layout.BitDepth != format.BitDepth || layout.IsFullRange != format.IsFullRange
            || layout.BitDepth > 8 && !format.UsesUpperBits)
        {
            var size = GetSize(pixelBuffer);
            throw new ArgumentException($"The pixel buffer has {size.Width} × {size.Height} samples with the format {PixelBufferLayout.GetName(CVPixelBufferGetPixelFormatType(pixelBuffer))}, which is not the one of {this}.", nameof(pixelBuffer));
        }
        var holder = GetFreeHolder();
        try
        {
            ShowTextures(holder.Show(device, pixelBuffer, layout));
        }
        catch
        {
            holder.Return();
            throw;
        }
    }

    /// <summary>Shows a frame whose planes are textures with a plane for the brightness, and one with pairs of color differences. Nothing is copied.</summary>
    /// <inheritdoc cref="SetTextures(MTLTextureProtocol, MTLTextureProtocol, MTLTextureProtocol, MTLTextureProtocol)" path="/remarks" />
    /// <param name="y">The brightness.</param>
    /// <param name="uv">The two color differences, Cb in red and Cr in green.</param>
    /// <exception cref="ArgumentNullException">A texture is null.</exception>
    /// <exception cref="ArgumentException">A texture is too small, or has another format than the video needs.</exception>
    public void SetTextures(MTLTextureProtocol y, MTLTextureProtocol uv) => SetTextures(y, uv, default, default);

    /// <summary>Shows a frame whose planes are textures of the application. Nothing is copied.</summary>
    /// <remarks>
    /// <para>
    /// A texture is 2D, with one layer, one sample for each pixel and <c>MTLTextureUsageShaderRead</c>, and has at least the size of the plane. Only its first level
    /// is read. With 8 bits, a plane has the format <c>MTLPixelFormatR8Unorm</c>, and pairs have <c>MTLPixelFormatRG8Unorm</c>. With more, these are
    /// <c>MTLPixelFormatR16Unorm</c> and <c>MTLPixelFormatRG16Unorm</c>.
    /// </para>
    /// <para>
    /// The video keeps the textures until it shows another frame. Their pixels must not change until the GPU has done the commands of all renderers that show this
    /// frame. For the planes of a pixel buffer, <see cref="SetPixelBuffer"/> takes care of that.
    /// </para>
    /// </remarks>
    /// <param name="y">The brightness.</param>
    /// <param name="u">The first color difference, Cb, or the pairs of both.</param>
    /// <param name="v">The second color difference, Cr, or <c>default</c> if <paramref name="u"/> has pairs.</param>
    /// <param name="alpha">The alpha, or <c>default</c> if all pixels are opaque. It is like <see cref="VideoPlanes.Alpha"/>, and needs <see cref="HasAlpha"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="y"/> or <paramref name="u"/> is null.</exception>
    /// <exception cref="ArgumentException">A texture is too small, or has another format than the video needs.</exception>
    public void SetTextures(MTLTextureProtocol y, MTLTextureProtocol u, MTLTextureProtocol v, MTLTextureProtocol alpha)
    {
        var holder = GetFreeHolder();
        try
        {
            ShowTextures(holder.Show(y, u, v, alpha));
        }
        catch
        {
            holder.Return();
            throw;
        }
    }

    /// <summary>Shows a frame whose planes are views of a test.</summary>
    internal void SetTextures(in VideoTextures textures) => ShowTextures(textures);

    /// <summary>Takes back an object that has no planes any more.</summary>
    internal void Return(VideoPlaneHolder holder)
    {
        lock (_lock)
        {
            if (_freeHolders.Count < MaxFreeFrames)
            {
                _freeHolders.Add(holder);
            }
        }
    }

    private VideoPlaneHolder GetFreeHolder()
    {
        lock (_lock)
        {
            if (_freeHolders.Count > 0)
            {
                var holder = _freeHolders[^1];
                _freeHolders.RemoveAt(_freeHolders.Count - 1);
                return holder;
            }
        }
        return new(this);
    }

    private static Size32 GetSize(CVBufferRef pixelBuffer) => new((int)CVPixelBufferGetWidth(pixelBuffer), (int)CVPixelBufferGetHeight(pixelBuffer));
}
