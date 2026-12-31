// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Gpu;

/// <summary>Lets the GPU convert the frames of videos into textures. The shader follows <see cref="VideoConverter"/>.</summary>
internal sealed class VideoWriter : IDisposable
{
    private const int GroupSize = 8;

    // A video needs one. This is only so that a program with ever new profiles does not collect them: with more, those that no video has needed for some time leave.
    private const int MaxCurves = 8;
    private const int MaxUnusedFrames = 120;

    private readonly GraphicsDevice _device;
    private readonly ImageWriter _images;
    private readonly OwnedObjects _objects = new();
    private readonly CommandBuffer _commands;
    private readonly DeviceBuffer _nothing; // For what a shader does not read
    private readonly PipelineSet<VideoPipelines> _pipelines;
    private readonly List<Curves> _curves = [];

    /// <summary>Creates a writer.</summary>
    /// <param name="device">The device.</param>
    /// <param name="images">What makes the smaller levels.</param>
    /// <param name="pipelines">What converts the frames. The writer does not dispose it.</param>
    public VideoWriter(GraphicsDevice device, ImageWriter images, PipelineSet<VideoPipelines> pipelines)
    {
        (_device, _images, _pipelines) = (device, images, pipelines);
        try
        {
            _commands = _objects.Add(device.CreateCommandBuffer());
            _nothing = _objects.Add(device.CreateBuffer(new BufferDescription(16, BufferUsage.StructuredBufferReadOnly)));
        }
        catch
        {
            _objects.Dispose();
            throw;
        }
    }

    /// <summary>Creates what the videos with a format share, including the conversion pipeline. Each frame has to do this before one of the other calls.</summary>
    /// <param name="format">The format.</param>
    /// <param name="frameNumber">The <see cref="ImageCache.FrameNumber"/>.</param>
    /// <param name="hasTextures">Whether the frame planes live in GPU textures.</param>
    /// <param name="isFloat">Whether the target texture is floating-point.</param>
    /// <param name="hasRollOff">Whether highlight roll-off will be applied into an extended linear sRGB texture.</param>
    public void Prepare(in VideoFormat format, long frameNumber, bool hasTextures = false, bool isFloat = false, bool hasRollOff = false)
    {
        if (HasCurves(format, hasRollOff))
        {
            (FindCurves(format.Profile) ?? CreateCurves(format.Profile, frameNumber)).LastFrame = frameNumber;
        }
        _ = _pipelines.GetExact(hasRollOff ? 1 : 0).Get(hasTextures, hasRollOff || isFloat);
    }

    /// <summary>Converts a frame whose planes are in memory, before all commands that are submitted later.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="texture">The texture. No recording reads the levels that are written.</param>
    /// <param name="levels">How many levels it gets.</param>
    /// <param name="writtenLevels">How many of them have this frame already.</param>
    /// <param name="rollOff">Optional highlight roll-off parameters <c>(Knee, Peak, D, 1 - D / L)</c>.</param>
    public void Write(VideoFrame frame, ImageTexture texture, int levels, int writtenLevels, Vector4? rollOff = null)
    {
        try
        {
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            Record(_commands, frame, texture, levels, writtenLevels, rollOff);
            _commands.End();
            texture.Readers.Add(_commands.CurrentRecording);
            _device.Submit(_commands);
        }
        finally
        {
            _commands.Reset();
        }
    }

    /// <summary>Converts a frame with the commands of somebody else, outside of a pass.</summary>
    /// <param name="commands">The commands.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="texture">The texture. No other recording reads the levels that are written.</param>
    /// <param name="levels">How many levels it gets.</param>
    /// <param name="writtenLevels">How many of them have this frame already.</param>
    /// <param name="rollOff">Optional highlight roll-off parameters <c>(Knee, Peak, D, 1 - D / L)</c>.</param>
    public void Record(CommandBuffer commands, VideoFrame frame, ImageTexture texture, int levels, int writtenLevels, Vector4? rollOff = null)
    {
        if (writtenLevels == 0)
        {
            Convert(commands, frame, texture, rollOff);
        }
        using var batch = _images.Begin(texture, commands);
        batch.AddLevels(texture.Size, new(Point32.Zero, texture.Size), Point32.Zero, levels, writtenLevels);
        batch.Submit();
    }

    /// <summary>Releases the conversion tables. Recordings keep the buffers they need.</summary>
    public void Trim()
    {
        foreach (var curves in _curves)
        {
            curves.Buffer.Dispose();
        }
        _curves.Clear();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Trim();
        _objects.Dispose();
    }

