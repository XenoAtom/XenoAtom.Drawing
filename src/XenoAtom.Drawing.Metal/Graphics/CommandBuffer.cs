// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Pomme;
using XenoAtom.Drawing.Helpers;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal.Graphics;

/// <summary>Records commands, for one thread at a time.</summary>
/// <remarks>
/// A pass begins with its first draw, when all of its clears are known: they cost nothing at the beginning of a pass. Everything that a draw needs is kept here, and
/// goes to the encoder of Metal only when it has changed.
/// </remarks>
internal sealed unsafe class CommandBuffer(GraphicsDevice device) : GraphicsObject(device)
{
    // Every use of transient memory can begin at such a place: the values of the shaders have at most 16 bytes.
    private const uint TransientAlignment = 32;

    private const int MaxConstants = 128;

    private readonly BindingTable _graphics = new();
    private readonly BindingTable _compute = new();
    private readonly byte[] _constants = new byte[MaxConstants];

    private RecordingToken _token;
    private RecordingState _state;

    // At most one of them is open.
    private MTLRenderCommandEncoderProtocol _render;
    private MTLComputeCommandEncoderProtocol _computeEncoder;
    private MTLBlitCommandEncoderProtocol _blit;

    // The pass that the next draw needs
    private Framebuffer? _framebuffer;
    private Area _area;
    private RgbaFloat? _clearColor;
    private float? _clearDepth;
    private bool _hasLostDepth;
    private Viewport _viewport;
    private Area _scissor;
    private Pipeline? _pipeline;
    private Pipeline? _computePipeline;

    // What the open encoder of a pass has
    private Area _passArea;
    private Area _passScissor;
    private nint _passPipeline;
    private nint _passDepthStencil;
    private bool _hasPassViewport;
    private bool _hasVertexConstants;
    private bool _hasFragmentConstants;

    // Used again for each pass
    private MTLRenderPassDescriptor _passDescriptor;

    // The queries of a measured frame
    private TimestampQueryPool? _queries;
    private uint _query;
    private bool _hasStart;

    private enum RecordingState : byte
    {
        None,
        Recording,
        Ended,
        Submitted,
    }

    /// <summary>Gets a token that says when nothing can execute the current recording any more, until the next one begins.</summary>
    public RecordingToken CurrentRecording => _state != RecordingState.None ? _token : throw new GraphicsException("There is no recording.");

    private MTLCommandBufferProtocol Native => _token.Recording!.Native;

    public void Begin() => Begin(CommandBufferBeginFlags.None);

    public void Begin(CommandBufferBeginFlags flags) => Begin(default(MTLCommandBufferProtocol));

