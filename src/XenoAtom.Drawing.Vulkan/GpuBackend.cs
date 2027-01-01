// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Gpu;

/// <summary>What only Vulkan needs, or knows about textures of the application.</summary>
internal static class GpuBackend
{
    /// <summary>Begins calls of the device that do not come from the public renderer. Vulkan leaves nothing behind on the thread.</summary>
    public static Calls BeginCalls() => default;

    /// <summary>Gets how many command buffers the GPU could not complete. With Vulkan, the whole device is lost then.</summary>
    public static int GetFailureCount(GraphicsDevice device) => 0;

    /// <summary>Prepares the depth of a target for a frame with so many instances. With Vulkan, it always has memory.</summary>
    public static void PrepareDepth(Framebuffer target, int instanceCount)
    {
    }

    /// <summary>Gets whether a depth has memory. With Vulkan, it always has.</summary>
    public static bool HasDepthMemory(Texture depth) => true;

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

    public readonly struct Calls : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
