// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Last-pass conversion to wide-gamut or HDR output color spaces. Created lazily on first use.</summary>
internal sealed class OutputPass(GraphicsDevice device, Shader vertexShader, ResourceLayout layout) : IDisposable
{
    private const uint CurveLinear = 0;
    private const uint CurveSrgb = 1;
    private const uint CurvePq = 2;
    private const uint CurveHlg = 3;

    private const uint FlagHasMatrix = 1;
    private const uint FlagDecodeSrgb = 2;
    private const uint FlagClampNonNegative = 4;
    private const uint FlagClampHeadroom = 8;
    private const uint FlagHasBackground = 16;
    private const uint FlagClampOne = 32;
    private const uint FlagHalfFloat = 64;

    private readonly GraphicsDevice _device = device;
    private readonly Shader _vertexShader = vertexShader;
    private readonly ResourceLayout _layout = layout;
    private Shader? _fragmentShader;
    private readonly Dictionary<(OutputDescription Output, uint Curve, uint Flags), Pipeline> _pipelines = [];

    public void Draw(CommandBuffer commands, Texture source, Framebuffer framebuffer, PixelArea area, in TargetPlan plan, in RenderOptions options, Vector4? background)
    {
        var format = framebuffer.OutputDescription.ColorAttachments[0].Format;
        var isHardwareSrgb = format is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb;
        var isUnsignedFloat = format == PixelFormat.R11_G11_B10_Float;
        var isHalfFloat = format == PixelFormat.R16_G16_B16_A16_Float;

        var primaries = plan.OutputPrimaries;
        var outputCurve = plan.OutputCurve;
        var hasBackground = background is not null;

        uint shaderCurve = outputCurve switch
        {
            OutputCurve.Srgb when !isHardwareSrgb => CurveSrgb,
            OutputCurve.Pq => CurvePq,
            OutputCurve.Hlg => CurveHlg,
            _ => CurveLinear,
        };

        var isExtended = outputCurve is OutputCurve.Linear or OutputCurve.ScRgb && primaries == ColorPrimaries.Srgb && !isUnsignedFloat;
        var headroom = options.Output.Headroom;
        uint flags = 0;
        if (primaries != ColorPrimaries.Srgb)
        {
            flags |= FlagHasMatrix;
        }
        if (plan.IsEncoded)
        {
            flags |= FlagDecodeSrgb;
        }
        if (!isExtended)
        {
            flags |= FlagClampNonNegative;
        }
        if (headroom is not null && outputCurve != OutputCurve.Srgb)
        {
            flags |= FlagClampHeadroom;
        }
        if (hasBackground)
        {
            flags |= FlagHasBackground;
        }
        if (outputCurve == OutputCurve.Srgb && isHardwareSrgb)
        {
            flags |= FlagClampOne;
        }
        if (isHalfFloat)
        {
            flags |= FlagHalfFloat;
        }

        var pipeline = GetPipeline(framebuffer.OutputDescription, shaderCurve, flags, hasBackground);

        var scale = outputCurve switch
        {
            OutputCurve.ScRgb => (float)(options.Output.WhiteLevel / 80.0),
            OutputCurve.Pq => (float)(options.Output.WhiteLevel / ToneCurve.PqPeakNits),
            OutputCurve.Hlg => (float)(1.0 / ToneCurve.HlgPeak),
            _ => 1f,
        };
        var headroomValue = outputCurve == OutputCurve.Hlg
            ? (float)Math.Min(headroom ?? ToneCurve.HlgPeak, ToneCurve.HlgPeak)
            : (float)(headroom ?? 1.0);

        var matrix = primaries switch
        {
            ColorPrimaries.DisplayP3 => ColorSpaceMatrix.SrgbToDisplayP3,
            ColorPrimaries.Rec2020 => ColorSpaceMatrix.SrgbToRec2020,
            _ => new ColorSpaceMatrix(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
        };

        var constants = new GpuOutputConstants(
            background ?? default,
            new((float)matrix.Column0.X, (float)matrix.Column0.Y, (float)matrix.Column0.Z, scale),
            new((float)matrix.Column1.X, (float)matrix.Column1.Y, (float)matrix.Column1.Z, headroomValue),
            new((float)matrix.Column2.X, (float)matrix.Column2.Y, (float)matrix.Column2.Z, 0));

        commands.SetFramebuffer(framebuffer);
        VulkanRenderer.SetRenderArea(commands, framebuffer, area);
        if (hasBackground && area[0] == new Rect32(0, 0, (int)framebuffer.Width, (int)framebuffer.Height))
        {
            commands.ClearColorTarget(0, default);
        }
        commands.SetFullViewports();
        if (!_device.IsClipSpaceYInverted)
        {
            commands.SetViewport(0, new(0, framebuffer.Height, framebuffer.Width, -(float)framebuffer.Height, 0, 1));
        }
        commands.SetPipeline(pipeline);
        commands.PushConstant(ShaderStages.Fragment, constants);
        commands.SetGraphicsResources(0, source);
        for (var i = 0; i < area.Count; i++)
        {
            var pixels = area[i];
            commands.SetScissorRect(0, (uint)pixels.Left, (uint)pixels.Top, (uint)pixels.Width, (uint)pixels.Height);
            commands.Draw(4, 1, 0, 0);
        }
    }

    private Pipeline GetPipeline(OutputDescription output, uint curve, uint flags, bool hasBackground)
    {
        var key = (output, curve, flags);
        if (!_pipelines.TryGetValue(key, out var pipeline))
        {
            _fragmentShader ??= _device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.OutputConvert_frag));
            SpecializationConstant[] constants = [new(0, curve), new(1, flags)];
            pipeline = _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
                hasBackground ? BlendStateDescription.SingleOverrideBlend : BlendStateDescription.SinglePremultipliedAlphaBlend,
                DepthStencilStateDescription.Disabled,
                RasterizerStateDescription.CullNone with { ScissorTestEnabled = true },
                PrimitiveTopology.TriangleStrip,
                new ShaderSetDescription([], [_vertexShader, _fragmentShader], constants),
                _layout,
                output)
            {
                PushConstantRanges = [new(ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuOutputConstants>())],
            });
            _pipelines.Add(key, pipeline);
        }
        return pipeline;
    }

    public void Dispose()
    {
        foreach (var pipeline in _pipelines.Values)
        {
            pipeline.Dispose();
        }
        _pipelines.Clear();
        _fragmentShader?.Dispose();
        _fragmentShader = null;
    }
}
