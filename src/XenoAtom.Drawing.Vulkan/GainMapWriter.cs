// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>
/// A single-level non-sRGB texture (<see cref="PixelFormat.R8_UNorm"/> or <see cref="PixelFormat.R8_G8_B8_A8_UNorm"/>)
/// storing raw gain map bytes for one level of an applied page. Never uses an sRGB format or enters the color pipeline.
/// </summary>
internal sealed class RawMapTexture : IDisposable
{
    public RawMapTexture(GraphicsDevice device, Size32 size, bool isGray)
    {
        (Size, IsGray) = (size, isGray);
        var format = isGray ? PixelFormat.R8_UNorm : PixelFormat.R8_G8_B8_A8_UNorm;
        Texture = device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, 1, 1, format, TextureUsage.Sampled));
        try
        {
            View = device.CreateTextureView(new TextureViewDescription(Texture, format, 0, 1, 0, 1));
        }
        catch
        {
            Texture.Dispose();
            throw;
        }
    }

    public Texture Texture { get; }

    public TextureView View { get; }

    public Size32 Size { get; }

    public bool IsGray { get; }

    /// <summary>Global pixel rectangle currently uploaded at level <see cref="MapLevel"/>.</summary>
    public Rect32 WrittenArea;

    /// <summary>Reduction level of the gain map currently uploaded.</summary>
    public int MapLevel = -1;

    public long Bytes => (long)Size.Width * Size.Height * (IsGray ? 1 : 4);

    public void Dispose()
    {
        View.Dispose();
        Texture.Dispose();
    }
}

/// <summary>
/// Source textures owned by an applied <see cref="GainMapImage"/> page: the base texture (same size and levels as the page)
/// and one single-level raw map texture per level of the page. Dropped when the page leaves, ages out, or under budget pressure.
/// </summary>
internal sealed class GainMapPageSources(int levels) : IDisposable
{
    public ImageTexture? BaseTexture;
    public readonly RawMapTexture?[] Maps = new RawMapTexture?[levels];
    public long LastWeightChangeFrame;

    public long Bytes
    {
        get
        {
            var total = BaseTexture is { } b ? ImageLevels.GetBytes(b.Size, b.Levels, b.IsFloat) : 0L;
            foreach (var map in Maps)
            {
                if (map is not null)
                {
                    total += map.Bytes;
                }
            }
            return total;
        }
    }

    public void Dispose()
    {
        BaseTexture?.Dispose();
        BaseTexture = null;
        for (var i = 0; i < Maps.Length; i++)
        {
            Maps[i]?.Dispose();
            Maps[i] = null;
        }
    }
}

/// <summary>Job layout for <c>RollOff.comp</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuRollOffJob
{
    public Vector4 RollOff;
    public uint TargetOrigin;
    public uint AreaSize;
    public uint BaseLocalOrigin;
    public uint Flags;
}

/// <summary>Compute pipeline for either <c>GainMap.comp</c> or <c>RollOff.comp</c>, created lazily or by <see cref="VulkanRenderer.PrepareAsync(Picture, CancellationToken)"/>.</summary>
internal sealed class GainMapPipelines : IDisposable
{
    private readonly OwnedObjects _objects = new();

    public GainMapPipelines(GraphicsDevice device, bool isRollOff)
    {
        try
        {
            var layout = isRollOff
                ? _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(
                    new ResourceLayoutElementDescription("JobBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
                    new ResourceLayoutElementDescription("Target", ResourceKind.TextureReadWrite, ShaderStages.Compute),
                    new ResourceLayoutElementDescription("BaseTexture", ResourceKind.TextureReadOnly, ShaderStages.Compute))))
                : _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(
                    new ResourceLayoutElementDescription("JobBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
                    new ResourceLayoutElementDescription("Target", ResourceKind.TextureReadWrite, ShaderStages.Compute),
                    new ResourceLayoutElementDescription("BaseTexture", ResourceKind.TextureReadOnly, ShaderStages.Compute),
                    new ResourceLayoutElementDescription("MapTexture", ResourceKind.TextureReadOnly, ShaderStages.Compute))));
            var code = isRollOff ? CompiledShaders.Shaders.RollOff_comp : CompiledShaders.Shaders.GainMap_comp;
            var shader = _objects.Add(device.CreateShader(new ShaderDescription(ShaderStages.Compute, code.Decompress())));
            Pipeline = _objects.Add(device.CreateComputePipeline(new ComputePipelineDescription(shader, layout)));
        }
        catch
        {
            _objects.Dispose();
            throw;
        }
    }

    public Pipeline Pipeline { get; }

    public void Dispose() => _objects.Dispose();
}

/// <summary>
/// Computes applied 16-bit float textures for <see cref="GainMapImage"/> (<c>GainMap.comp</c>) and HDR bitmap roll-off (<c>RollOff.comp</c>).
/// Created lazily on first use so programs without gain maps or HDR roll-off pay no cost.
/// </summary>
internal sealed class GainMapWriter : IDisposable
{
    private const int GroupSize = 8;

    private readonly GraphicsDevice _device;
    private readonly PipelineSet<GainMapPipelines> _pipelines;
    private readonly OwnedObjects _objects = new();
    private readonly CommandBuffer _commands;

    public GainMapWriter(GraphicsDevice device, PipelineSet<GainMapPipelines> pipelines)
    {
        (_device, _pipelines) = (device, pipelines);
        try
        {
            _commands = _objects.Add(device.CreateCommandBuffer());
        }
        catch
        {
            _objects.Dispose();
            throw;
        }
    }

    /// <summary>Starts a one-time compute batch to write levels of an applied gain map texture.</summary>
    public Batch Begin(ImageTexture target) => Begin(target, isRollOff: false);

