using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What a shader of the folder Shaders gets beside the buffers of a frame.</summary>
internal enum StudyImages
{
    /// <summary>No image.</summary>
    None,

    /// <summary>The array of the renderer.</summary>
    Array,

    /// <summary>One texture, and the paints in a uniform buffer for the shaders that read them there.</summary>
    One,
}

/// <summary>A pipeline as <see cref="VulkanRenderer"/> creates it, or as it could.</summary>
/// <param name="Fragment">The SPIR-V of the fragment shader.</param>
/// <param name="Kind">Which vertex shader and which states it has.</param>
/// <param name="Constants">The first four constants: whether there are paints, clips with tiles, effects, and only gradients of one piece.</param>
/// <param name="Images">What it reads besides.</param>
internal sealed record StudyPipeline(byte[] Fragment, StudyKind Kind, string Constants, StudyImages Images = StudyImages.None);

/// <summary>What a pipeline draws.</summary>
internal enum StudyKind
{
    /// <summary>One large area for each draw call.</summary>
    Area,

    /// <summary>What covers whole pixels.</summary>
    Solid,

    /// <summary>All shapes.</summary>
    Shape,
}

/// <summary>Creates the pipelines of the study.</summary>
internal sealed class StudyPipelines
{
    private const uint SaltId = 9;
    private const uint SaltInstruction = 4 << 16 | 50; // OpSpecConstant with one number
    private const float NoSalt = 1.2345e-30f; // The number in the shaders

    private readonly GraphicsDevice _device;
    private readonly Dictionary<byte[], Shader> _shaders = [];
    private readonly byte[] _solidVertex = StudyShaders.Shaders.Solid_vert.ToArray();
    private readonly byte[] _shapeVertex = StudyShaders.Shaders.Shape_vert.ToArray();

    /// <param name="device">The device.</param>
    /// <param name="salt">See <see cref="Salt"/>.</param>
    public StudyPipelines(GraphicsDevice device, float? salt)
    {
        const ShaderStages both = ShaderStages.Vertex | ShaderStages.Fragment;
        _device = device;
        Salt = salt;
        NoAtlas = device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled));
        Layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ShapeBuffer", ResourceKind.StructuredBufferReadOnly, both),
            new ResourceLayoutElementDescription("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("Atlas", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("PaintBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("StopBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment)));
        ArrayLayout = new ImageArray(device, NoAtlas, VulkanRenderer.ResourcesWithImages).Layout;
        OneLayout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("ImageSampler", ResourceKind.Sampler, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("Textures", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("UniformPaints", ResourceKind.UniformBuffer, ShaderStages.Fragment)));
    }

    /// <summary>Gets or sets a small number that makes all shaders ones that no driver has seen, or null for shaders without it, as fast as the ones of the renderer.</summary>
    public float? Salt
    {
        get;
        set
        {
            field = value;
            _shaders.Clear();
        }
    }

    public Texture NoAtlas { get; }

    public ResourceLayout Layout { get; }

    public ResourceLayout ArrayLayout { get; }

    public ResourceLayout OneLayout { get; }

    /// <summary>Creates a pipeline.</summary>
    /// <param name="pipeline">What to create.</param>
    /// <param name="output">The target. With a depth, the pipeline has the states of the renderer for it.</param>
    public Pipeline Create(StudyPipeline pipeline, OutputDescription output)
    {
        var (isArea, isOpaque) = (pipeline.Kind == StudyKind.Area, pipeline.Kind == StudyKind.Solid && output.DepthAttachment is not null);
        SpecializationConstant[] constants = [.. pipeline.Constants.Select((c, i) => new SpecializationConstant((uint)i, c == '1'))];
        if (Salt is null)
        {
            constants = [.. constants, new(SaltId, 0f)]; // The compiler of the driver removes the code for it
        }
        Shader[] shaders = [GetShader(ShaderStages.Vertex, pipeline.Kind == StudyKind.Shape ? _shapeVertex : _solidVertex), GetShader(ShaderStages.Fragment, pipeline.Fragment)];
        ResourceLayout[] layouts = pipeline.Images switch
        {
            StudyImages.Array => [Layout, ArrayLayout],
            StudyImages.One => [Layout, OneLayout],
            _ => [Layout],
        };
        return _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            isOpaque ? BlendStateDescription.SingleOverrideBlend : BlendStateDescription.SinglePremultipliedAlphaBlend,
            output.DepthAttachment is not null ? new DepthStencilStateDescription(true, isOpaque, ComparisonKind.Greater) : DepthStencilStateDescription.Disabled,
            RasterizerStateDescription.CullNone with { ScissorTestEnabled = true }, PrimitiveTopology.TriangleStrip, new ShaderSetDescription([], shaders, constants), layouts, output)
        {
            PushConstantRanges = isArea ? [new(ShaderStages.Vertex | ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuAreaConstants>())] : [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
        });
    }

    private Shader GetShader(ShaderStages stage, byte[] code)
    {
        if (!_shaders.TryGetValue(code, out var shader))
        {
            shader = _device.CreateShader(new ShaderDescription(stage, Salt is { } salt ? AddSalt(code, salt) : code));
            _shaders.Add(code, shader);
        }
        return shader;
    }

    // The code is another one for each driver, also if it only looks at the shader and not at its constants.
    private static byte[] AddSalt(byte[] code, float salt)
    {
        code = [.. code];
        var words = MemoryMarshal.Cast<byte, uint>(code);
        var count = 0;
        for (var i = 5; i + 3 < words.Length; i++)
        {
            if (words[i] == SaltInstruction && words[i + 3] == BitConverter.SingleToUInt32Bits(NoSalt))
            {
                words[i + 3] = BitConverter.SingleToUInt32Bits(salt);
                count++;
            }
        }
        return count == 1 ? code : throw new InvalidOperationException($"A shader has {count} places for the salt.");
    }
}
