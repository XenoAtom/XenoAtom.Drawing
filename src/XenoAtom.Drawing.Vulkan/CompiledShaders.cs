// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.IO.Compression;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The shaders of the folder Shaders. The build compiles and compresses them, see CompressShaders.targets.</summary>
/// <remarks>Each use of a property decompresses the shader again, so ask once, when the shader is created.</remarks>
internal static partial class CompiledShaders
{
    private static unsafe byte[] Decompress(ReadOnlySpan<byte> compressed, int length)
    {
        var shader = GC.AllocateUninitializedArray<byte>(length);

        // The bytes are a constant of the assembly, which does not move.
        fixed (byte* data = compressed)
        {
            using var stream = new DeflateStream(new UnmanagedMemoryStream(data, compressed.Length), CompressionMode.Decompress);
            stream.ReadExactly(shader);
        }

        return shader;
    }
}
