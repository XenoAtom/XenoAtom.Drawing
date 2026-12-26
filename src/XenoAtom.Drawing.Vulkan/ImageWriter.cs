// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Lets the GPU write the pixels of bitmaps into a texture, and make their smaller levels.</summary>
/// <remarks>
/// The processor only copies the bytes of the bitmaps. Compute shaders convert them, multiply them by their alpha, and make each level from the
/// one before, in linear light. All images of a batch go together: there is one dispatch for each level.
/// </remarks>
internal sealed class ImageWriter : IDisposable
{
    /// <summary>What a batch has at most: 64 MB, which is an image of 4096 × 4096 pixels.</summary>
    public const int DefaultMaxLength = 1 << 26;

    private const int BlockSize = 16;

    // The most groups in a dispatch.
    private const int MaxBlocksPerDispatch = ushort.MaxValue;

    private readonly GraphicsDevice _device;
    private readonly OwnedObjects _objects = new();
    private readonly CommandBuffer _commands;
    private readonly Pipeline[] _pipelines;

    // The first one reads the pixels, and each other one makes a level.
    private readonly List<Pass> _passes = [];

    /// <summary>Creates a writer.</summary>
    /// <param name="device">The device.</param>
    /// <param name="maxLength">The most bytes of pixels in a batch.</param>
    public ImageWriter(GraphicsDevice device, int maxLength = DefaultMaxLength)
    {
        _device = device;
        MaxLength = (int)Math.Min(device.Adapter.Limits.MaxStructuredBufferRange, maxLength);
        try
        {
            _commands = _objects.Add(device.CreateCommandBuffer());
            var (readLayout, reduceLayout) = (CreateLayout(ResourceKind.StructuredBufferReadOnly), CreateLayout(ResourceKind.TextureReadOnly));
            _pipelines =
            [
                CreatePipeline(CompiledShaders.Shaders.ImageRead8_comp, readLayout), CreatePipeline(CompiledShaders.Shaders.ImageRead16_comp, readLayout),
                CreatePipeline(CompiledShaders.Shaders.ImageReduce8_comp, reduceLayout), CreatePipeline(CompiledShaders.Shaders.ImageReduce16_comp, reduceLayout),
            ];
        }
        catch
        {
            _objects.Dispose();
            throw;
        }

        Pipeline CreatePipeline(ReadOnlySpan<byte> code, ResourceLayout layout)
        {
            var shader = _objects.Add(device.CreateShader(new ShaderDescription(ShaderStages.Compute, code)));
            return _objects.Add(device.CreateComputePipeline(new ComputePipelineDescription(shader, layout)));
        }

        ResourceLayout CreateLayout(ResourceKind source) => _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("JobBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
            new ResourceLayoutElementDescription("BlockBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
            new ResourceLayoutElementDescription("Target", ResourceKind.TextureReadWrite, ShaderStages.Compute),
            new ResourceLayoutElementDescription("Source", source, ShaderStages.Compute))));
    }

    /// <summary>Gets the most bytes of pixels in a batch.</summary>
    public int MaxLength { get; }

    /// <summary>Gets how many bytes of a batch the pixels of an area need.</summary>
    public static long GetLength(BitmapFormat format, Size32 area) => (long)GetStride(format, area.Width) * area.Height;

    /// <summary>Writes an area of an image, and what it changes in the smaller levels. It can have any size.</summary>
    /// <param name="texture">The texture. No recording reads these pixels.</param>
    /// <param name="pixels">All rows of the image.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="area">The pixels to write, at least one.</param>
    /// <param name="place">Where the first pixel of the image is in the texture.</param>
    /// <param name="levels">The number of levels of the image.</param>
    public void Write(ImageTexture texture, ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, Rect32 area, Point32 place, int levels)
    {
        var rowsPerBatch = Math.Max(1, MaxLength / GetStride(format, area.Width));
        for (var top = area.Top; top < area.Bottom;)
        {
            var part = new Rect32(area.Left, top, area.Right, (int)Math.Min((long)top + rowsPerBatch, area.Bottom));
            using var batch = Begin(texture, (int)GetLength(format, part.Size));
            batch.AddPixels(pixels, size.Width * format.BytesPerPixel, format, alpha, part, place);
            top = part.Bottom;
            if (top == area.Bottom)
            {
                batch.AddLevels(size, area, place, levels);
            }
            batch.Submit();
        }
    }

    /// <summary>Sets all pixels of a new texture to zero, before all commands that are submitted later. Its memory can have any numbers.</summary>
    /// <param name="texture">The texture.</param>
    public void Clear(ImageTexture texture)
    {
        try
        {
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            _commands.ClearTexture(texture.Texture);
            _commands.End();
            _device.Submit(_commands);
        }
        finally
        {
            _commands.Reset();
        }
    }

    /// <summary>Starts to write into places of a texture that no recording reads.</summary>
    /// <param name="texture">The texture.</param>
    /// <param name="length">The sum of <see cref="GetLength"/> for all pixels that follow, at most <see cref="MaxLength"/>.</param>
    public Batch Begin(ImageTexture texture, int length)
    {
        Debug.Assert(length <= MaxLength);
        BeginLevels();
        _commands.Begin(CommandBufferBeginFlags.OneTime);
        try
        {
            return new(this, texture, length);
        }
        catch
        {
            _commands.Reset();
            throw;
        }
    }

    /// <summary>Starts to make levels in the commands of somebody else: after this call, <see cref="AddLevels"/> for each image, and then <see cref="DrawLevels"/>.</summary>
    public void BeginLevels()
    {
        foreach (var pass in _passes)
        {
            pass.Clear();
        }
    }

    /// <summary>Makes the smaller levels of an image, after all pixels of the largest one are written.</summary>
    /// <param name="size">The size of the image.</param>
    /// <param name="area">The pixels that have changed. The others of the smaller levels stay.</param>
    /// <param name="place">Where the first pixel of the image is in the texture. It can be divided by 2 for each level.</param>
    /// <param name="levels">The number of levels of the image, with the largest one.</param>
    /// <param name="writtenLevels">How many of them are there already.</param>
    public void AddLevels(Size32 size, Rect32 area, Point32 place, int levels, int writtenLevels)
    {
        for (var level = 1; level < levels; level++)
        {
            var next = GetNextSize(size);
            area = GetNextArea(area, size, next);
            if (level >= writtenLevels)
            {
                GetPass(level).Add(new()
                {
                    Area = GpuImage.Pack(area.Left, area.Top),
                    AreaEnd = GpuImage.Pack(area.Right, area.Bottom),
                    Place = GpuImage.Pack(place.X >> level, place.Y >> level),
                    SourcePlace = GpuImage.Pack(place.X >> (level - 1), place.Y >> (level - 1)),
                    SourceSize = GpuImage.Pack(size.Width, size.Height),
                }, area.Size);
            }
            size = next;
        }
    }

    /// <summary>Records the work of all calls of <see cref="AddLevels"/>.</summary>
    /// <param name="commands">Where to record it.</param>
    /// <param name="texture">The texture with the images.</param>
    public void DrawLevels(CommandBuffer commands, ImageTexture texture)
    {
        for (var level = 1; level < texture.Levels; level++)
        {
            Dispatch(commands, level, texture, texture.GetSource(level - 1));
        }
    }

    /// <inheritdoc />
    public void Dispose() => _objects.Dispose();

    private static Size32 GetNextSize(Size32 size) => new(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));

    // The pixels of the next level that cover a part of the area.
    private static Rect32 GetNextArea(Rect32 area, Size32 size, Size32 next)
    {
        return new(Floor(area.Left, size.Width, next.Width), Floor(area.Top, size.Height, next.Height),
            Ceiling(area.Right, size.Width, next.Width), Ceiling(area.Bottom, size.Height, next.Height));

        static int Floor(int value, int size, int next) => (int)((long)value * next / size);

        static int Ceiling(int value, int size, int next) => (int)(((long)value * next + size - 1) / size);
    }

    // The shaders read numbers with 32 bits, so each row begins with one.
    private static int GetStride(BitmapFormat format, int width) => (width * format.BytesPerPixel + 3) & ~3;

    private Pass GetPass(int level)
    {
        while (_passes.Count <= level)
        {
            _passes.Add(new());
        }
        return _passes[level];
    }

    private void Dispatch(CommandBuffer commands, int level, ImageTexture texture, BindableResource source)
    {
        var pass = GetPass(level);
        if (pass.Blocks.Count == 0)
        {
            return;
        }

        commands.SetPipeline(_pipelines[(level == 0 ? 0 : 2) + (texture.IsFloat ? 1 : 0)]);
        var jobs = commands.WriteTransient<GpuImageJob>(pass.Jobs.AsSpan());
        for (ReadOnlySpan<GpuImageBlock> blocks = pass.Blocks.AsSpan(); !blocks.IsEmpty; blocks = blocks[Math.Min(blocks.Length, MaxBlocksPerDispatch)..])
        {
            var part = blocks[..Math.Min(blocks.Length, MaxBlocksPerDispatch)];
            commands.SetComputeResources(0, jobs, commands.WriteTransient(part), texture.GetTarget(level), source);
            commands.Dispatch((uint)part.Length, 2, 1);
        }
    }

    /// <summary>What a dispatch writes.</summary>
    private sealed class Pass
    {
        public UnsafeList<GpuImageJob> Jobs = new();
        public UnsafeList<GpuImageBlock> Blocks = new();

        public void Clear()
        {
            Jobs.Clear();
            Blocks.Clear();
        }

        public void Add(in GpuImageJob job, Size32 area)
        {
            var index = (uint)Jobs.Count;
            Jobs.Add(job);
            for (var y = 0; y * BlockSize < area.Height; y++)
            {
                for (var x = 0; x * BlockSize < area.Width; x++)
                {
                    Blocks.Add(new(index, GpuImage.Pack(x, y)));
                }
            }
        }
    }

    /// <summary>What goes to the GPU together. Without <see cref="Submit"/>, nothing is written.</summary>
    public ref struct Batch : IDisposable
    {
        private readonly ImageWriter _writer;
        private readonly ImageTexture _texture;
        private readonly TransientBufferRange _buffer;
        private readonly Span<byte> _pixels;
        private int _length;
        private bool _isDone;

        internal Batch(ImageWriter writer, ImageTexture texture, int length)
        {
            _writer = writer;
            _texture = texture;
            if (length > 0)
            {
                _buffer = writer._commands.AllocateTransient((uint)length, out _pixels);
            }
        }

        /// <summary>Copies pixels of a bitmap, which can change afterwards.</summary>
        /// <param name="pixels">All rows of the bitmap.</param>
        /// <param name="stride">The number of bytes from the start of a row to the start of the next one.</param>
        /// <param name="format">The format of the pixels.</param>
        /// <param name="alpha">What their alpha means.</param>
        /// <param name="area">The pixels to copy.</param>
        /// <param name="place">Where the first pixel of the bitmap is in the texture.</param>
        public void AddPixels(ReadOnlySpan<byte> pixels, int stride, BitmapFormat format, BitmapAlpha alpha, Rect32 area, Point32 place)
        {
            Debug.Assert(!area.IsEmpty && format.NeedsFloat == _texture.IsFloat);
            var newStride = GetStride(format, area.Width);
            var rowLength = area.Width * format.BytesPerPixel;
            var target = _pixels.Slice(_length, newStride * area.Height);
            var source = pixels[(area.Top * stride + area.Left * format.BytesPerPixel)..];
            if (rowLength == stride && newStride == stride)
            {
                source[..target.Length].CopyTo(target);
            }
            else
            {
                for (var y = 0; y < area.Height; y++)
                {
                    source.Slice(y * stride, rowLength).CopyTo(target[(y * newStride)..]);
                }
            }

            _writer.GetPass(0).Add(new()
            {
                Area = GpuImage.Pack(area.Left, area.Top),
                AreaEnd = GpuImage.Pack(area.Right, area.Bottom),
                Place = GpuImage.Pack(place.X, place.Y),
                First = (uint)_length / sizeof(uint),
                Stride = (uint)newStride / sizeof(uint),
                Kind = (uint)format | (uint)alpha << 16,
            }, area.Size);
            _length += target.Length;
        }

        /// <inheritdoc cref="ImageWriter.AddLevels" />
        public readonly void AddLevels(Size32 size, Rect32 area, Point32 place, int levels) => _writer.AddLevels(size, area, place, levels, writtenLevels: 1);

        /// <summary>Lets the GPU do the work, before all commands that are submitted later.</summary>
        public void Submit()
        {
            var commands = _writer._commands;
            _writer.Dispatch(commands, 0, _texture, _buffer);
            _writer.DrawLevels(commands, _texture);
            commands.End();
            _texture.Readers.Add(commands.CurrentRecording);
            _writer._device.Submit(commands);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!_isDone)
            {
                _isDone = true;
                _writer._commands.Reset();
            }
        }
    }
}
