// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Pomme;
using XenoAtom.Drawing.Metal.Graphics;
using static Pomme.CoreFoundation;
using static Pomme.CoreGraphics;
using static Pomme.CoreVideo;
using static Pomme.IOSurface;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal;

/// <summary>A surface of macOS as a texture: an <c>IOSurface</c>, which several processes, GPU interfaces and frameworks share without a copy.</summary>
/// <remarks>
/// <para>
/// <b>Draw into it</b> with <see cref="Texture"/> as the target of <see cref="MetalRenderer"/>, and give <see cref="Surface"/> to who shows it: a user interface that imports
/// surfaces, the contents of a <c>CALayer</c>, or an encoder. <b>Draw from it</b> with a <see cref="TextureImage"/> of <see cref="Texture"/>.
/// </para>
/// <para>
/// <b>Waiting.</b> Metal orders the commands of one queue. Another queue, process or framework must only read the surface when the commands are complete: wait for the
/// command buffer, or signal an <c>MTLSharedEvent</c> after the last command.
/// </para>
/// <para>
/// <b>Colors.</b> Formats with 8 bits become a texture that encodes sRGB, so that the renderer blends in linear light. The numbers in the surface are those that all
/// others expect. Metal has no such format with 10 bits: the renderer encodes these colors itself. An image of them needs <see cref="BitmapAlpha.Opaque"/> with
/// <see cref="TextureImage.IsSrgbEncoded"/>, or <see cref="BitmapAlpha.PremultipliedEncoded"/> if they are transparent. Floats have linear light.
/// </para>
/// <para>For video in planes, use <see cref="VideoImage.FromPixelBuffer"/>.</para>
/// </remarks>
/// <example>
/// <code>
/// using var surface = new SurfaceTexture(renderer.Device, new Size32(640, 360));
/// var commands = queue.CommandBuffer();
/// renderer.Render(commands, surface.Texture, picture);
/// commands.Commit();
/// </code>
/// </example>
public sealed unsafe class SurfaceTexture : IDisposable
{
    private const int MaxSize = 16384;

    private readonly NativeReference _texture;
    private readonly NativeReference? _pixelBuffer;
    private readonly MTLTextureProtocol _native;
    private bool _isDisposed;

    /// <summary>Creates a new surface with 8 bits for blue, green, red and alpha, which all frameworks of macOS know.</summary>
    /// <param name="device">The device of the renderer.</param>
    /// <param name="size">The width and the height, from 1 to 16384 pixels. The surface is transparent.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive or too large.</exception>
    /// <exception cref="MetalException">There is no memory for it.</exception>
    public SurfaceTexture(MTLDeviceProtocol device, Size32 size) : this(device, size, MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB)
    {
    }

    /// <summary>Creates a new surface with a format.</summary>
    /// <param name="device">The device of the renderer.</param>
    /// <param name="size">The width and the height, from 1 to 16384 pixels. The surface is transparent.</param>
    /// <param name="format">
    /// The format: BGRA or RGBA with 8 bits, with or without sRGB, <c>MTLPixelFormatBGR10A2Unorm</c>, or <c>MTLPixelFormatRGBA16Float</c>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive or too large.</exception>
    /// <exception cref="ArgumentException">The format is another one.</exception>
    /// <exception cref="MetalException">There is no memory for it.</exception>
    public SurfaceTexture(MTLDeviceProtocol device, Size32 size, MTLPixelFormat format)
    {
        ThrowIfNull(device.Handle, nameof(device));
        ArgumentOutOfRangeException.ThrowIfLessThan(Math.Min(size.Width, size.Height), 1, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Max(size.Width, size.Height), MaxSize, nameof(size));
        var surface = Create(size, format);
        try
        {
            (Surface, Size) = (surface, size);
            (_native, _texture) = CreateTexture(device, surface, format, nameof(format));
        }
        finally
        {
            CFRelease((void*)surface.Handle); // The texture keeps it
        }
    }

    /// <summary>Creates a texture for a surface that exists, such as one of another process.</summary>
    /// <param name="device">The device of the renderer.</param>
    /// <param name="surface">The surface (<c>IOSurfaceRef</c>), with red, green and blue in one plane. This object keeps it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="surface"/> is null.</exception>
    /// <exception cref="ArgumentException">The format of the surface is not one that a renderer can read or draw into.</exception>
    public SurfaceTexture(MTLDeviceProtocol device, IOSurfaceRef surface)
        : this(device, surface, surface.Handle == 0 ? default : GetFormat(IOSurfaceGetPixelFormat(surface), nameof(surface)))
    {
    }