    private void Convert(CommandBuffer commands, VideoFrame frame, ImageTexture texture, Vector4? rollOff)
    {
        var video = frame.Video;
        var hasRollOff = rollOff is not null;
        var curves = HasCurves(video.Format, hasRollOff) ? FindCurves(video.Format.Profile)! : null;
        var isDirect = curves is null && !texture.IsFloat && !frame.HasAlpha && !hasRollOff;
        var job = CreateJob(video.Layout, frame, isDirect ? byte.MaxValue : ushort.MaxValue, hasRollOff);
        (job.GreenCurve, job.BlueCurve) = (curves?.GreenStart ?? 0, curves?.BlueStart ?? 0);
        job.Flags |= (isDirect ? GpuVideoFlags.IsDirect : 0) | (curves is null ? 0 : GpuVideoFlags.HasCurves) | (video.HasAlpha ? GpuVideoFlags.IsTransparent : 0);
        BindableResource jobs = rollOff is { } ro
            ? commands.WriteTransient<GpuVideoRollOffJob>([new() { Base = job, RollOff = ro }])
            : commands.WriteTransient<GpuVideoJob>([job]);
        BindableResource nothing = _nothing;
        var (y, u, v, alpha) = (nothing, nothing, nothing, nothing);
        if (frame.HasTextures)
        {
            var textures = frame.Textures;
            (y, u) = (textures.Y!, textures.U!);
            (v, alpha) = (textures.V ?? textures.U!, frame.HasAlpha ? textures.Alpha! : textures.Y!);
        }
        else if (frame.HasPlanes)
        {
            (y, u) = (commands.WriteTransient(frame.Y), commands.WriteTransient(frame.U));
            v = frame.HasPairs ? nothing : commands.WriteTransient(frame.V);
            alpha = frame.HasAlpha ? commands.WriteTransient(frame.Alpha) : nothing;
        }
        var pipeline = rollOff is not null
            ? _pipelines.GetExact(1).Get(frame.HasTextures, isFloat: true)
            : _pipelines.GetExact(0).Get(frame.HasTextures, texture.IsFloat);
        commands.SetPipeline(pipeline);
        commands.SetComputeResources(0, jobs, curves?.Buffer ?? _nothing, texture.GetTarget(0), y, u, v, alpha);
        commands.Dispatch((uint)(texture.Size.Width + GroupSize - 1) / GroupSize, (uint)(texture.Size.Height + GroupSize - 1) / GroupSize, 1);
        GpuBackend.Keep(commands, frame.Textures);
    }

