// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// The pipelines of the blend modes, and the copies of what is below them.
public sealed partial class VulkanRenderer
{
    // More copies than this for a pass become one of all pixels around them.
    private const int MaxCopiesPerPass = 16;

    private readonly Dictionary<(OutputDescription Output, BlendWay Way, BlendMode Mode, bool KeepsAlpha), Pipeline> _blendPipelines = [];
    private readonly Dictionary<OutputDescription, Pipeline> _limitPipelines = [];

    /// <summary>Gets or sets whether the GPU mixes some modes with two colors of a shader. Tests set it to false.</summary>
    internal bool HasSecondColor
    {
        get => _frame.HasSecondColor;
        set => _frame.HasSecondColor = value && _blendedShaders.Length > 0;
    }

    private Pipeline GetBlendPipeline(in BlendUse use, OutputDescription output, bool keepsAlpha)
    {
        // The working target starts with alpha one. Leave it there even when a mode erases part of the color.
        keepsAlpha &= !use.Mode.KeepsOpaque();
        var key = (output, use.Way, use.Way == BlendWay.Copy ? default : use.Mode, keepsAlpha);
        if (!_blendPipelines.TryGetValue(key, out var pipeline))
        {
            // With a copy, the shader has the final color, also for the pixels of a tile that the shape does not cover.
            pipeline = use.Way switch
            {
                BlendWay.Factors => CreateBlendPipeline(output, GetFactors(use.Mode), _shapeShadersWithImages, [_layout, _imageArray.Layout], 0, keepsAlpha),
                BlendWay.Filter => CreateBlendPipeline(output, null, _filterShaders, [_layout, _imageArray.Layout], 0),
                BlendWay.FilterProgram => CreateBlendPipeline(output, null, _filterProgramShaders, [_layout, _imageArray.Layout, _convertLayout], 0),
                BlendWay.FilterNeighbors => CreateBlendPipeline(output, null, _filterNeighborsShaders, [_layout, _imageArray.Layout, _convertLayout], 0),
                BlendWay.Plane => CreateBlendPipeline(output, Create(BlendFactor.One, BlendFactor.InverseSourceAlpha), GetPlaneShaders(), [_layout, _imageArray.Layout], 0, keepsAlpha),
                BlendWay.SecondColor => CreateBlendPipeline(output, GetFactors(use.Mode), _blendedShaders, [_layout, _imageArray.Layout], (uint)Unsafe.SizeOf<GpuBlendConstants>(), keepsAlpha),
                _ => CreateBlendPipeline(output, null, _copyBlendedShaders, [_layout, _imageArray.Layout, _convertLayout], (uint)Unsafe.SizeOf<GpuBlendConstants>(), keepsAlpha),
            };
            _blendPipelines.Add(key, pipeline);
        }
        return pipeline;
    }

    // Keeps the numbers of a sum at what a pixel can have.
    private Pipeline GetLimitPipeline(OutputDescription output)
    {
        if (!_limitPipelines.TryGetValue(output, out var pipeline))
        {
            pipeline = CreateBlendPipeline(output, Create(BlendFactor.One, BlendFactor.One, BlendFunction.Minimum), _limitShaders, [_layout], sizeof(float));
            _limitPipelines.Add(output, pipeline);
        }
        return pipeline;
    }