    /// <summary>Begins to add commands to a command buffer of the application. <see cref="End"/> gives it back.</summary>
    public void Begin(MTLCommandBufferProtocol external)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (_state == RecordingState.Recording)
        {
            throw new GraphicsException("The last recording is not ended.");
        }
        Reset();
        _token = Device.BeginRecording(external);
        _state = RecordingState.Recording;
    }

    /// <summary>Ends the recording. One in a command buffer of the application is then complete, and the others can be submitted.</summary>
    public void End()
    {
        ThrowIfNotRecording();
        EndPass();
        EndEncoder();
        Forget();
        if (_token.Recording!.IsExternal)
        {
            Device.EndRecording(_token.Recording);
            _state = RecordingState.Submitted;
        }
        else
        {
            _state = RecordingState.Ended;
        }
    }

    /// <summary>Forgets a recording that was not submitted. If it is in a command buffer of the application, the commands so far stay there.</summary>
    public void Reset()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ResetCore();
    }

    /// <summary>Submits the recording. This is once possible.</summary>
    internal RecordingToken Commit()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (_state != RecordingState.Ended)
        {
            throw new GraphicsException(_state == RecordingState.Submitted ? "The recording was already submitted. With Metal, this is possible once." : "There is no complete recording to submit.");
        }
        Device.EndRecording(_token.Recording!);
        _state = RecordingState.Submitted;
        return _token;
    }

    public TransientBufferRange WriteTransient<T>(ReadOnlySpan<T> values) where T : unmanaged
    {
        var bytes = MemoryMarshal.AsBytes(values);
        var range = AllocateTransient((uint)bytes.Length, out var data);
        bytes.CopyTo(data);
        return range;
    }

    /// <summary>Gets memory that only this recording reads.</summary>
    public TransientBufferRange AllocateTransient(uint size, out Span<byte> data)
    {
        ThrowIfNotRecording();
        ArgumentOutOfRangeException.ThrowIfZero(size);
        var recording = _token.Recording!;
        ref var chunks = ref recording.Chunks;
        var offset = (recording.UsedBytes + TransientAlignment - 1) & ~(TransientAlignment - 1);
        if (chunks.Count == 0 || offset > chunks[chunks.Count - 1].Size || size > chunks[chunks.Count - 1].Size - offset)
        {
            var next = Device.TakeChunk(size);
            chunks.Add(next);
            offset = 0;
            if (recording.KeepsResources)
            {
                recording.Keep(next.Buffer.Handle);
            }
        }
        ref var chunk = ref chunks.AsSpan()[^1];
        recording.UsedBytes = offset + size;
        data = new((byte*)chunk.Data + offset, checked((int)size));
        return new(chunk.Buffer, offset, size);
    }

    public void SetFramebuffer(Framebuffer framebuffer)
    {
        ThrowIfNotRecording();
        ObjectDisposedException.ThrowIf(framebuffer.IsDisposed, framebuffer);
        if (framebuffer != _framebuffer)
        {
            EndPass();
            (_framebuffer, _hasLostDepth, _clearDepth) = (framebuffer, false, null);
            _area = new(0, 0, framebuffer.Width, framebuffer.Height);
            SetFullViewports();
            SetFullScissorRects();
        }
        else
        {
            SetRenderArea(0, 0, framebuffer.Width, framebuffer.Height);
        }
    }

    public void SetRenderArea(uint x, uint y, uint width, uint height)
    {
        var area = new Area(x, y, x + width, y + height);
        if (area != _area)
        {
            if (_clearColor is not null)
            {
                EndPass(); // The clear is for the area before
            }
            _area = area;
        }
    }

    /// <summary>
    /// Clears the target at the beginning of its next pass. With a render area, pixels outside of it can be cleared too, which is not so with XenoAtom.Graphics. The
    /// renderer only does this with its working targets, where nobody reads these pixels.
    /// </summary>
    public void ClearColorTarget(uint index, RgbaFloat color)
    {
        ThrowIfNotRecording();
        if (index != 0)
        {
            throw new GraphicsException("Only the first target can be cleared.");
        }
        if (_render.Handle != 0)
        {
            EndEncoder();
        }
        _clearColor = color;
    }

    public void ClearDepthStencil(float depth)
    {
        ThrowIfNotRecording();
        if (_render.Handle != 0)
        {
            EndEncoder(); // Metal can only clear at the beginning of a pass. The GPU then stores and loads the colors.
        }
        (_clearDepth, _hasLostDepth) = (depth, false);
    }

    public void SetFullViewports() => SetViewport(0, new(0, 0, _framebuffer!.Width, _framebuffer.Height, 0, 1));

    public void SetViewport(uint index, in Viewport viewport)
    {
        if (viewport != _viewport)
        {
            (_viewport, _hasPassViewport) = (viewport, false);
        }
    }

    public void SetFullScissorRects() => _scissor = new(0, 0, _framebuffer!.Width, _framebuffer.Height);

    public void SetScissorRect(uint index, uint x, uint y, uint width, uint height) => _scissor = new(x, y, x + width, y + height);

    public void SetPipeline(Pipeline pipeline)
    {
        ThrowIfNotRecording();
        ObjectDisposedException.ThrowIf(pipeline.IsDisposed, pipeline);
        if (pipeline.IsComputePipeline)
        {
            _computePipeline = pipeline;
        }
        else
        {
            _pipeline = pipeline;
        }
    }

    public void SetGraphicsResources(uint slot, params ReadOnlySpan<BindableResource> resources) => _graphics.Set(slot, _pipeline!.Layouts[slot], resources);

    public void SetComputeResources(uint slot, params ReadOnlySpan<BindableResource> resources) => _compute.Set(slot, _computePipeline!.Layouts[slot], resources);

    public void PushConstant<T>(ShaderStages stages, in T value, uint offset = 0) where T : unmanaged
    {
        // Both stages have the same bytes, as in Vulkan.
        ref var place = ref Unsafe.As<byte, T>(ref _constants.AsSpan((int)offset, sizeof(T))[0]);
        Unsafe.WriteUnaligned(ref Unsafe.As<T, byte>(ref place), value);
        (_hasVertexConstants, _hasFragmentConstants) = (false, false);
    }

    public void Draw(uint vertexCount, uint instanceCount, uint firstVertex, uint firstInstance)
    {
        ThrowIfNotRecording();
        var pipeline = _pipeline ?? throw new GraphicsException("There is no pipeline.");
        BeginPass();
        var scissor = pipeline.HasScissor ? _scissor.Intersect(_passArea) : _passArea;
        if (scissor.IsEmpty)
        {
            return;
        }
        if (scissor != _passScissor)
        {
            _passScissor = scissor;
            _render.SetScissorRect(new() { x = scissor.Left, y = scissor.Top, width = scissor.Right - scissor.Left, height = scissor.Bottom - scissor.Top });
        }
        if (!_hasPassViewport)
        {
            _hasPassViewport = true;
            _render.SetViewport(new() { originX = _viewport.X, originY = _viewport.Y, width = _viewport.Width, height = _viewport.Height, znear = _viewport.MinDepth, zfar = _viewport.MaxDepth });
        }
        if (pipeline.Render.Handle != _passPipeline)
        {
            _passPipeline = pipeline.Render.Handle;
            Keep(_passPipeline);
            _render.SetRenderPipelineState(pipeline.Render);
            (_hasVertexConstants, _hasFragmentConstants) = (false, false); // Another one can need more of them
        }
        if (pipeline.DepthStencil.Handle != _passDepthStencil)
        {
            _passDepthStencil = pipeline.DepthStencil.Handle;
            _render.SetDepthStencilState(pipeline.DepthStencil);
        }
        fixed (byte* constants = _constants)
        {
            if (!_hasVertexConstants && pipeline.VertexConstants > 0)
            {
                _render.SetVertexBytesLengthAtIndex(constants, pipeline.VertexConstants, BindingTable.ConstantsIndex);
                _hasVertexConstants = true;
            }
            if (!_hasFragmentConstants && pipeline.FragmentConstants > 0)
            {
                _render.SetFragmentBytesLengthAtIndex(constants, pipeline.FragmentConstants, BindingTable.ConstantsIndex);
                _hasFragmentConstants = true;
            }
        }
        _graphics.Flush(_render, KeepingRecording);
        _render.DrawPrimitivesVertexStartVertexCountInstanceCountBaseInstance(MTLPrimitiveType.MTLPrimitiveTypeTriangleStrip, firstVertex, vertexCount, instanceCount, firstInstance);
    }

    public void Dispatch(uint x, uint y, uint z)
    {
        ThrowIfNotRecording();
        if (_computeEncoder.Handle == 0 || _clearColor is not null)
        {
            EndPass(); // A clear that waits for its pass comes before the dispatch
            EndEncoder();
            using var pool = new AutoreleasePool();
            if (_queries is null)
            {
                _computeEncoder = Native.ComputeCommandEncoder();
            }
            else
            {
                var descriptor = MTLComputePassDescriptor.ComputePassDescriptor();
                var samples = descriptor.SampleBufferAttachments().ObjectAtIndexedSubscript(0);
                samples.SetSampleBuffer(_queries.Native);
                samples.SetStartOfEncoderSampleIndex(TakeStart());
                samples.SetEndOfEncoderSampleIndex(_query + 1);
                _computeEncoder = Native.ComputeCommandEncoderWithDescriptor(descriptor);
            }
            _computeEncoder = new(KeepEncoder(_computeEncoder.Handle));
            _compute.Invalidate();
        }
        Keep(_computePipeline!.Compute.Handle);
        _computeEncoder.SetComputePipelineState(_computePipeline.Compute);
        _compute.Flush(_computeEncoder, KeepingRecording);
        _computeEncoder.DispatchThreadgroupsThreadsPerThreadgroup(new(x, y, z), _computePipeline.GroupSize);
    }

    public void CopyBuffer(DeviceBuffer source, uint sourceOffset, DeviceBuffer destination, uint destinationOffset, uint size)
    {
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        ObjectDisposedException.ThrowIf(destination.IsDisposed, destination);
        Keep(source.Native.Handle);
        Keep(destination.Native.Handle);
        BeginBlit().CopyFromBufferSourceOffsetToBufferDestinationOffsetSize(source.Native, sourceOffset, destination.Native, destinationOffset, size);
    }

    /// <summary>Copies all levels and layers.</summary>
    public void CopyTexture(Texture source, Texture destination)
    {
        for (var layer = 0u; layer < source.ArrayLayers; layer++)
        {
            for (var level = 0u; level < source.MipLevels; level++)
            {
                var (width, height, depth) = (Math.Max(1, source.Width >> (int)level), Math.Max(1, source.Height >> (int)level), Math.Max(1, source.Depth >> (int)level));
                CopyTexture(source, 0, 0, 0, level, layer, destination, 0, 0, 0, level, layer, width, height, depth, 1);
            }
        }
    }

    public void CopyTexture(
        Texture source, uint sourceX, uint sourceY, uint sourceZ, uint sourceLevel, uint sourceLayer,
        Texture destination, uint destinationX, uint destinationY, uint destinationZ, uint destinationLevel, uint destinationLayer,
        uint width, uint height, uint depth, uint layerCount)
    {
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        ObjectDisposedException.ThrowIf(destination.IsDisposed, destination);
        var blit = BeginBlit();
        var size = new MTLSize(width, height, depth);
        for (var i = 0u; i < layerCount; i++)
        {
            if (destination.Buffer.Handle != 0)
            {
                var (offset, pitch) = GetPlace(destination, destinationX, destinationY, destinationLevel, destinationLayer + i);
                Keep(source.Native.Handle);
                Keep(destination.Buffer.Handle);
                blit.CopyFromTextureSourceSliceSourceLevelSourceOriginSourceSizeToBufferDestinationOffsetDestinationBytesPerRowDestinationBytesPerImage(
                    source.Native, sourceLayer + i, sourceLevel, MTLOriginMake(sourceX, sourceY, sourceZ), size, destination.Buffer, offset, pitch, pitch * destination.Format.GetRowCount(height));
            }
            else if (source.Buffer.Handle != 0)
            {
                var (offset, pitch) = GetPlace(source, sourceX, sourceY, sourceLevel, sourceLayer + i);
                CopyToTexture(new(source.Buffer, (uint)offset, 0), pitch, destination, destinationX, destinationY, destinationZ, width, height, depth, destinationLevel, destinationLayer + i);
            }
            else
            {
                Keep(source.Native.Handle);
                Keep(destination.Native.Handle);
                blit.CopyFromTextureSourceSliceSourceLevelSourceOriginSourceSizeToTextureDestinationSliceDestinationLevelDestinationOrigin(
                    source.Native, sourceLayer + i, sourceLevel, MTLOriginMake(sourceX, sourceY, sourceZ), size,
                    destination.Native, destinationLayer + i, destinationLevel, MTLOriginMake(destinationX, destinationY, destinationZ));
            }
        }

        static (nuint Offset, uint RowPitch) GetPlace(Texture texture, uint x, uint y, uint level, uint layer)
        {
            var (offset, pitch) = texture.GetStagingLayout(level, layer);
            var blockSize = texture.Format.IsCompressed() ? 4u : 1;
            return ((nuint)offset + (nuint)(y / blockSize) * pitch + x / blockSize * texture.Format.GetSize(), pitch);
        }
    }

    /// <summary>Copies pixels from a buffer.</summary>
    internal void CopyToTexture(TransientBufferRange source, uint rowPitch, Texture destination, uint x, uint y, uint z, uint width, uint height, uint depth, uint level, uint layer)
    {
        ObjectDisposedException.ThrowIf(destination.IsDisposed, destination);
        Keep(source.Buffer.Handle);
        Keep(destination.Native.Handle);
        BeginBlit().CopyFromBufferSourceOffsetSourceBytesPerRowSourceBytesPerImageSourceSizeToTextureDestinationSliceDestinationLevelDestinationOrigin(
            source.Buffer, source.Offset, rowPitch, rowPitch * destination.Format.GetRowCount(height), new(width, height, depth), destination.Native, layer, level, MTLOriginMake(x, y, z));
    }

    /// <summary>Makes all pixels of all levels transparent.</summary>
    public void ClearTexture(Texture texture)
    {
        ThrowIfNotRecording();
        ObjectDisposedException.ThrowIf(texture.IsDisposed, texture);
        EndPass();
        EndEncoder();
        for (var layer = 0u; layer < texture.ArrayLayers; layer++)
        {
            for (var level = 0u; level < texture.MipLevels; level++)
            {
                BeginRenderEncoder(texture, level, layer, null, new(0, 0, 0, 0), default(RgbaFloat), null, hasDraws: false);
                EndEncoder();
            }
        }
    }

    /// <summary>Begins or ends a measured frame. As in <see cref="Gpu.GpuTimer"/>, an even query is a beginning, and the next one is its end.</summary>
    public void WriteTimestamp(TimestampQueryPool queries, uint query, GraphicsPipelineStage stage)
    {
        ThrowIfNotRecording();
        EndPass();
        EndEncoder();
        if ((query & 1) == 0)
        {
            (_queries, _query, _hasStart) = (queries, query, false);
            Keep(queries.Native.Handle);
        }
        else
        {
            if (_hasStart)
            {
                queries.SetWriter(query - 1, _token);
                queries.SetWriter(query, _token);
            }
            _queries = null;
        }
    }

    protected override void Destroy()
    {
        ResetCore();
        Release(_passDescriptor.Handle);
    }

    /// <summary>Keeps an object, which is not a resource of Metal, until the GPU has done the commands.</summary>
    public void KeepObject(nint handle)
    {
        ThrowIfNotRecording();
        _token.Recording!.Keep(handle);
    }

    private CommandRecording? KeepingRecording => _token.Recording!.KeepsResources ? _token.Recording : null;

    private void ResetCore()
    {
        if (_state == RecordingState.Recording)
        {
            EndEncoder(); // Metal wants this also for a command buffer that is never submitted
            Forget();
        }
        if (_state is RecordingState.Recording or RecordingState.Ended)
        {
            var recording = _token.Recording!;
            if (recording.IsExternal)
            {
                Device.EndRecording(recording);
            }
            else
            {
                Device.DiscardRecording(recording);
            }
        }
        (_state, _token) = (RecordingState.None, default);
    }

    // Lets go of everything that the recording has used.
    private void Forget()
    {
        (_framebuffer, _pipeline, _computePipeline, _queries) = (null, null, null, null);
        (_clearColor, _clearDepth, _hasLostDepth) = (null, null, false);
        _graphics.Clear();
        _compute.Clear();
        if (_passDescriptor.Handle != 0)
        {
            using var pool = new AutoreleasePool();
            _passDescriptor.ColorAttachments().ObjectAtIndexedSubscript(0).AsMTLRenderPassAttachmentDescriptor.SetTexture(default);
            _passDescriptor.DepthAttachment().AsMTLRenderPassAttachmentDescriptor.SetTexture(default);
            _passDescriptor.StencilAttachment().AsMTLRenderPassAttachmentDescriptor.SetTexture(default);
            _passDescriptor.SampleBufferAttachments().ObjectAtIndexedSubscript(0).SetSampleBuffer(default);
        }
    }

    // Opens the encoder for the next draw.
    private void BeginPass()
    {
        if (_render.Handle != 0 && _passArea == _area)
        {
            return;
        }
        EndEncoder();
        var framebuffer = _framebuffer ?? throw new GraphicsException("There is no framebuffer.");
        if (framebuffer.ColorTargets.Length != 1)
        {
            throw new GraphicsException("A pass needs exactly one color target.");
        }
        if (_hasLostDepth && _clearDepth is null)
        {
            throw new GraphicsException("The depth of a pass is not kept for the next one, which has to clear it.");
        }
        BeginRenderEncoder(framebuffer.ColorTargets[0].Target, 0, 0, framebuffer.DepthTarget?.Target, _area, _clearColor, _clearDepth, hasDraws: true);
        (_passArea, _clearColor, _clearDepth) = (_area, null, null);
        FieldHelper.Clear(ref _passScissor);
        (_passPipeline, _passDepthStencil, _hasPassViewport, _hasVertexConstants, _hasFragmentConstants) = (0, 0, false, false, false);
        _graphics.Invalidate();
    }

    private void BeginRenderEncoder(Texture color, uint level, uint layer, Texture? depth, Area area, RgbaFloat? clearColor, float? clearDepth, bool hasDraws)
    {
        ObjectDisposedException.ThrowIf(color.IsDisposed, color);
        using var pool = new AutoreleasePool();
        if (_passDescriptor.Handle == 0)
        {
            _passDescriptor = MTLRenderPassDescriptor.New();
        }
        var pass = _passDescriptor;
        var target = pass.ColorAttachments().ObjectAtIndexedSubscript(0);
        var attachment = target.AsMTLRenderPassAttachmentDescriptor;
        attachment.SetTexture(color.Native);
        attachment.SetLevel(level);
        attachment.SetSlice(layer);
        attachment.SetLoadAction(clearColor is null ? MTLLoadAction.MTLLoadActionLoad : MTLLoadAction.MTLLoadActionClear);
        attachment.SetStoreAction(MTLStoreAction.MTLStoreActionStore);
        if (clearColor is { } values)
        {
            target.SetClearColor(MTLClearColorMake(values.R, values.G, values.B, values.A));
        }
        Keep(color.Native.Handle);

        // The depth lives for one pass.
        var depthTarget = pass.DepthAttachment();
        var stencilAttachment = pass.StencilAttachment().AsMTLRenderPassAttachmentDescriptor;
        if (depth is null)
        {
            depthTarget.AsMTLRenderPassAttachmentDescriptor.SetTexture(default);
            stencilAttachment.SetTexture(default);
        }
        else
        {
            ObjectDisposedException.ThrowIf(depth.IsDisposed, depth);
            var depthAttachment = depthTarget.AsMTLRenderPassAttachmentDescriptor;
            depthAttachment.SetTexture(depth.Native);
            depthAttachment.SetLoadAction(MTLLoadAction.MTLLoadActionClear);
            depthAttachment.SetStoreAction(MTLStoreAction.MTLStoreActionDontCare);
            depthTarget.SetClearDepth(clearDepth ?? 0);
            var hasStencil = depth.Format == PixelFormat.D32_Float_S8_UInt;
            stencilAttachment.SetTexture(hasStencil ? depth.Native : default);
            if (hasStencil)
            {
                stencilAttachment.SetLoadAction(MTLLoadAction.MTLLoadActionDontCare);
                stencilAttachment.SetStoreAction(MTLStoreAction.MTLStoreActionDontCare);
            }
            Keep(depth.Native.Handle);
        }

        // The GPU then only loads and stores the tiles up to the end of the area. Zero stands for the size of the target.
        pass.SetRenderTargetWidth(area.Right);
        pass.SetRenderTargetHeight(area.Bottom);

        var samples = pass.SampleBufferAttachments().ObjectAtIndexedSubscript(0);
        samples.SetSampleBuffer(_queries?.Native ?? default);
        if (_queries is not null)
        {
            samples.SetStartOfVertexSampleIndex(TakeStart());
            samples.SetStartOfFragmentSampleIndex(MTLCounterDontSample);

            // Without a draw, the GPU never writes the times of the fragments.
            samples.SetEndOfVertexSampleIndex(hasDraws ? MTLCounterDontSample : _query + 1);
            samples.SetEndOfFragmentSampleIndex(hasDraws ? _query + 1 : MTLCounterDontSample);
        }
        _render = new(KeepEncoder(Native.RenderCommandEncoderWithDescriptor(pass).Handle));
    }

    // Only the first encoder of a measured frame writes the beginning. Each one writes the end over that of the last.
    private nuint TakeStart()
    {
        var index = _hasStart ? MTLCounterDontSample : _query;
        _hasStart = true;
        return index;
    }

    // Ends the pass, also one that only clears the color. That one has no depth, whose clear waits for the next draw.
    private void EndPass()
    {
        if (_clearColor is not null)
        {
            EndEncoder();
            BeginRenderEncoder(_framebuffer!.ColorTargets[0].Target, 0, 0, null, _area, _clearColor, null, hasDraws: false);
            _clearColor = null;
        }
        if (_render.Handle != 0)
        {
            EndEncoder();
        }
    }

    private MTLBlitCommandEncoderProtocol BeginBlit()
    {
        ThrowIfNotRecording();
        if (_blit.Handle == 0 || _clearColor is not null)
        {
            EndPass(); // A clear that waits for its pass comes before the copy
            EndEncoder();
            using var pool = new AutoreleasePool();
            if (_queries is null)
            {
                _blit = Native.BlitCommandEncoder();
            }
            else
            {
                var descriptor = MTLBlitPassDescriptor.BlitPassDescriptor();
                var samples = descriptor.SampleBufferAttachments().ObjectAtIndexedSubscript(0);
                samples.SetSampleBuffer(_queries.Native);
                samples.SetStartOfEncoderSampleIndex(TakeStart());
                samples.SetEndOfEncoderSampleIndex(_query + 1);
                _blit = Native.BlitCommandEncoderWithDescriptor(descriptor);
            }
            _blit = new(KeepEncoder(_blit.Handle));
        }
        return _blit;
    }

    // An encoder belongs to the pool of the thread, which is freed before the encoder is ended.
    private nint KeepEncoder(nint encoder) => encoder != 0 ? objc_retain(new(encoder)).Handle : throw Device.CreateMemoryException("for the commands of a pass");

    private void EndEncoder()
    {
        var encoder = _render.Handle + _computeEncoder.Handle + _blit.Handle; // The others are zero
        if (encoder != 0)
        {
            _hasLostDepth |= _render.Handle != 0 && _framebuffer?.DepthTarget is not null;
            new MTLCommandEncoderProtocol(encoder).EndEncoding();
            objc_release(new(encoder));
            (_render, _computeEncoder, _blit) = (default, default, default);
        }
    }

    private void Keep(nint handle) => KeepingRecording?.Keep(handle);

    private void ThrowIfNotRecording()
    {
        if (_state != RecordingState.Recording)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            throw new GraphicsException("No recording has begun.");
        }
    }

    private readonly record struct Area(uint Left, uint Top, uint Right, uint Bottom)
    {
        public bool IsEmpty => Left >= Right || Top >= Bottom;

        public Area Intersect(Area other) => new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
    }
}
