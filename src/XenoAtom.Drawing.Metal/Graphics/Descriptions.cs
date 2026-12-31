// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Metal.Graphics;

// The names of XenoAtom.Graphics, with which the files of XenoAtom.Drawing.Gpu talk to the GPU. Here is only what these files and their tests use.

internal enum PixelFormat : byte
{
    R8_UNorm,
    R8_G8_UNorm,
    R16_UNorm,
    R16_G16_UNorm,
    R32_Float,
    R32_UInt,
    R5_G6_B5_UNorm,
    R8_G8_B8_A8_UNorm,
    R8_G8_B8_A8_UNorm_SRgb,
    R8_G8_B8_A8_UInt,
    B8_G8_R8_A8_UNorm,
    B8_G8_R8_A8_UNorm_SRgb,
    R10_G10_B10_A2_UNorm,
    B10_G10_R10_A2_UNorm,
    R11_G11_B10_Float,
    R16_G16_B16_A16_UNorm,
    R16_G16_B16_A16_Float,
    R32_G32_B32_A32_Float,
    D32_Float_S8_UInt,
    BC1_Rgb_UNorm,
    BC1_Rgb_UNorm_SRgb,
    BC1_Rgba_UNorm,
    BC1_Rgba_UNorm_SRgb,
    BC2_UNorm,
    BC2_UNorm_SRgb,
    BC3_UNorm,
    BC3_UNorm_SRgb,
    BC7_UNorm,
    BC7_UNorm_SRgb,
}

[Flags]
internal enum TextureUsage : byte
{
    Sampled = 1 << 0,
    Storage = 1 << 1,
    RenderTarget = 1 << 2,
    DepthStencil = 1 << 3,
    Cubemap = 1 << 4,

    /// <summary>The texture is in a buffer that the CPU can read.</summary>
    Staging = 1 << 5,

    /// <summary>Views can have the format with or without sRGB. Metal always allows this.</summary>
    MutableFormat = 1 << 6,
}

internal enum TextureKind : byte
{
    Texture2D,
    Texture3D,
}

internal enum TextureSampleCount : byte
{
    Count1,
    Count4,
}

[Flags]
internal enum BufferUsage : byte
{
    StructuredBufferReadOnly = 1,
}

[Flags]
internal enum ShaderStages : byte
{
    None = 0,
    Vertex = 1,
    Fragment = 2,
    Compute = 4,
}

internal enum ResourceKind : byte
{
    StructuredBufferReadOnly,
    TextureReadOnly,
    TextureReadWrite,
    Sampler,
}

internal enum BlendFactor : byte
{
    Zero,
    One,
    SourceAlpha,
    InverseSourceAlpha,
    DestinationAlpha,
    InverseDestinationAlpha,
    SourceColor,
    InverseSourceColor,
    DestinationColor,
    InverseDestinationColor,
    Source1Color,
    InverseSource1Color,
    Source1Alpha,
    InverseSource1Alpha,
}

internal enum BlendFunction : byte
{
    Add,
    Subtract,
    ReverseSubtract,
    Minimum,
    Maximum,
}

[Flags]
internal enum ColorWriteMask : byte
{
    None = 0,
    Red = 1,
    Green = 2,
    Blue = 4,
    Alpha = 8,
    All = 15,
}

// In the order of MTLCompareFunction
internal enum ComparisonKind : byte
{
    Never,
    Less,
    Equal,
    LessEqual,
    Greater,
    NotEqual,
    GreaterEqual,
    Always,
}

internal enum PrimitiveTopology : byte
{
    TriangleStrip,
}

internal enum MapMode : byte
{
    Read,
}

internal enum GraphicsPipelineStage : byte
{
    BottomOfPipe,
}

[Flags]
internal enum CommandBufferBeginFlags : byte
{
    None = 0,

    /// <summary>The recording is submitted once. With Metal, this is so for each one.</summary>
    OneTime = 1,
}

