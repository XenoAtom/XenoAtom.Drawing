// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.ConstrainedExecution;
using Pomme;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal.Graphics;

/// <summary>Reads what a texture of the application is.</summary>
internal static class ExternalTexture
{
    /// <summary>Creates an object that keeps a texture until it is disposed or collected.</summary>
    /// <exception cref="ArgumentNullException">The texture is null.</exception>
    /// <exception cref="ArgumentException">The texture is not a 2D texture, or the renderer does not know the format.</exception>
    public static Texture Create(MTLTextureProtocol texture, string name) => new(texture, GetDescription(texture, name));

    /// <summary>Gets the description of a texture.</summary>
    /// <inheritdoc cref="Create" path="/exception" />
    public static TextureDescription GetDescription(MTLTextureProtocol texture, string name)
    {
        if (texture.Handle == 0)
        {
            throw new ArgumentNullException(name);
        }
        var format = texture.PixelFormat();
        if (FormatHelpers.FromMetal(format) is not { } known)
        {
            throw new ArgumentException($"A renderer has no use for a texture with the format {format}.", name);
        }
        var type = texture.TextureType();
        if (type is not (MTLTextureType.MTLTextureType2D or MTLTextureType.MTLTextureType2DMultisample))
        {
            throw new ArgumentException($"A renderer needs a texture with the type {MTLTextureType.MTLTextureType2D}, and not {type}. Give a 2D view of one layer.", name);
        }
        var usage = texture.Usage();
        return new()
        {
            Width = (uint)texture.Width(),
            Height = (uint)texture.Height(),
            Depth = (uint)texture.Depth(),
            MipLevels = (uint)texture.MipmapLevelCount(),
            ArrayLayers = (uint)texture.ArrayLength(),
            Format = known,
            Kind = TextureKind.Texture2D,
            SampleCount = texture.SampleCount() == 1 ? TextureSampleCount.Count1 : TextureSampleCount.Count4,
            Usage = (Has(MTLTextureUsage.MTLTextureUsageShaderRead) ? TextureUsage.Sampled : 0)
                | (Has(MTLTextureUsage.MTLTextureUsageRenderTarget) ? TextureUsage.RenderTarget : 0),
        };

        // A texture of unknown usage can have all.
        bool Has(MTLTextureUsage flag) => usage == MTLTextureUsage.MTLTextureUsageUnknown || (usage & flag) != 0;
    }

    /// <summary>Gets what a view reads as each channel of its texture. Another view of it does not take this over: it has to repeat it.</summary>
    public static TextureSwizzle GetSwizzle(MTLTextureProtocol texture)
    {
        var channels = texture.Swizzle();
        return new(Get(channels.red), Get(channels.green), Get(channels.blue), Get(channels.alpha));

        static TextureComponent Get(MTLTextureSwizzle channel) => channel switch
        {
            MTLTextureSwizzle.MTLTextureSwizzleZero => TextureComponent.Zero,
            MTLTextureSwizzle.MTLTextureSwizzleOne => TextureComponent.One,
            MTLTextureSwizzle.MTLTextureSwizzleRed => TextureComponent.Red,
            MTLTextureSwizzle.MTLTextureSwizzleGreen => TextureComponent.Green,
            MTLTextureSwizzle.MTLTextureSwizzleBlue => TextureComponent.Blue,
            _ => TextureComponent.Alpha,
        };
    }
}

/// <summary>Keeps an object of Objective-C for one of .NET that nobody has to dispose.</summary>
internal sealed class NativeReference : CriticalFinalizerObject, IDisposable
{
    private nint _handle;

    public NativeReference(nint handle) => _handle = objc_retain(new(handle)).Handle;

    ~NativeReference() => Release();

    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }

    private void Release()
    {
        var handle = Interlocked.Exchange(ref _handle, 0);
        if (handle != 0)
        {
            using var pool = new AutoreleasePool(); // The end of a texture or a buffer leaves its device there
            objc_release(new(handle));
        }
    }
}
