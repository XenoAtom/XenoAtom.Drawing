// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.IO.Compression;

namespace XenoAtom.Drawing.Gpu;

internal static partial class CompiledShaders
{
    /// <summary>How many textures the array of a shader has. The code of Metal needs a constant size.</summary>
    public const int ArrayTextures = 96;

    // All shaders are one compressed stream, because they share most of their code. It is only needed again when a new pipeline is the first with its shader.
    private static readonly WeakReference<byte[]?> s_code = new(null);
    private static readonly Lock s_lock = new();

    /// <summary>A place in the code of all shaders, in the shading language of Metal. Metal compiles it when a pipeline needs it.</summary>
    /// <param name="Name">The name of the file, which is unique.</param>
    /// <param name="Offset">Where the code begins.</param>
    /// <param name="Length">How many bytes it has, in UTF-8.</param>
    /// <param name="GroupWidth">The width of a group of a compute shader.</param>
    /// <param name="GroupHeight">The height of a group of a compute shader.</param>
    public readonly record struct CompressedShader(string Name, int Offset, int Length, int GroupWidth, int GroupHeight)
    {
        /// <summary>Gets the same. With Vulkan, this gets the code, but here nobody needs it before <see cref="GetCode"/>.</summary>
        public CompressedShader Decompress() => this;

        /// <summary>Gets the code.</summary>
        public ReadOnlySpan<byte> GetCode() => GetAllCode().AsSpan(Offset, Length);
    }

    private static byte[] GetAllCode()
    {
        lock (s_lock)
        {
            if (!s_code.TryGetTarget(out var code))
            {
                using var stream = typeof(CompiledShaders).Assembly.GetManifestResourceStream("Shaders.br")!;
                using var brotli = new BrotliStream(stream, CompressionMode.Decompress);
                using var memory = new MemoryStream();
                brotli.CopyTo(memory);
                code = memory.ToArray();
                s_code.SetTarget(code);
            }
            return code;
        }
    }
}