    private static GpuVideoJob CreateJob(in VideoLayout layout, VideoFrame frame, float largest, bool hasRollOff)
    {
        var format = layout.Format;
        var numbers = VideoCoefficients.Create(format).ScaleAndRound(largest);
        var (visible, chroma) = (layout.VisibleArea, layout.ChromaArea);
        var (even, odd) = (layout.GetFarWeights(isOdd: false), layout.GetFarWeights(isOdd: true));
        var (halfWidth, halfHeight) = (layout.HasHalfWidth ? 1 : 0, layout.HasHalfHeight ? 1 : 0);
        var toTexture = format.Profile.ToSrgb ?? new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));
        if (!hasRollOff && format.BitmapFormat == BitmapFormat.Rgba8DisplayP3)
        {
            toTexture = ColorSpaceMatrix.DisplayP3ToSrgb.Invert() * toTexture;
        }
        return new()
        {
            FromY = numbers.IsIdentity ? new(0, numbers.Luma, 0, 0) : new(numbers.Luma, numbers.Luma, numbers.Luma, 0),
            FromU = numbers.IsIdentity ? new(0, 0, numbers.ColorLuma, 0) : new(0, numbers.GreenU, numbers.BlueU, 0),
            FromV = numbers.IsIdentity ? new(numbers.ColorLuma, 0, 0, 0) : new(numbers.RedV, numbers.GreenV, 0, 0),
            Offset = new(numbers.RedOffset, numbers.GreenOffset, numbers.BlueOffset, 0),
            ToTexture0 = ToVector(toTexture.Column0),
            ToTexture1 = ToVector(toTexture.Column1),
            ToTexture2 = ToVector(toTexture.Column2),
            Size = GpuImage.Pack(visible.Width, visible.Height),
            First = GpuImage.Pack(visible.Left, visible.Top),
            ChromaFirst = GpuImage.Pack(chroma.Left, chroma.Top),
            ChromaSize = GpuImage.Pack(chroma.Width, chroma.Height),
            IsSecond = GpuImage.Pack(visible.Left & halfWidth, visible.Top & halfHeight),
            IsHalf = GpuImage.Pack(halfWidth, halfHeight),
            FarWeights = (uint)(even.X | odd.X << 8 | even.Y << 16 | odd.Y << 24),
            StrideY = (uint)frame.StrideY / sizeof(uint),
            StrideChroma = (uint)frame.StrideChroma / sizeof(uint),
            StrideAlpha = (uint)frame.StrideY / sizeof(uint),
            Shift = format.UsesUpperBits && format.BitDepth > 8 ? 16 - (uint)format.BitDepth : 0,
            Mask = (1u << format.BitDepth) - 1,
            AlphaScale = numbers.Alpha,
            Flags = (frame.HasPlanes ? GpuVideoFlags.HasFrame : 0) | (frame.HasPairs ? GpuVideoFlags.HasPairs : 0) | (frame.HasAlpha ? GpuVideoFlags.HasAlpha : 0)
                | (format.BytesPerSample == 2 ? GpuVideoFlags.Has16Bits : 0) | (frame.HasAlpha && format.IsAlphaPremultiplied ? GpuVideoFlags.IsMultiplied : 0),
        };

        static Vector4 ToVector(ColorVector column) => new((float)column.X, (float)column.Y, (float)column.Z, 0);
    }

    // Without them, the texture has the primaries of the video, and the curve is that of sRGB, which the shader knows.
    // When rolling off, the texture is always extended linear sRGB, so non-sRGB profiles (including 8-bit Display P3) must go through the curves and matrix.
    private static bool HasCurves(in VideoFormat format, bool hasRollOff)
        => !format.Profile.IsSrgb && (hasRollOff || !(format.Profile.IsDisplayP3 && format.BitmapFormat == BitmapFormat.Rgba8DisplayP3));

    private Curves? FindCurves(ColorProfile profile)
    {
        foreach (var curves in _curves)
        {
            if (curves.Red == profile.GetCurve(0) && curves.Green == profile.GetCurve(1) && curves.Blue == profile.GetCurve(2))
            {
                return curves;
            }
        }
        return null;
    }

    private Curves CreateCurves(ColorProfile profile, long frameNumber)
    {
        for (var i = _curves.Count - 1; i >= 0 && _curves.Count >= MaxCurves; i--)
        {
            if (_curves[i].LastFrame < frameNumber - MaxUnusedFrames)
            {
                _curves[i].Buffer.Dispose(); // A recording that needs it keeps it alive
                _curves.RemoveAt(i);
            }
        }
        var result = new Curves(_device, profile.GetCurve(0), profile.GetCurve(1), profile.GetCurve(2));
        _curves.Add(result);
        return result;
    }

    /// <summary>The linear light of each number for the colors of a profile. Most profiles have the same curve for all three.</summary>
    private sealed class Curves
    {
        private const uint Count = ushort.MaxValue + 1;

        public Curves(GraphicsDevice device, ToneCurve red, ToneCurve green, ToneCurve blue)
        {
            (Red, Green, Blue) = (red, green, blue);
            GreenStart = green == red ? 0 : Count;
            BlueStart = blue == red ? 0 : blue == green ? GreenStart : GreenStart + Count;
            Buffer = device.CreateBuffer(new BufferDescription((Math.Max(GreenStart, BlueStart) + Count) * sizeof(float), BufferUsage.StructuredBufferReadOnly));
            try
            {
                device.UpdateBuffer(Buffer, 0, red.Table16);
                device.UpdateBuffer(Buffer, GreenStart * sizeof(float), green.Table16);
                device.UpdateBuffer(Buffer, BlueStart * sizeof(float), blue.Table16);
            }
            catch
            {
                Buffer.Dispose();
                throw;
            }
        }

        public ToneCurve Red { get; }

        public ToneCurve Green { get; }

        public ToneCurve Blue { get; }

        public DeviceBuffer Buffer { get; }

        /// <summary>Where the numbers for green begin.</summary>
        public uint GreenStart { get; }

        /// <summary>Where the numbers for blue begin.</summary>
        public uint BlueStart { get; }

        /// <summary>The last frame with a video that needs them.</summary>
        public long LastFrame { get; set; }
    }
}
