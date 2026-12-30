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
    private readonly Shader _fragmentShader = device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.OutputConvert_frag.Decompress()));
    private readonly Dictionary<(OutputDescription Output, uint Curve, uint Flags), PipelineSet<Pipeline>> _pipelines = [];

    /// <summary>Gets the only item with the pipeline of a last pass. Another thread can create it before the first frame.</summary>
    /// <param name="output">The target.</param>
    /// <param name="plan">How the picture gets into it.</param>
    /// <param name="options">The options of the frame.</param>
    public PipelineSet<Pipeline> GetPipelines(OutputDescription output, in TargetPlan plan, in RenderOptions options)
    {
        var format = output.ColorAttachments[0].Format;
        var isHardwareSrgb = format is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb;
        var isUnsignedFloat = format == PixelFormat.R11_G11_B10_Float;
        var isHalfFloat = format == PixelFormat.R16_G16_B16_A16_Float;

        var primaries = plan.OutputPrimaries;
        var outputCurve = plan.OutputCurve;
        var hasBackground = options.Background is not null;

        uint shaderCurve = outputCurve switch
        {
            OutputCurve.Srgb when !isHardwareSrgb => CurveSrgb,
            OutputCurve.Pq => CurvePq,
            OutputCurve.Hlg => CurveHlg,
            _ => CurveLinear,
        };

        var isExtended = outputCurve is OutputCurve.Linear or OutputCurve.ScRgb && primaries == ColorPrimaries.Srgb && !isUnsignedFloat;
        var isDisplayP3 = plan.BlendSpace.IsDisplayP3();
        var headroom = options.Output.Headroom;
        uint flags = 0;
        if (isDisplayP3 ? primaries != ColorPrimaries.DisplayP3 : primaries != ColorPrimaries.Srgb)
        {
            flags |= FlagHasMatrix;
        }
        if (plan.BlendSpace.IsEncoded())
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

        var key = (output, shaderCurve, flags);
        if (!_pipelines.TryGetValue(key, out var pipelines))
        {
            pipelines = CreateSet(output, shaderCurve, flags, hasBackground);
            _pipelines.Add(key, pipelines);
        }
        return pipelines;

        PipelineSet<Pipeline> CreateSet(OutputDescription output, uint curve, uint flags, bool hasBackground) => new(_ => _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            hasBackground ? BlendStateDescription.SingleOverrideBlend : BlendStateDescription.SinglePremultipliedAlphaBlend,
            DepthStencilStateDescription.Disabled,
            RasterizerStateDescription.CullNone with { ScissorTestEnabled = true },
            PrimitiveTopology.TriangleStrip,
            new ShaderSetDescription([], [_vertexShader, _fragmentShader], [new(0, curve), new(1, flags), TargetPlan.GetBlendBits(output, !hasBackground)]),
            _layout,
            output)
        {
            PushConstantRanges = [new(ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuOutputConstants>())],
        }), 1);
    }

    /// <summary>Gets the pipeline of the last pass of a frame, and its constants.</summary>
    /// <param name="output">The target.</param>
    /// <param name="plan">How the picture gets into it.</param>
    /// <param name="options">The options of the frame.</param>
    /// <param name="background">The numbers of <see cref="RenderOptions.Background"/>, if there is one.</param>
    /// <param name="constants">What the shader gets.</param>
    public Pipeline GetPass(OutputDescription output, in TargetPlan plan, in RenderOptions options, Vector4? background, out GpuOutputConstants constants)
    {
        var headroom = options.Output.Headroom;
        var scale = plan.OutputCurve switch
        {
            OutputCurve.ScRgb => (float)Math.Min(options.Output.WhiteLevel / 80.0, float.MaxValue),
            OutputCurve.Pq => (float)Math.Min(options.Output.WhiteLevel / ToneCurve.PqPeakNits, float.MaxValue),
            OutputCurve.Hlg => (float)(1.0 / ToneCurve.HlgPeak),
            _ => 1f,
        };
        var headroomValue = plan.OutputCurve == OutputCurve.Hlg
            ? (float)Math.Min(headroom ?? ToneCurve.HlgPeak, ToneCurve.HlgPeak)
            : (float)Math.Min(headroom ?? 1.0, float.MaxValue);

        var matrix = plan.BlendSpace.IsDisplayP3()
            ? plan.OutputPrimaries switch
            {
                ColorPrimaries.Srgb => ColorSpaceMatrix.DisplayP3ToSrgb,
                ColorPrimaries.Rec2020 => ColorSpaceMatrix.SrgbToRec2020 * ColorSpaceMatrix.DisplayP3ToSrgb,
                _ => new ColorSpaceMatrix(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            }
            : plan.OutputPrimaries switch
            {
                ColorPrimaries.DisplayP3 => ColorSpaceMatrix.SrgbToDisplayP3,
                ColorPrimaries.Rec2020 => ColorSpaceMatrix.SrgbToRec2020,
                _ => new ColorSpaceMatrix(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            };

        constants = new GpuOutputConstants(
            background ?? default,
            new((float)matrix.Column0.X, (float)matrix.Column0.Y, (float)matrix.Column0.Z, scale),
            new((float)matrix.Column1.X, (float)matrix.Column1.Y, (float)matrix.Column1.Z, headroomValue),
            new((float)matrix.Column2.X, (float)matrix.Column2.Y, (float)matrix.Column2.Z, 0));

        return GetPipelines(output, plan, options).GetExact(0);
    }

    /// <summary>Gets the number of pipelines.</summary>
    public int PipelineCount => _pipelines.Values.Sum(static pipelines => pipelines.ItemCount);

    public void Dispose()
    {
        foreach (var pipelines in _pipelines.Values)
        {
            pipelines.Dispose();
        }
        _pipelines.Clear();
        _fragmentShader.Dispose();
    }
}
