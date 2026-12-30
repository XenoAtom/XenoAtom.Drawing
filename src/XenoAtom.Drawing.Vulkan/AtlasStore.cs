// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The texture on the GPU with the coverage of tiles, which a compute shader writes.</summary>
/// <remarks>
/// As in <see cref="EdgeStore"/>, a slot is written once, in a submission of its own, and the texture gets new tiles only when no recording
/// reads it any more.
/// </remarks>
internal sealed class AtlasStore : IDisposable
{
    /// <summary>The number of tiles in a row. The shaders have the same number.</summary>
    public const int Columns = 256;

    /// <summary>The largest number of slots: a texture of 4096 × 4096 pixels, which is 16 MB.</summary>
    public const int MaxCapacity = 1 << 16;

    /// <summary>The number of slots at the beginning: 1 MB.</summary>
    public const int DefaultMinCapacity = 1 << 12;

    // The most groups in a dispatch.
    private const int MaxTilesPerDispatch = ushort.MaxValue;

    private const TextureUsage Usage = TextureUsage.Sampled | TextureUsage.Storage;

    private readonly GraphicsDevice _device;
    private readonly OwnedObjects _objects = new(); // All but the pages
    private readonly CommandBuffer _commands;
    private readonly Pipeline _pipeline;
    private readonly List<Page> _freePages = [];
    private Page _page;
    private FrameClock _clock;

    public AtlasStore(GraphicsDevice device, int capacity)
    {
        _device = device;
        try
        {
            _commands = _objects.Add(device.CreateCommandBuffer());
            var shader = _objects.Add(device.CreateShader(new ShaderDescription(ShaderStages.Compute, CompiledShaders.Shaders.Atlas_comp.Decompress())));
            var layout = _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(
                new ResourceLayoutElementDescription("TileBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
                new ResourceLayoutElementDescription("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
                new ResourceLayoutElementDescription("Atlas", ResourceKind.TextureReadWrite, ShaderStages.Compute))));
            _pipeline = _objects.Add(device.CreateComputePipeline(new ComputePipelineDescription(shader, layout)));
            _page = new(device, capacity);
        }
        catch
        {
            _objects.Dispose();
            throw;
        }
    }

    /// <summary>Gets the pixel of the texture in the upper left corner of a slot.</summary>
    public static Point32 GetPlace(int slot) => new(slot % Columns * TileBuilder.TileSize, slot / Columns * TileBuilder.TileSize);

    /// <summary>Gets whether a device can write the texture.</summary>
    public static bool IsSupported(GraphicsDevice device)
        => (device.Features & GraphicsFeatures.StorageImageExtendedFormats) != 0 && device.GetPixelFormatSupport(PixelFormat.R8_UNorm, TextureKind.Texture2D, Usage);

    /// <summary>Gets the texture for the shaders.</summary>
    public Texture Texture => _page.Texture;

    /// <summary>Gets the bytes of cached slots and spare textures, excluding unused room in the minimum atlas.</summary>
    public long GetBytes(int used, int minCapacity)
    {
        long count = Math.Max(used, _page.Capacity - minCapacity);
        foreach (var page in _freePages)
        {
            count += page.Capacity;
        }
        return count * TileBuilder.TileSize * TileBuilder.TileSize;
    }

    /// <summary>Ages spare textures once per frame.</summary>
    public void BeginFrame(FrameExtent extent = FrameExtent.Complete) => TilePage.BeginFrame(_freePages, _page, ref _clock, extent);

    /// <summary>Changes to another texture, whose slots are all free.</summary>
    /// <param name="capacity">The number of slots.</param>
    public void Replace(int capacity)
    {
        var next = TilePage.Take(_freePages, capacity, maxSpares: 2) ?? new Page(_device, capacity);
        _freePages.Add(_page);
        _page = next;
        _page.LastUse = _clock.Use(_page.LastUse);
    }

    /// <summary>Changes to a new texture, whose slots are all free, and disposes all others.</summary>
    /// <param name="capacity">The number of slots.</param>
    public void Trim(int capacity)
    {
        ReleaseSpares(long.MaxValue);
        var page = new Page(_device, capacity);
        _page.Texture.Dispose();
        _page = page;
        _clock = default;
    }

    /// <summary>Lets the GPU write tiles into their slots, before all commands that are submitted later.</summary>
    /// <param name="tiles">The tiles.</param>
    /// <param name="edges">The buffer with their edges.</param>
    public void Write(ReadOnlySpan<GpuAtlasTile> tiles, EdgeStore edges)
    {
        try
        {
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            _commands.SetPipeline(_pipeline);
            for (; !tiles.IsEmpty; tiles = tiles[Math.Min(tiles.Length, MaxTilesPerDispatch)..])
            {
                var part = tiles[..Math.Min(tiles.Length, MaxTilesPerDispatch)];
                _commands.SetComputeResources(0, _commands.WriteTransient(part), edges.Buffer, _page.Texture);
                _commands.Dispatch((uint)part.Length, 2, 1);
            }
            _commands.End();
            edges.AddReader(_commands.CurrentRecording);
            _page.Readers.Add(_commands.CurrentRecording);
            _device.Submit(_commands);
        }
        finally
        {
            _commands.Reset();
        }
    }

    /// <summary>Says that a recording reads the texture.</summary>
    public void AddReader(RecordingToken recording) => _page.Readers.Add(recording);

    /// <inheritdoc />
    public void Dispose()
    {
        _page.Texture.Dispose();
        ReleaseSpares(long.MaxValue);
        _objects.Dispose();
    }

    /// <summary>Frees spare textures and returns how many bytes remain to free.</summary>
    public long ReleaseSpares(long bytes) => TilePage.Release(_freePages, bytes, TileBuilder.TileSize * TileBuilder.TileSize);

    private sealed class Page(GraphicsDevice device, int capacity) : TilePage(capacity)
    {
        public readonly Texture Texture = device.CreateTexture(TextureDescription.Texture2D(Columns * TileBuilder.TileSize, (uint)(capacity / Columns * TileBuilder.TileSize), 1, 1, PixelFormat.R8_UNorm, Usage));

        public override void Dispose() => Texture.Dispose();
    }
}
