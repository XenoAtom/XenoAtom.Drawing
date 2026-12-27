// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>
/// A non-sRGB texture (<see cref="PixelFormat.R8_UNorm"/> or <see cref="PixelFormat.R8_G8_B8_A8_UNorm"/>) storing raw gain map bytes.
/// Never uses an sRGB format or enters the color sampling pipeline.
/// </summary>
internal sealed class RawMapTexture : IDisposable
{
    private readonly TextureView[] _levels;

    public ReaderList Readers = new();

    /// <summary>How many mip levels (0..WrittenLevels-1) have been uploaded for a whole-map texture.</summary>
    public int WrittenLevels;

    /// <summary>For a window map texture, the global map pixel rect currently uploaded at level 0.</summary>
    public Rect32 WrittenArea;

    public RawMapTexture(GraphicsDevice device, Size32 size, int levels, bool isGray)
    {
        (Size, IsGray) = (size, isGray);
        var format = isGray ? PixelFormat.R8_UNorm : PixelFormat.R8_G8_B8_A8_UNorm;
        Texture = device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, (uint)levels, 1, format, TextureUsage.Sampled));
        _levels = new TextureView[levels];
        try
        {
            for (var i = 0; i < levels; i++)
            {
                _levels[i] = device.CreateTextureView(new TextureViewDescription(Texture, format, (uint)i, 1, 0, 1));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Texture Texture { get; }

    public Size32 Size { get; }

    public int Levels => _levels.Length;

    public bool IsGray { get; }

    public TextureView GetLevel(int level) => _levels[level];

    public static long GetBytes(Size32 size, int levels, bool isGray)
    {
        var area = 0L;
        for (var i = 0; i < levels; i++)
        {
            area += (long)Math.Max(1, size.Width >> i) * Math.Max(1, size.Height >> i);
        }
        return area * (isGray ? 1 : 4);
    }

    public void Dispose()
    {
        foreach (var view in _levels)
        {
            view?.Dispose();
        }
        Texture.Dispose();
    }
}

/// <summary>
/// Computes applied 16-bit float textures for <see cref="GainMapImage"/> on the GPU using <c>GainMap.comp</c>.
/// Created lazily on first gain map draw so programs without gain maps pay no cost.
/// </summary>
internal sealed class GainMapWriter : IDisposable
{
    private const int GroupSize = 8;

    private readonly GraphicsDevice _device;
    private readonly OwnedObjects _objects = new();
    private readonly CommandBuffer _commands;
    private readonly Pipeline _pipeline;

    public GainMapWriter(GraphicsDevice device)
    {
        _device = device;
        try
        {
            _commands = _objects.Add(device.CreateCommandBuffer());
            var layout = _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(
                new ResourceLayoutElementDescription("JobBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
                new ResourceLayoutElementDescription("Target", ResourceKind.TextureReadWrite, ShaderStages.Compute),
                new ResourceLayoutElementDescription("BaseTexture", ResourceKind.TextureReadOnly, ShaderStages.Compute),
                new ResourceLayoutElementDescription("MapTexture", ResourceKind.TextureReadOnly, ShaderStages.Compute))));
            var shader = _objects.Add(device.CreateShader(new ShaderDescription(ShaderStages.Compute, CompiledShaders.Shaders.GainMap_comp)));
            _pipeline = _objects.Add(device.CreateComputePipeline(new ComputePipelineDescription(shader, layout)));
        }
        catch
        {
            _objects.Dispose();
            throw;
        }
    }

    /// <summary>Starts a one-time compute batch to write levels of an applied gain map texture.</summary>
    public Batch Begin(ImageTexture target)
    {
        _commands.Begin(CommandBufferBeginFlags.OneTime);
        try
        {
            _commands.SetPipeline(_pipeline);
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
            GainMin = new((float)meta.Red.Min, (float)meta.Green.Min, (float)meta.Blue.Min, (float)weight),
            GainRange = new((float)(meta.Red.Max - meta.Red.Min), (float)(meta.Green.Max - meta.Green.Min), (float)(meta.Blue.Max - meta.Blue.Min), 0),
            InvGamma = new((float)(1.0 / meta.Red.Gamma), (float)(1.0 / meta.Green.Gamma), (float)(1.0 / meta.Blue.Gamma), 0),
            BaseOffset = new((float)meta.Red.BaseOffset, (float)meta.Green.BaseOffset, (float)meta.Blue.BaseOffset, 0),
            AlternateOffset = new((float)meta.Red.AlternateOffset, (float)meta.Green.AlternateOffset, (float)meta.Blue.AlternateOffset, 0),
            Flags = flags,
        };

        static Vector4 ToVector(ColorVector v) => new((float)v.X, (float)v.Y, (float)v.Z, 0);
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
            int mapTexLevel,
            Size32 areaSize)
        {
            var commands = _writer._commands;
            var jobResource = commands.WriteTransient(new ReadOnlySpan<GpuGainMapJob>(in job));
            commands.SetComputeResources(0, jobResource, _target.GetTarget(targetLevel), baseTexture.GetTarget(baseTexLevel), mapTexture.GetLevel(mapTexLevel));
            commands.Dispatch((uint)(areaSize.Width + GroupSize - 1) / GroupSize, (uint)(areaSize.Height + GroupSize - 1) / GroupSize, 1);
            baseTexture.Readers.Add(commands.CurrentRecording);
            mapTexture.Readers.Add(commands.CurrentRecording);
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