    /// <summary>Creates a texture for a surface that exists, with another format than the one it names, or if it names none.</summary>
    /// <param name="device">The device of the renderer.</param>
    /// <param name="surface">The surface (<c>IOSurfaceRef</c>), with red, green and blue in one plane. This object keeps it.</param>
    /// <param name="format">The format, with as many bytes for a pixel as the surface has. Without sRGB, the texture gives the numbers as they are.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="surface"/> is null.</exception>
    /// <exception cref="ArgumentException">The format is not one for a surface, or its pixels have another size.</exception>
    public SurfaceTexture(MTLDeviceProtocol device, IOSurfaceRef surface, MTLPixelFormat format)
    {
        ThrowIfNull(device.Handle, nameof(device));
        ThrowIfNull(surface.Handle, nameof(surface));
        CheckFormat(surface, format);
        (Surface, Size) = (surface, new((int)IOSurfaceGetWidth(surface), (int)IOSurfaceGetHeight(surface)));
        (_native, _texture) = CreateTexture(device, surface, format, nameof(surface));
    }

    /// <summary>Creates a texture for a pixel buffer with red, green and blue, such as a frame of a screen capture.</summary>
    /// <param name="device">The device of the renderer.</param>
    /// <param name="pixelBuffer">
    /// The pixel buffer (<c>CVPixelBufferRef</c>), with an <c>IOSurface</c>. This object keeps it until <see cref="Dispose"/>, so that its pool does not use it again.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="pixelBuffer"/> is null.</exception>
    /// <exception cref="ArgumentException">The pixel buffer has no surface, or a format that a renderer cannot read or draw into.</exception>
    public SurfaceTexture(MTLDeviceProtocol device, CVBufferRef pixelBuffer)
        : this(device, pixelBuffer, pixelBuffer.Handle == 0 ? default : GetFormat(CVPixelBufferGetPixelFormatType(pixelBuffer), nameof(pixelBuffer)))
    {
    }

    /// <summary>Creates a texture for a pixel buffer, with another format than the one it names.</summary>
    /// <param name="device">The device of the renderer.</param>
    /// <param name="pixelBuffer">The pixel buffer (<c>CVPixelBufferRef</c>), with an <c>IOSurface</c>. This object keeps it until <see cref="Dispose"/>.</param>
    /// <param name="format">The format, with as many bytes for a pixel as the pixel buffer has. Without sRGB, the texture gives the numbers as they are.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="pixelBuffer"/> is null.</exception>
    /// <exception cref="ArgumentException">The pixel buffer has no surface, the format is not one for a surface, or its pixels have another size.</exception>
    public SurfaceTexture(MTLDeviceProtocol device, CVBufferRef pixelBuffer, MTLPixelFormat format)
    {
        ThrowIfNull(device.Handle, nameof(device));
        ThrowIfNull(pixelBuffer.Handle, nameof(pixelBuffer));
        var surface = CVPixelBufferGetIOSurface(pixelBuffer);
        if (surface.Handle == 0)
        {
            throw new ArgumentException($"The pixel buffer has no IOSurface. Create it with {nameof(kCVPixelBufferIOSurfacePropertiesKey)}.", nameof(pixelBuffer));
        }
        CheckFormat(surface, format);
        (Surface, Size) = (surface, new((int)CVPixelBufferGetWidth(pixelBuffer), (int)CVPixelBufferGetHeight(pixelBuffer)));
        (_native, _texture) = CreateTexture(device, surface, format, nameof(pixelBuffer));
        _pixelBuffer = new(pixelBuffer.Handle);
    }

