// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The buffer on the GPU with the edges of all tiles.</summary>
/// <remarks>
/// <para>
/// A place in the buffer is written once, before anything reads it, and the device makes these updates before its next submission. So a
/// recording can be submitted late, more than once, or never.
/// </para>
/// <para>
/// What moves goes to another buffer. The old one stays alive while a recording needs it, and is written again only when none does.
/// </para>
/// </remarks>
internal sealed class EdgeStore : IDisposable
{
    /// <summary>A good number of edges for <c>minCapacity</c>: 2 MB.</summary>
    public const int DefaultMinCapacity = 1 << 18;

    private static readonly uint s_edgeSize = (uint)Unsafe.SizeOf<TileEdge>();

    private readonly GraphicsDevice _device;
    private readonly CommandBuffer _commands;
    private readonly List<Page> _freePages = [];
    private readonly int _minCapacity;
    private Page _page;
    private FrameClock _clock;

    /// <summary>Creates the buffer.</summary>
    /// <param name="device">The device.</param>
    /// <param name="minCapacity">The number of edges for which there is always a place, a power of two.</param>
    public EdgeStore(GraphicsDevice device, int minCapacity)
    {
        (_device, _minCapacity) = (device, minCapacity);
        _commands = device.CreateCommandBuffer();
        try
        {
            _page = new(device, minCapacity);
            Capacity = minCapacity;
        }
        catch
        {
            _commands.Dispose();
            throw;
        }
    }

    /// <summary>Gets the buffer for the shaders.</summary>
    public DeviceBuffer Buffer => _page.Buffer;

    /// <summary>Gets how many edges to collect before compacting, so that a frame does not depend on which spare was free.</summary>
    public int Capacity { get; private set; }

    /// <summary>Gets the bytes of cached edges and spare buffers, excluding unused room in the minimum buffer.</summary>
    public long GetBytes(int used)
    {
        long count = Math.Max(used, _page.Capacity - _minCapacity);
        foreach (var page in _freePages)
        {
            count += page.Capacity;
        }
        return count * s_edgeSize;
    }

    /// <summary>Ages spare buffers once per frame.</summary>
    public void BeginFrame(FrameExtent extent = FrameExtent.Complete) => TilePage.BeginFrame(_freePages, _page, ref _clock, extent);

    /// <summary>Changes to another buffer.</summary>
    /// <param name="count">How many edges must fit into it.</param>
    /// <param name="copies">What it gets from the current one.</param>
    public void Replace(int count, ReadOnlySpan<EdgeCopy> copies)
    {
        var capacity = Math.Max(_minCapacity, (int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)count), _device.Adapter.Limits.MaxStructuredBufferRange / s_edgeSize));
        if (Capacity == capacity * 2)
        {
            capacity = Capacity; // A picture that changes needs a bit more or less each time, and would get a new buffer again and again
        }
        // Compaction alternates between two buffers. A zoom can need one pair at each end.
        var page = TilePage.Take(_freePages, capacity, maxSpares: 3) ?? new Page(_device, capacity);
        if (!copies.IsEmpty)
        {
            try
            {
                _commands.Begin(CommandBufferBeginFlags.OneTime);
                foreach (var copy in copies)
                {
                    _commands.CopyBuffer(_page.Buffer, (uint)copy.From * s_edgeSize, page.Buffer, (uint)copy.To * s_edgeSize, (uint)copy.Count * s_edgeSize);
                }
                _commands.End();
                _page.Readers.Add(_commands.CurrentRecording);
                _device.Submit(_commands);
            }
            catch
            {
                page.Buffer.Dispose();
                throw;
            }
            finally
            {
                _commands.Reset();
            }
        }

        _freePages.Add(_page);
        _page = page;
        Capacity = capacity;
        _page.LastUse = _clock.Use(_page.LastUse);
    }

    /// <summary>Changes to a new buffer of the least size, without any edges, and disposes all others.</summary>
    public void Trim()
    {
        ReleaseSpares(long.MaxValue);
        var page = new Page(_device, _minCapacity);
        _page.Buffer.Dispose();
        _page = page;
        Capacity = _minCapacity;
        _clock = default;
    }

    /// <summary>Writes edges to a place that nothing has used yet.</summary>
    public void Upload(int first, ReadOnlySpan<TileEdge> edges) => _device.UpdateBuffer(_page.Buffer, (uint)first * s_edgeSize, edges);

    /// <summary>Says that a recording reads the buffer.</summary>
    public void AddReader(RecordingToken recording) => _page.Readers.Add(recording);

    /// <inheritdoc />
    public void Dispose()
    {
        // A recording that is still in use keeps what it needs.
        _page.Buffer.Dispose();
        ReleaseSpares(long.MaxValue);
        _commands.Dispose();
    }

    /// <summary>Frees spare buffers and returns how many bytes remain to free.</summary>
    public long ReleaseSpares(long bytes) => TilePage.Release(_freePages, bytes, s_edgeSize);

    private sealed class Page(GraphicsDevice device, int capacity) : TilePage(capacity)
    {
        public readonly DeviceBuffer Buffer = device.CreateBuffer(new BufferDescription((uint)capacity * s_edgeSize, BufferUsage.StructuredBufferReadOnly));

        public override void Dispose() => Buffer.Dispose();
    }
}