[Flags]
internal enum GraphicsFeatures : byte
{
    None = 0,
    SampledImageArrayNonUniformIndexing = 1,
    RuntimeSizedArrays = 2,
    PartiallyBoundArrays = 4,
    DualSourceBlend = 8,
    StorageImageExtendedFormats = 16,

    /// <summary>All of them. Each GPU of Apple has them.</summary>
    Default = 31,
}

internal enum TextureComponent : byte
{
    Identity,
    Zero,
    One,
    Red,
    Green,
    Blue,
    Alpha,
}

internal enum ShaderConstantType : byte
{
    Bool,
    UInt32,
}

internal readonly record struct TextureSwizzle(TextureComponent Red, TextureComponent Green, TextureComponent Blue, TextureComponent Alpha)
{
    public static TextureSwizzle Opaque => new(TextureComponent.Identity, TextureComponent.Identity, TextureComponent.Identity, TextureComponent.One);

    public bool IsIdentity => Red is TextureComponent.Identity or TextureComponent.Red && Green is TextureComponent.Identity or TextureComponent.Green
        && Blue is TextureComponent.Identity or TextureComponent.Blue && Alpha is TextureComponent.Identity or TextureComponent.Alpha;
}

internal readonly record struct RgbaFloat(float R, float G, float B, float A)
{
    public RgbaFloat(Vector4 values) : this(values.X, values.Y, values.Z, values.W)
    {
    }

    public Vector4 ToVector4() => new(R, G, B, A);

    public static RgbaFloat Black => new(0, 0, 0, 1);

    public static RgbaFloat White => new(1, 1, 1, 1);

    public static RgbaFloat Red => new(1, 0, 0, 1);

    public static RgbaFloat Green => new(0, 1, 0, 1);

    public static RgbaFloat Blue => new(0, 0, 1, 1);

    public static RgbaFloat Yellow => new(1, 1, 0, 1);
}

internal readonly record struct Viewport(float X, float Y, float Width, float Height, float MinDepth, float MaxDepth);

internal record struct TextureDescription
{
    public uint Width;
    public uint Height;
    public uint Depth;
    public uint MipLevels;
    public uint ArrayLayers;
    public PixelFormat Format;
    public TextureUsage Usage;
    public TextureKind Kind;
    public TextureSampleCount SampleCount;

    public static TextureDescription Texture2D(uint width, uint height, uint mipLevels, uint arrayLayers, PixelFormat format, TextureUsage usage)
        => Texture2D(width, height, mipLevels, arrayLayers, format, usage, TextureSampleCount.Count1);

    public static TextureDescription Texture2D(uint width, uint height, uint mipLevels, uint arrayLayers, PixelFormat format, TextureUsage usage, TextureSampleCount sampleCount)
        => new() { Width = width, Height = height, Depth = 1, MipLevels = mipLevels, ArrayLayers = arrayLayers, Format = format, Usage = usage, SampleCount = sampleCount };

    public static TextureDescription Texture3D(uint width, uint height, uint depth, uint mipLevels, PixelFormat format, TextureUsage usage)
        => new() { Width = width, Height = height, Depth = depth, MipLevels = mipLevels, ArrayLayers = 1, Format = format, Usage = usage, Kind = TextureKind.Texture3D };
}

internal struct TextureViewDescription(Texture target, PixelFormat format, uint baseMipLevel, uint mipLevels, uint baseArrayLayer, uint arrayLayers)
{
    public Texture Target = target;
    public PixelFormat Format = format;
    public uint BaseMipLevel = baseMipLevel;
    public uint MipLevels = mipLevels;
    public uint BaseArrayLayer = baseArrayLayer;
    public uint ArrayLayers = arrayLayers;
    public TextureSwizzle Swizzle;

    public TextureViewDescription(Texture target) : this(target, target.Format)
    {
    }

    public TextureViewDescription(Texture target, PixelFormat format) : this(target, format, 0, target.MipLevels, 0, target.ArrayLayers)
    {
    }

