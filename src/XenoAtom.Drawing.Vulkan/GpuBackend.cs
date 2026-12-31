// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Gpu;

/// <summary>What Vulkan says about textures of the application.</summary>
internal static class GpuBackend
{
    /// <summary>Gets whether the commands of a device can read a texture.</summary>
    public static bool CanRead(GraphicsDevice? device, Texture texture) => texture.Device == device;

    /// <summary>Gets whether two textures are the same.</summary>
    public static bool HasSamePixels(Texture texture, Texture other) => texture == other;

    /// <summary>Keeps what the planes of a video belong to until the GPU has read them. Here, this is the task of the application.</summary>
    public static void Keep(CommandBuffer commands, in VideoTextures textures)
    {
    }

    /// <summary>Lets go of the planes of a video that no renderer reads any more. The application disposes them.</summary>
    public static void Release(in VideoTextures textures)
    {
    }
}
