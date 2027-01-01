// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Pomme;
using XenoAtom.Drawing.Metal.Graphics;
using static Pomme.IOSurface;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Gpu;

/// <summary>What only Metal needs, or knows about textures of the application.</summary>
internal static class GpuBackend
{
    /// <summary>Begins calls of the device that do not come from the public renderer. The thread can have no pool, and Metal also leaves objects of its own.</summary>
    public static AutoreleasePool BeginCalls() => new();

    /// <summary>Gets how many command buffers the GPU could not complete so far.</summary>
    public static int GetFailureCount(GraphicsDevice device)
    {
        device.Refresh();
        return device.Failures.Count;
    }

    /// <summary>Prepares the depth of a target for a frame with so many instances.</summary>
    public static void PrepareDepth(Framebuffer target, int instanceCount) => target.DepthTarget?.Target.PrepareDepth(instanceCount);

    /// <summary>Gets whether a depth has memory now.</summary>
    public static bool HasDepthMemory(Texture depth) => depth.HasDepthMemory;

    /// <summary>Gets whether the commands of a device can read a texture. One of the application only needs the same GPU, because Metal has no other limits.</summary>
    public static bool CanRead(GraphicsDevice? device, Texture texture)
        => texture.IsExternal ? device is not null && texture.Native.AsMTLResourceProtocol.Device().RegistryID() == device.Native.RegistryID() : texture.Device == device;

    /// <summary>Gets whether two textures share their pixels: they are the same, one is a view of the other, or both show the same surface of the system.</summary>
    public static bool HasSamePixels(Texture texture, Texture other)
    {
        if (texture == other)
        {
            return true;
        }
        if (!texture.IsExternal || !other.IsExternal)
        {
            return false;
        }
        var (first, second) = (GetRoot(texture.Native), GetRoot(other.Native));
        if (first.Handle == second.Handle)
        {
            return true;
        }

        // Each search for a surface gives another object, with the same number.
        var (surface, otherSurface) = (first.Iosurface(), second.Iosurface());
        return surface.Handle != 0 && otherSurface.Handle != 0 && IOSurfaceGetID(surface) == IOSurfaceGetID(otherSurface) && first.IosurfacePlane() == second.IosurfacePlane();
    }

    /// <summary>Keeps what the planes of a video belong to until the GPU has read them. Metal only keeps the textures.</summary>
    public static void Keep(CommandBuffer commands, in VideoTextures textures)
    {
        if (textures.Holder is { PixelBuffer: not 0 } holder)
        {
            commands.KeepObject(holder.PixelBuffer);
        }
    }

    /// <summary>Lets go of the planes of a video that no renderer reads any more.</summary>
    public static void Release(in VideoTextures textures) => textures.Holder?.Return();

    private static MTLTextureProtocol GetRoot(MTLTextureProtocol texture)
    {
        while (texture.ParentTexture() is { Handle: not 0 } parent)
        {
            texture = parent;
        }
        return texture;
    }
}
