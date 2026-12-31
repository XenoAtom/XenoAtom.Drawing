// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.MetalShaderGenerator;

/// <summary>Where Metal finds a resource of a shader.</summary>
/// <param name="Set">The set in GLSL.</param>
/// <param name="Binding">The binding in GLSL.</param>
/// <param name="Buffer">The index of a buffer.</param>
/// <param name="Texture">The index of a texture.</param>
/// <param name="Sampler">The index of a sampler.</param>
/// <param name="Count">How many places an array has.</param>
internal readonly record struct Slot(uint Set, uint Binding, uint Buffer, uint Texture, uint Sampler, uint Count = 1);

/// <summary>A shader in the language of Metal.</summary>
/// <param name="Source">The text.</param>
/// <param name="GroupWidth">The width of a group of a compute shader, or 0.</param>
/// <param name="GroupHeight">The height of a group of a compute shader, or 0.</param>
internal readonly record struct MetalShader(string Source, uint GroupWidth, uint GroupHeight);

/// <summary>Calls the C API of SPIRV-Cross, from the Vulkan SDK.</summary>
internal static unsafe partial class SpirvCross
{
    private const string Library = "spirv-cross-c-shared";
    private const uint PushConstantSet = uint.MaxValue;
    private const uint OptionMsl = 0x8000000, OptionVersion = 17 | OptionMsl, OptionPlatform = 31 | OptionMsl, OptionFlipVertexY = 4 | 0x1000000;
    private const int BackendMsl = 3, CaptureTakeOwnership = 1, ExecutionModeLocalSize = 17;

    /// <summary>Translates a shader.</summary>
    /// <param name="spirv">The shader as SPIR-V.</param>
    /// <param name="slots">The places of its resources.</param>
    /// <param name="pushConstants">The index of the buffer of its push constants.</param>
    /// <param name="version">The version of the language, such as 30200 for 3.2.</param>
    /// <returns>The shader for Metal.</returns>
    /// <exception cref="InvalidOperationException">SPIRV-Cross cannot translate the shader.</exception>
    public static MetalShader Translate(ReadOnlySpan<byte> spirv, ReadOnlySpan<Slot> slots, uint pushConstants, uint version)
    {
        Check(0, spvc_context_create(out var context));
        try
        {
            nint module, compiler, options;
            fixed (byte* words = spirv)
            {
                Check(context, spvc_context_parse_spirv(context, words, (nuint)spirv.Length / 4, out module));
            }
            Check(context, spvc_context_create_compiler(context, BackendMsl, module, CaptureTakeOwnership, out compiler));
            Check(context, spvc_compiler_create_compiler_options(compiler, out options));
            Check(context, spvc_compiler_options_set_uint(options, OptionVersion, version));
            Check(context, spvc_compiler_options_set_uint(options, OptionPlatform, 1)); // macOS
            Check(context, spvc_compiler_options_set_bool(options, OptionFlipVertexY, 1)); // The renderer has -1 at the top, as Vulkan
            Check(context, spvc_compiler_install_compiler_options(compiler, options));
            var stage = spvc_compiler_get_execution_model(compiler);
            foreach (var slot in slots)
            {
                Add(slot);
            }
            Add(new Slot(PushConstantSet, 0, pushConstants, 0, 0));
            Check(context, spvc_compiler_compile(compiler, out var source));
            return new MetalShader(Marshal.PtrToStringUTF8(source)!,
                spvc_compiler_get_execution_mode_argument_by_index(compiler, ExecutionModeLocalSize, 0),
                spvc_compiler_get_execution_mode_argument_by_index(compiler, ExecutionModeLocalSize, 1));

            void Add(Slot slot)
            {
                var binding = new ResourceBinding { Stage = stage, Set = slot.Set, Binding = slot.Binding, Count = slot.Count, Buffer = slot.Buffer, Texture = slot.Texture, Sampler = slot.Sampler };
                Check(context, spvc_compiler_msl_add_resource_binding_2(compiler, binding));
            }
        }
        finally
        {
            spvc_context_destroy(context);
        }
    }

    private static void Check(nint context, int result)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"SPIRV-Cross failed with {result}: {(context != 0 ? Marshal.PtrToStringUTF8(spvc_context_get_last_error_string(context)) : "")}");
        }
    }

    // spvc_msl_resource_binding_2
    private struct ResourceBinding
    {
        public int Stage;
        public uint Set;
        public uint Binding;
        public uint Count;
        public uint Buffer;
        public uint Texture;
        public uint Sampler;
    }

    [LibraryImport(Library)]
    private static partial int spvc_context_create(out nint context);

    [LibraryImport(Library)]
    private static partial void spvc_context_destroy(nint context);

    [LibraryImport(Library)]
    private static partial nint spvc_context_get_last_error_string(nint context);

    [LibraryImport(Library)]
    private static partial int spvc_context_parse_spirv(nint context, byte* spirv, nuint wordCount, out nint module);

    [LibraryImport(Library)]
    private static partial int spvc_context_create_compiler(nint context, int backend, nint module, int mode, out nint compiler);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_create_compiler_options(nint compiler, out nint options);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_options_set_uint(nint options, uint option, uint value);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_options_set_bool(nint options, uint option, byte value);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_install_compiler_options(nint compiler, nint options);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_get_execution_model(nint compiler);

    [LibraryImport(Library)]
    private static partial uint spvc_compiler_get_execution_mode_argument_by_index(nint compiler, int mode, uint index);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_msl_add_resource_binding_2(nint compiler, in ResourceBinding binding);

    [LibraryImport(Library)]
    private static partial int spvc_compiler_compile(nint compiler, out nint source);
}
