// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws pictures with a <see cref="GraphicsDevice"/>.</summary>
public sealed class VulkanRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly FrameBuilder _frame = new(new());
    private readonly Shader[] _shapeShaders;
    private readonly Shader[] _solidShaders;
    private readonly ResourceLayout _layout;
    private readonly Dictionary<OutputDescription, Pipelines> _pipelines = [];

    /// <summary>Creates a renderer.</summary>
    /// <param name="device">The device.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    public VulkanRenderer(GraphicsDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _shapeShaders = [CreateShader(ShaderStages.Vertex, CompiledShaders.Shaders.Shape_vert), CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Shape_frag)];
        _solidShaders = [CreateShader(ShaderStages.Vertex, CompiledShaders.Shaders.Solid_vert), CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Solid_frag)];
        _layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ShapeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex | ShaderStages.Fragment),
            new ResourceLayoutElementDescription("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment)));

        Shader CreateShader(ShaderStages stage, ReadOnlySpan<byte> code) => device.CreateShader(new ShaderDescription(stage, code));
    }

    /// <summary>Records the commands that draw a picture over what is in a framebuffer.</summary>
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public void Render(CommandBuffer commands, Framebuffer framebuffer, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Render(commands, framebuffer, picture.Content, options);
    }

    /// <summary>Records the commands that draw what is in a recorder, over what is in a framebuffer.</summary>
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public void Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        Render(commands, framebuffer, recorder.Content, options);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var pipelines in _pipelines.Values)
        {
            pipelines.Solid?.Dispose();
            pipelines.Shape.Dispose();
        }
        _pipelines.Clear();
        _layout.Dispose();
        foreach (var shader in (ReadOnlySpan<Shader>)[.. _shapeShaders, .. _solidShaders])
        {
            shader.Dispose();
        }
    }

    private void Render(CommandBuffer commands, Framebuffer framebuffer, in PictureContent content, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(framebuffer);
        var output = framebuffer.OutputDescription;
        var view = new Rect32(0, 0, (int)framebuffer.Width, (int)framebuffer.Height);
        var (depthScale, maxDraws) = output.DepthAttachment switch
        {
            null => (0, 0),
            { Format: PixelFormat.R16_UNorm } => (1f / ushort.MaxValue, ushort.MaxValue - 1),
            _ => (1f / GpuInstance.MaxDraws, GpuInstance.MaxDraws / 2),
        };
        _frame.Build(content, options.Transform, view, hasDepth: maxDraws > 0);
        if (_frame.Draws.Count > maxDraws && maxDraws > 0)
        {
            // Two draws would have the same depth.
            depthScale = 0;
            _frame.Build(content, options.Transform, view, hasDepth: false);
        }
        if (_frame.Draws.Count is 0 or > GpuInstance.MaxDraws)
        {
            return;
        }

        var pipelines = GetPipelines(output);
        BindableResource draws = Write(_frame.Draws.AsSpan()), clips = Write(_frame.Clips.AsSpan()), shapes = Write(_frame.Shapes.AsSpan()), edges = Write(_frame.Edges);
        commands.SetFramebuffer(framebuffer);
        commands.SetFullViewports();
        commands.SetFullScissorRects();
        if (output.DepthAttachment is not null)
        {
            commands.ClearDepthStencil(0);
        }
        if (_frame.Solids.Count > 0)
        {
            Draw(pipelines.Solid!, _frame.Solids.AsSpan());
        }
        if (_frame.Instances.Count > 0)
        {
            Draw(pipelines.Shape, _frame.Instances.AsSpan());
        }

        void Draw(Pipeline pipeline, ReadOnlySpan<GpuInstance> instances)
        {
            commands.SetPipeline(pipeline);
            commands.PushConstant(ShaderStages.Vertex, new GpuConstants(2f / framebuffer.Width, 2f / framebuffer.Height, depthScale, instances.Length - 1));
            commands.SetGraphicsResources(0, Write(instances), draws, clips, shapes, edges);
            commands.Draw(4, (uint)instances.Length, 0, 0);
        }

        // A buffer cannot be empty.
        TransientBufferRange Write<T>(ReadOnlySpan<T> values) where T : unmanaged => commands.WriteTransient(values.IsEmpty ? [default] : values);
    }

    private Pipelines GetPipelines(OutputDescription output)
    {
        ref var pipelines = ref CollectionsMarshal.GetValueRefOrAddDefault(_pipelines, output, out var exists);
        if (!exists)
        {
            // What comes later has a larger depth. A shape does not blend its edges over its own inside.
            var test = new DepthStencilStateDescription(true, false, ComparisonKind.Greater);
            var write = new DepthStencilStateDescription(true, true, ComparisonKind.Greater);
            var hasDepth = output.DepthAttachment is not null;
            pipelines = new(
                hasDepth ? CreatePipeline(BlendStateDescription.SingleOverrideBlend, write, _solidShaders) : null,
                CreatePipeline(BlendStateDescription.SinglePremultipliedAlphaBlend, hasDepth ? test : DepthStencilStateDescription.Disabled, _shapeShaders));
        }
        return pipelines;

        Pipeline CreatePipeline(BlendStateDescription blend, DepthStencilStateDescription depth, Shader[] shaders) => _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            blend, depth, RasterizerStateDescription.CullNone, PrimitiveTopology.TriangleStrip, new ShaderSetDescription([], shaders), _layout, output)
        {
            PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
        });
    }

    private readonly record struct Pipelines(Pipeline? Solid, Pipeline Shape);
}
