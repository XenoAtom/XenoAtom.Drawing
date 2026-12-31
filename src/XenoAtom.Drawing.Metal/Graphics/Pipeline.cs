// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Pomme;
using static Pomme.Foundation;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Metal.Graphics;

internal sealed unsafe class Pipeline : GraphicsObject
{
    public Pipeline(GraphicsDevice device, in ComputePipelineDescription description) : base(device)
    {
        using var pool = new AutoreleasePool();
        IsComputePipeline = true;
        Layouts = [description.ResourceLayout];
        var code = description.Shader.Code;
        GroupSize = new((nuint)code.GroupWidth, (nuint)code.GroupHeight, 1);
        var function = device.Adapter.Shaders.CreateFunction(code, []);
        NSError error = default;
        Compute = device.Native.NewComputePipelineStateWithFunctionError(function, &error);
        Release(function.Handle);
        if (Compute.Handle == 0)
        {
            throw device.CreateException($"The pipeline for {code.Name} cannot be created", error);
        }
    }

    public Pipeline(GraphicsDevice device, in GraphicsPipelineDescription description) : base(device)
    {
        using var pool = new AutoreleasePool();
        Layouts = description.ResourceLayouts;
        HasScissor = description.RasterizerState.ScissorTestEnabled;
        DepthStencil = device.Adapter.GetDepthStencilState(description.Outputs.DepthAttachment is null ? DepthStencilStateDescription.Disabled : description.DepthStencilState);
        foreach (var range in description.PushConstantRanges ?? [])
        {
            // The shader has the whole struct, whose size is a multiple of its largest alignment.
            var end = (range.Offset + range.SizeInBytes + 15) & ~15u;
            VertexConstants = (range.Stages & ShaderStages.Vertex) != 0 ? Math.Max(VertexConstants, end) : VertexConstants;
            FragmentConstants = (range.Stages & ShaderStages.Fragment) != 0 ? Math.Max(FragmentConstants, end) : FragmentConstants;
        }

        MTLFunctionProtocol vertex = default, fragment = default;
        var native = MTLRenderPipelineDescriptor.New();
        try
        {
            var (shaders, constants) = (description.ShaderSet.Shaders, description.ShaderSet.Specializations);
            vertex = device.Adapter.Shaders.CreateFunction(shaders[0].Code, constants);
            fragment = device.Adapter.Shaders.CreateFunction(shaders[1].Code, constants);
            native.SetVertexFunction(vertex);
            native.SetFragmentFunction(fragment);
            native.SetInputPrimitiveTopology(MTLPrimitiveTopologyClass.MTLPrimitiveTopologyClassTriangle);
            native.SetRasterSampleCount(description.Outputs.SampleCount == TextureSampleCount.Count1 ? 1u : 4u);
            if (description.Outputs.DepthAttachment is { } depth)
            {
                var format = depth.Format.ToMetal(TextureUsage.DepthStencil);
                native.SetDepthAttachmentPixelFormat(format);
                if (format == MTLPixelFormat.MTLPixelFormatDepth32Float_Stencil8)
                {
                    native.SetStencilAttachmentPixelFormat(format);
                }
            }
            var targets = native.ColorAttachments();
            for (var i = 0; i < description.Outputs.ColorAttachments.Length; i++)
            {
                var target = targets.ObjectAtIndexedSubscript((nuint)i);
                target.SetPixelFormat(description.Outputs.ColorAttachments[i].Format.ToMetal());
                var blend = description.BlendState.AttachmentStates[Math.Min(i, description.BlendState.AttachmentStates.Length - 1)];
                target.SetBlendingEnabled(blend.BlendEnabled);
                target.SetSourceRGBBlendFactor(ToMetal(blend.SourceColorFactor));
                target.SetDestinationRGBBlendFactor(ToMetal(blend.DestinationColorFactor));
                target.SetRgbBlendOperation((MTLBlendOperation)blend.ColorFunction);
                target.SetSourceAlphaBlendFactor(ToMetal(blend.SourceAlphaFactor));
                target.SetDestinationAlphaBlendFactor(ToMetal(blend.DestinationAlphaFactor));
                target.SetAlphaBlendOperation((MTLBlendOperation)blend.AlphaFunction);
                target.SetWriteMask(ToMetal(blend.ColorWriteMask));
            }

            NSError error = default;
            Render = device.Native.NewRenderPipelineStateWithDescriptorError(native, &error);
            if (Render.Handle == 0)
            {
                throw device.CreateException($"The pipeline for {shaders[0].Code.Name} and {shaders[1].Code.Name} cannot be created", error);
            }
        }
        finally
        {
            Release(native.Handle);
            Release(vertex.Handle);
            Release(fragment.Handle);
        }
    }

    public bool IsComputePipeline { get; }

    public ResourceLayout[] Layouts { get; }

    public MTLComputePipelineStateProtocol Compute { get; }

    public MTLSize GroupSize { get; }

    public MTLRenderPipelineStateProtocol Render { get; }

    /// <summary>The state of the depth, which belongs to the adapter.</summary>
    public MTLDepthStencilStateProtocol DepthStencil { get; }

    public bool HasScissor { get; }

    /// <summary>How many bytes of constants the vertex shader has.</summary>
    public uint VertexConstants { get; }

    /// <summary>How many bytes of constants the fragment shader has.</summary>
    public uint FragmentConstants { get; }