    public TextureViewDescription(Texture target, uint baseMipLevel, uint mipLevels, uint baseArrayLayer, uint arrayLayers)
        : this(target, target.Format, baseMipLevel, mipLevels, baseArrayLayer, arrayLayers)
    {
    }
}

internal readonly record struct BufferDescription(uint SizeInBytes, BufferUsage Usage);

internal readonly record struct ShaderDescription(ShaderStages Stage, Gpu.CompiledShaders.CompressedShader Code);

internal record struct ResourceLayoutElementDescription(string Name, ResourceKind Kind, ShaderStages Stages)
{
    public uint Count = 1;
}

internal readonly struct ResourceLayoutDescription(params ResourceLayoutElementDescription[] elements)
{
    public readonly ResourceLayoutElementDescription[] Elements = elements;
}

internal readonly struct FramebufferDescription(Texture? depthTarget, params Texture[] colorTargets)
{
    public readonly Texture? DepthTarget = depthTarget;
    public readonly Texture[] ColorTargets = colorTargets;
}

internal readonly record struct OutputAttachmentDescription(PixelFormat Format);

// A key of dictionaries. The renderer has at most one target, and the others only count.
internal readonly record struct OutputDescription
{
    private readonly OutputAttachmentDescription[] _colorAttachments;

    public OutputDescription(OutputAttachmentDescription? depthAttachment, params ReadOnlySpan<OutputAttachmentDescription> colorAttachments)
        : this(depthAttachment, colorAttachments, TextureSampleCount.Count1)
    {
    }

    public OutputDescription(OutputAttachmentDescription? depthAttachment, ReadOnlySpan<OutputAttachmentDescription> colorAttachments, TextureSampleCount sampleCount)
        => (DepthAttachment, _colorAttachments, SampleCount) = (depthAttachment, colorAttachments.ToArray(), sampleCount);

    public OutputAttachmentDescription? DepthAttachment { get; }

    public ReadOnlySpan<OutputAttachmentDescription> ColorAttachments => _colorAttachments;

    public TextureSampleCount SampleCount { get; }

    public bool Equals(OutputDescription other)
        => DepthAttachment == other.DepthAttachment && SampleCount == other.SampleCount && ColorAttachments.SequenceEqual(other.ColorAttachments);

    public override int GetHashCode()
    {
        var hash = HashCode.Combine(DepthAttachment, SampleCount, ColorAttachments.Length);
        return ColorAttachments.IsEmpty ? hash : HashCode.Combine(hash, ColorAttachments[0]);
    }
}

internal record struct BlendAttachmentDescription(
    bool BlendEnabled, ColorWriteMask ColorWriteMask, BlendFactor SourceColorFactor, BlendFactor DestinationColorFactor, BlendFunction ColorFunction,
    BlendFactor SourceAlphaFactor, BlendFactor DestinationAlphaFactor, BlendFunction AlphaFunction)
{
    public BlendAttachmentDescription(
        bool blendEnabled, BlendFactor sourceColorFactor, BlendFactor destinationColorFactor, BlendFunction colorFunction,
        BlendFactor sourceAlphaFactor, BlendFactor destinationAlphaFactor, BlendFunction alphaFunction)
        : this(blendEnabled, ColorWriteMask.All, sourceColorFactor, destinationColorFactor, colorFunction, sourceAlphaFactor, destinationAlphaFactor, alphaFunction)
    {
    }

    public static BlendAttachmentDescription OverrideBlend
        => new(false, BlendFactor.One, BlendFactor.Zero, BlendFunction.Add, BlendFactor.One, BlendFactor.Zero, BlendFunction.Add);
}