    /// <summary>Starts a one-time compute batch to write levels of a highlight-rolled-off HDR bitmap texture.</summary>
    public Batch BeginRollOff(ImageTexture target) => Begin(target, isRollOff: true);

    private Batch Begin(ImageTexture target, bool isRollOff)
    {
        _commands.Begin(CommandBufferBeginFlags.OneTime);
        try
        {
            _commands.SetPipeline(_pipelines.GetExact(isRollOff ? 1 : 0).Pipeline);
            return new(this, target);
        }
        catch
        {
            _commands.Reset();
            throw;
        }
    }

    /// <summary>Creates the constant part of a <see cref="GpuGainMapJob"/> shared across levels of one <see cref="GainMapImage"/>.</summary>
    public static GpuGainMapJob CreateJobTemplate(GainMapImage image, double weight, bool baseTextureIsEncoded)
    {
        var meta = image.Metadata;
        GainMapFormula.GetMatrices(meta.Primaries, image.Base.Format, out var baseToGain, out var hasBaseToGain, out var gainToSrgb, out var hasGainToSrgb);
        var flags = GpuGainMapFlags.None;
        if (baseTextureIsEncoded) flags |= GpuGainMapFlags.BaseEncoded;
        if (image.GainMap.Format == BitmapFormat.Gray8Srgb) flags |= GpuGainMapFlags.IsGrayMap;
        if (image.Base.IsOpaque) flags |= GpuGainMapFlags.IsOpaque;
        if (hasBaseToGain) flags |= GpuGainMapFlags.HasBaseToGain;
        if (hasGainToSrgb) flags |= GpuGainMapFlags.HasGainToSrgb;

        return new()
        {
            BaseToGain0 = ToVector(baseToGain.Column0),
            BaseToGain1 = ToVector(baseToGain.Column1),
            BaseToGain2 = ToVector(baseToGain.Column2),
            GainToSrgb0 = ToVector(gainToSrgb.Column0),
            GainToSrgb1 = ToVector(gainToSrgb.Column1),
            GainToSrgb2 = ToVector(gainToSrgb.Column2),
            GainMin = new(ClampFloat(meta.Red.MinStops), ClampFloat(meta.Green.MinStops), ClampFloat(meta.Blue.MinStops), (float)weight),
            GainMax = new(ClampFloat(meta.Red.MaxStops), ClampFloat(meta.Green.MaxStops), ClampFloat(meta.Blue.MaxStops), 0),
            InvGamma = new(ClampInvGamma(meta.Red.Gamma), ClampInvGamma(meta.Green.Gamma), ClampInvGamma(meta.Blue.Gamma), 0),
            BaseOffset = new((float)meta.Red.BaseOffset, (float)meta.Green.BaseOffset, (float)meta.Blue.BaseOffset, 0),
            AlternateOffset = new((float)meta.Red.AlternateOffset, (float)meta.Green.AlternateOffset, (float)meta.Blue.AlternateOffset, 0),
            Flags = flags,
        };

        static Vector4 ToVector(ColorVector v) => new((float)v.X, (float)v.Y, (float)v.Z, 0);
        static float ClampFloat(double value) => (float)Math.Clamp(value, -float.MaxValue, float.MaxValue);
        static float ClampInvGamma(double gamma) => (float)Math.Min(1.0 / gamma, 1e30);
    }

    public void Dispose() => _objects.Dispose();

    public ref struct Batch : IDisposable
    {
        private readonly GainMapWriter _writer;
        private readonly ImageTexture _target;
        private bool _isDone;

        internal Batch(GainMapWriter writer, ImageTexture target)
        {
            _writer = writer;
            _target = target;
        }

        /// <summary>Dispatches <c>GainMap.comp</c> for one level (or sub-area of a level).</summary>
        public readonly void Dispatch(
            in GpuGainMapJob job,
            int targetLevel,
            ImageTexture baseTexture,
            int baseTexLevel,
            RawMapTexture mapTexture,
            Size32 areaSize)
        {
            var commands = _writer._commands;
            var jobResource = commands.WriteTransient(new ReadOnlySpan<GpuGainMapJob>(in job));
            commands.SetComputeResources(0, jobResource, _target.GetTarget(targetLevel), baseTexture.GetTarget(baseTexLevel), mapTexture.View);
            commands.Dispatch((uint)(areaSize.Width + GroupSize - 1) / GroupSize, (uint)(areaSize.Height + GroupSize - 1) / GroupSize, 1);
            baseTexture.Readers.Add(commands.CurrentRecording);
        }

        /// <summary>Dispatches <c>RollOff.comp</c> for one level (or sub-area of a level).</summary>
        public readonly void DispatchRollOff(
            in GpuRollOffJob job,
            int targetLevel,
            ImageTexture baseTexture,
            int baseTexLevel,
            Size32 areaSize)
        {
            var commands = _writer._commands;
            var jobResource = commands.WriteTransient(new ReadOnlySpan<GpuRollOffJob>(in job));
            commands.SetComputeResources(0, jobResource, _target.GetTarget(targetLevel), baseTexture.GetTarget(baseTexLevel));
            commands.Dispatch((uint)(areaSize.Width + GroupSize - 1) / GroupSize, (uint)(areaSize.Height + GroupSize - 1) / GroupSize, 1);
            baseTexture.Readers.Add(commands.CurrentRecording);
        }

        public void Submit()
        {
            var commands = _writer._commands;
            _target.Readers.Add(commands.CurrentRecording);
            commands.End();
            _writer._device.Submit(commands);
            _isDone = true;
            commands.Reset();
        }

        public void Dispose()
        {
            if (!_isDone)
            {
                _writer._commands.Reset();
                _isDone = true;
            }
        }
    }
}