    private Pipeline CreateBlendPipeline(OutputDescription output, BlendAttachmentDescription? blend, Shader[] shaders, ResourceLayout[] layouts, uint constantsSize, bool keepsAlpha = false)
    {
        var attachment = blend ?? BlendAttachmentDescription.OverrideBlend;
        if (keepsAlpha)
        {
            attachment.ColorWriteMask &= ~ColorWriteMask.Alpha;
        }
        return _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            new BlendStateDescription(RgbaFloat.Black, attachment),
            output.DepthAttachment is null ? DepthStencilStateDescription.Disabled : new(true, false, ComparisonKind.Greater),
            RasterizerStateDescription.CullNone with { ScissorTestEnabled = true }, PrimitiveTopology.TriangleStrip, new ShaderSetDescription([], shaders), layouts, output)
        {
            PushConstantRanges = constantsSize == 0 ? [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())]
                : [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>()), new(ShaderStages.Fragment, (uint)Unsafe.SizeOf<GpuConstants>(), constantsSize)],
        });
    }

    // The source is multiplied by the coverage. So each mode is right for a pixel that is partly covered if the factor of what is below goes to 1 with
    // the source to 0. For the others, the second color of the shader is this factor.
    private static BlendAttachmentDescription GetFactors(BlendMode mode) => mode switch
    {
        BlendMode.DestinationOver => Create(BlendFactor.InverseDestinationAlpha, BlendFactor.One),
        BlendMode.DestinationOut => Create(BlendFactor.Zero, BlendFactor.InverseSourceAlpha),
        BlendMode.SourceAtop => Create(BlendFactor.DestinationAlpha, BlendFactor.InverseSourceAlpha),
        BlendMode.Xor => Create(BlendFactor.InverseDestinationAlpha, BlendFactor.InverseSourceAlpha),
        BlendMode.Plus => Create(BlendFactor.One, BlendFactor.One),
        BlendMode.Screen => new(true, BlendFactor.One, BlendFactor.InverseSourceColor, BlendFunction.Add, BlendFactor.One, BlendFactor.InverseSourceAlpha, BlendFunction.Add),
        BlendMode.Exclusion => new(true, BlendFactor.InverseDestinationColor, BlendFactor.InverseSourceColor, BlendFunction.Add, BlendFactor.One, BlendFactor.InverseSourceAlpha, BlendFunction.Add),
        BlendMode.Source => CreateWithSecondColor(BlendFactor.One),
        BlendMode.SourceIn => CreateWithSecondColor(BlendFactor.DestinationAlpha),
        BlendMode.SourceOut or BlendMode.DestinationAtop => CreateWithSecondColor(BlendFactor.InverseDestinationAlpha),
        BlendMode.Multiply => new(true, BlendFactor.InverseDestinationAlpha, BlendFactor.Source1Color, BlendFunction.Add, BlendFactor.InverseDestinationAlpha, BlendFactor.Source1Alpha, BlendFunction.Add),
        _ => CreateWithSecondColor(BlendFactor.Zero), // Clear, DestinationIn
    };

    private static BlendAttachmentDescription Create(BlendFactor source, BlendFactor destination, BlendFunction function = BlendFunction.Add)
        => new(true, source, destination, function, source, destination, function);

    private static BlendAttachmentDescription CreateWithSecondColor(BlendFactor source)
        => new(true, source, BlendFactor.Source1Color, BlendFunction.Add, source, BlendFactor.Source1Alpha, BlendFunction.Add);

    // Copying in the same format preserves colors even outside the range of Half.
    private void CopyTarget(CommandBuffer commands, Texture source, Framebuffer destination, in PixelArea area)
    {
        var texture = destination.ColorTargets[0].Target;
        if (source.Format != texture.Format || source.IsExternal || texture.IsExternal)
        {
            Convert(commands, source, destination, area, ColorConversion.None, Vector4.Zero);
            return;
        }
        for (var i = 0; i < area.Count; i++)
        {
            CopyRect(commands, source, texture, area[i]);
        }
        commands.SetFramebuffer(destination);
        SetViewport(commands, destination);
        commands.SetFullScissorRects();
    }

    private static void CopyRect(CommandBuffer commands, Texture source, Texture destination, Rect32 pixels)
    {
        var (x, y) = ((uint)pixels.Left, (uint)pixels.Top);
        commands.CopyTexture(source, x, y, 0, 0, 0, destination, x, y, 0, 0, 0, (uint)pixels.Width, (uint)pixels.Height, 1, 1);
    }

    // Before a pass, for the shaders that read what is below them.
    private void CopyPixels(CommandBuffer commands, Texture source, ReadOnlySpan<BlendUse> uses)
    {
        if (_layerTargets.GetCopy(source.Format) is not { } copy)
        {
            return;
        }
        var (count, all) = (0, default(Rect32));
        foreach (ref readonly var use in uses)
        {
            if (use.Way == BlendWay.Copy && !use.IsLeftOut)
            {
                (count, all) = (count + 1, Rect32.Union(all, use.Pixels));
            }
        }
        if (count > MaxCopiesPerPass)
        {
            CopyRect(commands, source, copy, all);
            return;
        }
        foreach (ref readonly var use in uses)
        {
            if (use.Way == BlendWay.Copy && !use.IsLeftOut)
            {
                CopyRect(commands, source, copy, use.Pixels);
            }
        }
    }
}