internal readonly struct BlendStateDescription(RgbaFloat blendFactor, params BlendAttachmentDescription[] attachments)
{
    public readonly RgbaFloat BlendFactor = blendFactor;
    public readonly BlendAttachmentDescription[] AttachmentStates = attachments;

    public static BlendStateDescription SingleOverrideBlend { get; } = new(default, BlendAttachmentDescription.OverrideBlend);

    public static BlendStateDescription SinglePremultipliedAlphaBlend { get; } = new(default, new BlendAttachmentDescription(
        true, Graphics.BlendFactor.One, Graphics.BlendFactor.InverseSourceAlpha, BlendFunction.Add, Graphics.BlendFactor.One, Graphics.BlendFactor.InverseSourceAlpha, BlendFunction.Add));
}

internal readonly record struct DepthStencilStateDescription(bool DepthTestEnabled, bool DepthWriteEnabled, ComparisonKind DepthComparison)
{
    public static DepthStencilStateDescription Disabled => new(false, false, ComparisonKind.Always);
}

internal record struct RasterizerStateDescription
{
    public bool ScissorTestEnabled;

    public static RasterizerStateDescription CullNone => default;
}

internal readonly record struct SpecializationConstant(uint Id, ShaderConstantType Type, uint Value)
{
    public SpecializationConstant(uint id, bool value) : this(id, ShaderConstantType.Bool, value ? 1u : 0u)
    {
    }

    public SpecializationConstant(uint id, uint value) : this(id, ShaderConstantType.UInt32, value)
    {
    }
}

internal readonly record struct PushConstantRangeDescription(ShaderStages Stages, uint Offset, uint SizeInBytes);

// The renderer has no vertex buffers. The first argument is an empty array.
internal readonly struct ShaderSetDescription(object[] vertexLayouts, Shader[] shaders, params SpecializationConstant[] specializations)
{
    public readonly object[] VertexLayouts = vertexLayouts;
    public readonly Shader[] Shaders = shaders;
    public readonly SpecializationConstant[] Specializations = specializations;
}

internal struct GraphicsPipelineDescription(
    BlendStateDescription blendState, DepthStencilStateDescription depthStencilState, RasterizerStateDescription rasterizerState, PrimitiveTopology topology,
    ShaderSetDescription shaderSet, ResourceLayout[] resourceLayouts, OutputDescription outputs)
{
    public BlendStateDescription BlendState = blendState;
    public DepthStencilStateDescription DepthStencilState = depthStencilState;
    public RasterizerStateDescription RasterizerState = rasterizerState;
    public PrimitiveTopology PrimitiveTopology = topology;
    public ShaderSetDescription ShaderSet = shaderSet;
    public ResourceLayout[] ResourceLayouts = resourceLayouts;
    public OutputDescription Outputs = outputs;
    public PushConstantRangeDescription[]? PushConstantRanges;

    public GraphicsPipelineDescription(
        BlendStateDescription blendState, DepthStencilStateDescription depthStencilState, RasterizerStateDescription rasterizerState, PrimitiveTopology topology,
        ShaderSetDescription shaderSet, ResourceLayout resourceLayout, OutputDescription outputs)
        : this(blendState, depthStencilState, rasterizerState, topology, shaderSet, [resourceLayout], outputs)
    {
    }
}

internal readonly struct ComputePipelineDescription(Shader shader, ResourceLayout resourceLayout)
{
    public readonly Shader Shader = shader;
    public readonly ResourceLayout ResourceLayout = resourceLayout;
}

internal readonly struct GraphicsDeviceOptions()
{
    /// <summary>Is called with each new object. An exception of it makes the creation fail.</summary>
    public Action<GraphicsObject>? OnResourceCreated { get; init; }

    public GraphicsFeatures OptionalFeatures { get; init; } = GraphicsFeatures.Default;
}

internal readonly struct GraphicsLimits
{
    public uint MaxStructuredBufferRange { get; init; }

    public uint MaxTextureSize { get; init; }

    public uint MaxRenderTargetSize { get; init; }

    public uint MaxTexturesPerStage { get; init; }

    public uint MaxTexturesPerPipeline { get; init; }

    public uint MaxResourcesPerStage { get; init; }
}

internal readonly record struct GraphicsMemoryStatistics(int AllocationCount, ulong UsedBytes, ulong ReservedBytes);
