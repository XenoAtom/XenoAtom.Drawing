// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws pictures with a <see cref="GraphicsDevice"/>.</summary>
public sealed class VulkanRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly FrameBuilder _frame = new(new());
    private readonly Shader _vertexShader;
    private readonly Shader _fragmentShader;
    private readonly ResourceLayout _layout;
    private readonly Dictionary<OutputDescription, Pipeline> _pipelines = [];

    /// <summary>Creates a renderer.</summary>
    /// <param name="device">The device.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    public VulkanRenderer(GraphicsDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _vertexShader = device.CreateShader(new ShaderDescription(ShaderStages.Vertex, CompiledShaders.Shaders.Shape_vert));
        _fragmentShader = device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.Shape_frag));
        _layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment)));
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
        foreach (var pipeline in _pipelines.Values)
        {
            pipeline.Dispose();
        }
        _pipelines.Clear();
        _layout.Dispose();
        _fragmentShader.Dispose();
        _vertexShader.Dispose();
    }

    private void Render(CommandBuffer commands, Framebuffer framebuffer, in PictureContent content, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(framebuffer);
        _frame.Build(content, options.Transform, new(0, 0, (int)framebuffer.Width, (int)framebuffer.Height));
        if (_frame.Instances.Count == 0)
        {
            return;
        }

        commands.SetFramebuffer(framebuffer);
        commands.SetFullViewports();
        commands.SetFullScissorRects();
        commands.SetPipeline(GetPipeline(framebuffer.OutputDescription));
        commands.PushConstant(ShaderStages.Vertex, new Vector2(2f / framebuffer.Width, 2f / framebuffer.Height));
        commands.SetGraphicsResources(0,
            commands.WriteTransient(_frame.Instances.AsSpan()),
            commands.WriteTransient(_frame.Draws.AsSpan()),
            commands.WriteTransient(_frame.Clips.AsSpan()),
            commands.WriteTransient(_frame.Edges.IsEmpty ? [default] : _frame.Edges));
        commands.Draw(4, (uint)_frame.Instances.Count, 0, 0);
    }

    private Pipeline GetPipeline(OutputDescription output)
    {
        ref var pipeline = ref CollectionsMarshal.GetValueRefOrAddDefault(_pipelines, output, out _);
        return pipeline ??= _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            BlendStateDescription.SinglePremultipliedAlphaBlend,
            DepthStencilStateDescription.Disabled,
            RasterizerStateDescription.CullNone,
            PrimitiveTopology.TriangleStrip,
            new ShaderSetDescription([], [_vertexShader, _fragmentShader]),
            _layout,
            output)
        {
            PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<Vector2>())],
        });
    }
}