    /// <summary>Gets the texture, for shaders and as a target. It belongs to this object: retain it to use it for longer.</summary>
    /// <exception cref="ObjectDisposedException">This object is disposed.</exception>
    public MTLTextureProtocol Texture
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _native;
        }
    }

    /// <summary>Gets the surface. It belongs to this object: retain it to use it for longer.</summary>
    /// <exception cref="ObjectDisposedException">This object is disposed.</exception>
    public IOSurfaceRef Surface
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return field;
        }
    }

    /// <summary>Gets the width and the height in pixels.</summary>
    public Size32 Size { get; }

    /// <summary>
    /// Lets go of the texture, the surface and the pixel buffer. Commands that were recorded keep the texture. If the surface belongs to a pool, dispose this object when
    /// the GPU has done them.
    /// </summary>
    public void Dispose()
    {
        _isDisposed = true;
        _texture.Dispose();
        _pixelBuffer?.Dispose();
    }

    private static void ThrowIfNull(nint handle, string name)
    {
        if (handle == 0)
        {
            throw new ArgumentNullException(name);
        }
    }

    private static MTLPixelFormat GetFormat(uint type, string name) => type switch
    {
        kCVPixelFormatType_32BGRA or kCVPixelFormatType_Lossless_32BGRA or kCVPixelFormatType_Lossy_32BGRA => MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB,
        kCVPixelFormatType_32RGBA => MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB,
        kCVPixelFormatType_ARGB2101010LEPacked => MTLPixelFormat.MTLPixelFormatBGR10A2Unorm,
        kCVPixelFormatType_64RGBAHalf or kCVPixelFormatType_Lossless_64RGBAHalf => MTLPixelFormat.MTLPixelFormatRGBA16Float,
        _ => throw new ArgumentException($"A renderer cannot use a surface with the format {PixelBufferLayout.GetName(type)}.", name),
    };

    // What the pixels of a surface with a format are for others.
    private static (uint Type, int BytesPerPixel) GetLayout(MTLPixelFormat format) => format switch
    {
        MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB or MTLPixelFormat.MTLPixelFormatBGRA8Unorm => (kCVPixelFormatType_32BGRA, 4),
        MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB or MTLPixelFormat.MTLPixelFormatRGBA8Unorm => (kCVPixelFormatType_32RGBA, 4),
        MTLPixelFormat.MTLPixelFormatBGR10A2Unorm => (kCVPixelFormatType_ARGB2101010LEPacked, 4),
        MTLPixelFormat.MTLPixelFormatRGBA16Float => (kCVPixelFormatType_64RGBAHalf, 8),
        _ => throw new ArgumentException($"A surface cannot have the format {format}.", nameof(format)),
    };

    // Metal does not return an error for a surface whose pixels are too small, but ends the process. A compressed surface has no bytes for each pixel.
    private static void CheckFormat(IOSurfaceRef surface, MTLPixelFormat format)
    {
        var (size, expected) = ((int)IOSurfaceGetBytesPerElement(surface), GetLayout(format).BytesPerPixel);
        if (IOSurfaceGetPlaneCount(surface) > 1 || size != expected && IOSurfaceGetElementWidth(surface) == 1)
        {
            throw new ArgumentException($"A surface with {IOSurfaceGetPlaneCount(surface)} planes and {size} bytes for a pixel cannot have the format {format}.", nameof(format));
        }
    }

    private static IOSurfaceRef Create(Size32 size, MTLPixelFormat format)
    {
        var (type, bytesPerPixel) = GetLayout(format);
        var (keys, values) = (kCFTypeDictionaryKeyCallBacks, kCFTypeDictionaryValueCallBacks);
        var properties = CFDictionaryCreateMutable(default, 0, &keys, &values);
        Set(kIOSurfaceWidth, size.Width);
        Set(kIOSurfaceHeight, size.Height);
        Set(kIOSurfaceBytesPerElement, bytesPerPixel);
        Set(kIOSurfacePixelFormat, (int)type);
        var surface = IOSurfaceCreate(new(properties.Handle)); // It chooses the bytes of a row
        CFRelease((void*)properties.Handle);
        return surface.Handle != 0 ? surface : throw new MetalException($"There is no memory for a surface of {size.Width} × {size.Height} pixels.");

        void Set(CFStringRef key, int value)
        {
            var number = CFNumberCreate(default, CFNumberType.kCFNumberSInt32Type, &value);
            CFDictionarySetValue(properties, (void*)key.Handle, (void*)number.Handle);
            CFRelease((void*)number.Handle);
        }
    }

    private static (MTLTextureProtocol, NativeReference) CreateTexture(MTLDeviceProtocol device, IOSurfaceRef surface, MTLPixelFormat format, string name)
    {
        using var pool = new AutoreleasePool();
        var description = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(format, IOSurfaceGetWidth(surface), IOSurfaceGetHeight(surface), false);
        description.SetUsage(MTLTextureUsage.MTLTextureUsageShaderRead | MTLTextureUsage.MTLTextureUsageRenderTarget);
        var texture = device.NewTextureWithDescriptorIosurfacePlane(description, surface, 0);
        if (texture.Handle == 0)
        {
            throw new ArgumentException($"Metal cannot create a texture with the format {format} for the surface.", name);
        }
        var reference = new NativeReference(texture.Handle);
        objc_release(new(texture.Handle));
        return (texture, reference);
    }
}
