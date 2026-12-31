// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.ConstrainedExecution;
using Pomme;
using XenoAtom.Drawing.Metal.Graphics;
using static Pomme.CoreFoundation;
using static Pomme.CoreVideo;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal;

/// <summary>Keeps the textures of a frame, and the pixel buffer they belong to. A video uses it again for later frames, so that these allocate nothing.</summary>
/// <remarks>A texture alone does not stop the pool of a decoder from writing the next frame into the same surface. Only its pixel buffer does.</remarks>
/// <param name="video">The video, whose lock protects this object.</param>
internal sealed class VideoPlaneHolder(VideoImage video) : CriticalFinalizerObject
{
    private const int MaxPlanes = 4;

    private readonly Texture[] _textures = [new(null!), new(null!), new(null!), new(null!)];
    private readonly TextureView?[] _views = new TextureView?[MaxPlanes];

    ~VideoPlaneHolder() => Clear();

    /// <summary>Gets the pixel buffer, or 0 for textures without one.</summary>
    public nint PixelBuffer { get; private set; }

    /// <summary>Creates the textures of a pixel buffer, and keeps both.</summary>
    /// <exception cref="ArgumentException">The pixel buffer has no surface, or Metal cannot read it.</exception>
    public unsafe VideoTextures Show(MTLDeviceProtocol device, CVBufferRef pixelBuffer, in PixelBufferLayout layout)
    {
        var surface = CVPixelBufferGetIOSurface(pixelBuffer);
        if (surface.Handle == 0)
        {
            throw new ArgumentException($"The pixel buffer has no IOSurface. Create it, or the decoder, with {nameof(kCVPixelBufferIOSurfacePropertiesKey)}.", nameof(pixelBuffer));
        }
        using var pool = new AutoreleasePool();
        PixelBuffer = (nint)CFRetain((void*)pixelBuffer.Handle);
        for (var i = 0; i < layout.PlaneCount; i++)
        {
            var isPair = i == 1 && !layout.HasThreeColorPlanes;
            var format = (layout.BitDepth > 8, isPair) switch
            {
                (false, false) => MTLPixelFormat.MTLPixelFormatR8Unorm,
                (false, true) => MTLPixelFormat.MTLPixelFormatRG8Unorm,
                (true, false) => MTLPixelFormat.MTLPixelFormatR16Unorm,
                _ => MTLPixelFormat.MTLPixelFormatRG16Unorm,
            };
            var (width, height) = (CVPixelBufferGetWidthOfPlane(pixelBuffer, (nuint)i), CVPixelBufferGetHeightOfPlane(pixelBuffer, (nuint)i));
            var description = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(format, width, height, false);
            description.SetUsage(MTLTextureUsage.MTLTextureUsageShaderRead);
            var texture = device.NewTextureWithDescriptorIosurfacePlane(description, surface, (nuint)i);
            if (texture.Handle == 0)
            {
                throw new ArgumentException($"Metal cannot read the plane {i} of a pixel buffer with the format {PixelBufferLayout.GetName(CVPixelBufferGetPixelFormatType(pixelBuffer))}.", nameof(pixelBuffer));
            }
            Show(i, texture, nameof(pixelBuffer));
            objc_release(new(texture.Handle));
        }
        return layout.HasThreeColorPlanes ? new(_views[0]!, _views[1]!, _views[2]!) { Holder = this }
            : new(_views[0]!, _views[1]!) { Alpha = layout.HasAlpha ? _views[2] : null, Holder = this };
    }

    /// <summary>Keeps textures of the application.</summary>
    /// <exception cref="ArgumentException">The renderer does not know the format of a texture.</exception>
    /// <exception cref="ArgumentNullException">A texture that is needed is null.</exception>
    public VideoTextures Show(MTLTextureProtocol y, MTLTextureProtocol u, MTLTextureProtocol v, MTLTextureProtocol alpha)
    {
        Show(0, y, nameof(y));
        Show(1, u, nameof(u));
        if (v.Handle != 0)
        {
            Show(2, v, nameof(v));
        }
        if (alpha.Handle != 0)
        {
            Show(3, alpha, nameof(alpha));
        }
        var alphaView = alpha.Handle != 0 ? _views[3] : null;
        return v.Handle != 0 ? new(_views[0]!, _views[1]!, _views[2]!) { Alpha = alphaView, Holder = this } : new(_views[0]!, _views[1]!) { Alpha = alphaView, Holder = this };
    }

    /// <summary>Lets go of everything, and gives this object back to the video.</summary>
    public void Return()
    {
        Clear();
        video.Return(this);
    }

    private void Show(int index, MTLTextureProtocol texture, string name)
    {
        var description = ExternalTexture.GetDescription(texture, name);
        _textures[index].Show(texture, description);
        if (_views[index]?.Format != description.Format)
        {
            _views[index] = new(_textures[index], description.Format);
        }
    }

    // Also runs in the finalizer: the textures have none of their own.
    private unsafe void Clear()
    {
        foreach (var texture in _textures)
        {
            texture?.Show(default, default);
        }
        if (PixelBuffer != 0)
        {
            CFRelease((void*)PixelBuffer);
            PixelBuffer = 0;
        }
    }
}