    protected override void Destroy()
    {
        Release(Compute.Handle);
        Release(Render.Handle);
    }

    private static MTLBlendFactor ToMetal(BlendFactor factor) => factor switch
    {
        BlendFactor.Zero => MTLBlendFactor.MTLBlendFactorZero,
        BlendFactor.One => MTLBlendFactor.MTLBlendFactorOne,
        BlendFactor.SourceAlpha => MTLBlendFactor.MTLBlendFactorSourceAlpha,
        BlendFactor.InverseSourceAlpha => MTLBlendFactor.MTLBlendFactorOneMinusSourceAlpha,
        BlendFactor.DestinationAlpha => MTLBlendFactor.MTLBlendFactorDestinationAlpha,
        BlendFactor.InverseDestinationAlpha => MTLBlendFactor.MTLBlendFactorOneMinusDestinationAlpha,
        BlendFactor.SourceColor => MTLBlendFactor.MTLBlendFactorSourceColor,
        BlendFactor.InverseSourceColor => MTLBlendFactor.MTLBlendFactorOneMinusSourceColor,
        BlendFactor.DestinationColor => MTLBlendFactor.MTLBlendFactorDestinationColor,
        BlendFactor.InverseDestinationColor => MTLBlendFactor.MTLBlendFactorOneMinusDestinationColor,
        BlendFactor.Source1Color => MTLBlendFactor.MTLBlendFactorSource1Color,
        BlendFactor.InverseSource1Color => MTLBlendFactor.MTLBlendFactorOneMinusSource1Color,
        BlendFactor.Source1Alpha => MTLBlendFactor.MTLBlendFactorSource1Alpha,
        BlendFactor.InverseSource1Alpha => MTLBlendFactor.MTLBlendFactorOneMinusSource1Alpha,
        _ => throw new ArgumentOutOfRangeException(nameof(factor), factor, "The factor does not exist."),
    };

    private static MTLColorWriteMask ToMetal(ColorWriteMask mask)
        => ((mask & ColorWriteMask.Red) != 0 ? MTLColorWriteMask.MTLColorWriteMaskRed : 0) | ((mask & ColorWriteMask.Green) != 0 ? MTLColorWriteMask.MTLColorWriteMaskGreen : 0)
        | ((mask & ColorWriteMask.Blue) != 0 ? MTLColorWriteMask.MTLColorWriteMaskBlue : 0) | ((mask & ColorWriteMask.Alpha) != 0 ? MTLColorWriteMask.MTLColorWriteMaskAlpha : 0);
}

/// <summary>The compiled shaders of a GPU. All renderers of the process share them, and they stay until it ends.</summary>
internal sealed unsafe class ShaderLibraries(MTLDeviceProtocol device)
{
    private readonly Dictionary<string, Entry> _entries = [];

    /// <summary>Creates a function, which the caller releases. The first call with a shader compiles it, if the system has not kept it from an earlier process.</summary>
    /// <param name="code">The shader.</param>
    /// <param name="constants">The constants of its pipeline. It needs not have all of them.</param>
    /// <exception cref="GraphicsException">Metal cannot create it.</exception>
    public MTLFunctionProtocol CreateFunction(in Gpu.CompiledShaders.CompressedShader code, ReadOnlySpan<SpecializationConstant> constants)
    {
        using var pool = new AutoreleasePool();
        var library = GetLibrary(code);
        var values = MTLFunctionConstantValues.New();
        foreach (var constant in constants)
        {
            var value = constant.Value;
            values.SetConstantValueTypeAtIndex(&value, constant.Type == ShaderConstantType.Bool ? MTLDataType.MTLDataTypeBool : MTLDataType.MTLDataTypeUInt, constant.Id);
        }
        NSError error = default;
        var function = library.NewFunctionWithNameConstantValuesError(NSString.FromUtf8("main0"u8), values, &error);
        ObjCRuntime.objc_release(new(values.Handle));
        return function.Handle != 0 ? function : throw new GraphicsException($"The shader {code.Name} has no function for these constants: {GraphicsDevice.GetMessage(error)}");
    }

    private MTLLibraryProtocol GetLibrary(in Gpu.CompiledShaders.CompressedShader code)
    {
        Entry? entry;
        lock (_entries)
        {
            if (!_entries.TryGetValue(code.Name, out entry))
            {
                _entries.Add(code.Name, entry = new());
            }
        }

        // Several threads can compile different shaders at once.
        lock (entry)
        {
            if (entry.Library.Handle == 0)
            {
                var options = MTLCompileOptions.New();
                options.SetLanguageVersion(MTLLanguageVersion.MTLLanguageVersion3_2);
                options.SetMathMode(MTLMathMode.MTLMathModeSafe); // The shaders count on infinity and on NaN
                NSError error = default;
                entry.Library = device.NewLibraryWithSourceOptionsError(NSString.FromUtf8(code.GetCode()), options, &error);
                ObjCRuntime.objc_release(new(options.Handle));
                if (entry.Library.Handle == 0)
                {
                    throw new GraphicsException($"The shader {code.Name} cannot be compiled: {GraphicsDevice.GetMessage(error)}");
                }
            }
            return entry.Library;
        }
    }

    private sealed class Entry
    {
        public MTLLibraryProtocol Library;
    }
}
