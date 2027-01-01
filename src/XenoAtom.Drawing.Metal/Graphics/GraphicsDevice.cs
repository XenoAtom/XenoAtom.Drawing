// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using Pomme;
using XenoAtom.Collections;
using static Pomme.Foundation;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal.Graphics;

/// <summary>A GPU, and what all of its devices share. It stays until the process ends, as the GPU does.</summary>
internal sealed class GraphicsAdapter
{
    // Apple silicon has one GPU, but an application can have several devices for it.
    private static readonly Dictionary<ulong, GraphicsAdapter> s_adapters = [];

    private readonly Dictionary<DepthStencilStateDescription, MTLDepthStencilStateProtocol> _depthStencilStates = [];

    private GraphicsAdapter(MTLDeviceProtocol native)
    {
        objc_retain(new(native.Handle));
        Native = native;
        Shaders = new(native);

        // Metal allows 128 textures. The GPU of a virtual Mac belongs to an older family with 96, so it has a smaller array.
        var maxTextures = native.SupportsFamily(MTLGPUFamily.MTLGPUFamilyApple6) ? 128u : 96u;
        var arrayTextures = Math.Min(Gpu.CompiledShaders.ArrayTextures, maxTextures - BindingTable.FirstArrayTexture);
        var maxSize = native.SupportsFamily(MTLGPUFamily.MTLGPUFamilyApple10) ? 32768u : 16384u;
        Limits = new()
        {
            MaxStructuredBufferRange = (uint)Math.Min(native.MaxBufferLength(), int.MaxValue & ~255),
            MaxTextureSize = maxSize,
            MaxRenderTargetSize = maxSize,

            // The atlas, a target that a shader reads, and the array: see ImageArray.
            MaxTexturesPerStage = arrayTextures + 2,
            MaxTexturesPerPipeline = arrayTextures + 2,
            MaxResourcesPerStage = uint.MaxValue,
        };
    }

    public MTLDeviceProtocol Native { get; }

    public ShaderLibraries Shaders { get; }

    public GraphicsLimits Limits { get; }

    /// <summary>The number of Apple in the lists of PCI, as Vulkan has it.</summary>
    public uint VendorId => 0x106B;

    public string DeviceName
    {
        get
        {
            using var pool = new AutoreleasePool();
            return Native.Name().ToString();
        }
    }

    /// <summary>Gets whether the renderer can use a device: a GPU of Apple silicon, or the one of a virtual Mac on it.</summary>
    public static bool IsSupported(MTLDeviceProtocol device) => device.SupportsFamily(MTLGPUFamily.MTLGPUFamilyApple5) && device.SupportsFamily(MTLGPUFamily.MTLGPUFamilyMac2);

    /// <summary>Gets the adapter of a device.</summary>
    public static GraphicsAdapter Get(MTLDeviceProtocol device)
    {
        var id = device.RegistryID();
        lock (s_adapters)
        {
            if (!s_adapters.TryGetValue(id, out var adapter))
            {
                s_adapters.Add(id, adapter = new(device));
            }
            return adapter;
        }
    }

    public GraphicsDevice CreateDevice() => CreateDevice(new());

    public GraphicsDevice CreateDevice(in GraphicsDeviceOptions options)
    {
        using var pool = new AutoreleasePool(); // Metal uses one for the description of the queue
        var queue = Native.NewCommandQueue();
        if (queue.Handle == 0)
        {
            throw new GraphicsException("There is no memory for a command queue.");
        }
        try
        {
            return new(this, queue, options);
        }
        finally
        {
            objc_release(new(queue.Handle));
        }
    }

    /// <summary>Gets the state for a depth test. It belongs to the adapter.</summary>
    public MTLDepthStencilStateProtocol GetDepthStencilState(DepthStencilStateDescription description)
    {
        lock (_depthStencilStates)
        {
            if (!_depthStencilStates.TryGetValue(description, out var state))
            {
                var native = MTLDepthStencilDescriptor.New();
                native.SetDepthCompareFunction(description.DepthTestEnabled ? (MTLCompareFunction)description.DepthComparison : MTLCompareFunction.MTLCompareFunctionAlways);
                native.SetDepthWriteEnabled(description.DepthTestEnabled && description.DepthWriteEnabled);
                state = Native.NewDepthStencilStateWithDescriptor(native);
                objc_release(new(native.Handle));
                if (state.Handle == 0)
                {
                    throw new GraphicsException("There is no memory for the state of the depth.");
                }
                _depthStencilStates.Add(description, state);
            }
            return state;
        }
    }
}

/// <summary>Creates objects, and submits commands to one queue. Several threads can use it.</summary>
internal sealed unsafe class GraphicsDevice : IDisposable
{
    // A chunk of transient memory that nobody has needed for so many recordings is freed.
    private const long MaxIdleRecordings = 240;

    private const uint MinChunkSize = 256 * 1024;

    // The limits of all GPUs of Apple for the depth and for the layers of a texture
    private const uint MaxVolumeSize = 2048;
    private const uint MaxLayers = 2048;

    // Guards the recordings, their state, and the chunks. No call under it waits for the GPU.
    private readonly Lock _lock = new();
    private readonly Action<GraphicsObject>? _onResourceCreated;
    private UnsafeList<CommandRecording> _pending = new();
    private UnsafeList<CommandRecording> _freeRecordings = new();
    private UnsafeList<TransientChunk> _freeChunks = new();
    private readonly CommandBuffer _uploads;
    private long _recordingCount;
    private long _usedBytes;
    private int _allocationCount;
    private int _failureCount;
    private bool _needsDepthMemory;
    private bool _isDisposed;

    // A test sets it by its name.
    private bool _isLost;

    /// <summary>Creates a device for a queue, and retains it.</summary>
    public GraphicsDevice(GraphicsAdapter adapter, MTLCommandQueueProtocol queue, in GraphicsDeviceOptions options)
    {
        Adapter = adapter;
        Queue = queue;
        Features = options.OptionalFeatures;
        LinearSampler = new(this);
        _uploads = new(this);
        objc_retain(new(queue.Handle));
        _onResourceCreated = options.OnResourceCreated;
    }

    public GraphicsAdapter Adapter { get; }

    public MTLDeviceProtocol Native => Adapter.Native;

    public MTLCommandQueueProtocol Queue { get; }

    public GraphicsFeatures Features { get; }

    public Sampler LinearSampler { get; }

    /// <summary>Gets whether -1 is the top of the clip space, as in Vulkan. The generated code of the vertex shaders turns it, so this is so for the renderer.</summary>
    public bool IsClipSpaceYInverted => true;

    /// <summary>Gets how many command buffers the GPU could not complete. What they should have written has any content.</summary>
    public int FailureCount => Volatile.Read(ref _failureCount);

    /// <summary>Gets whether a pass had too many shapes for a depth without memory. From then on, each depth has some.</summary>
    public bool NeedsDepthMemory => Volatile.Read(ref _needsDepthMemory);

    public bool GetPixelFormatSupport(PixelFormat format, TextureKind kind, TextureUsage usage)
        => !format.IsCompressed() || (usage & ~(TextureUsage.Sampled | TextureUsage.MutableFormat)) == 0 && Native.SupportsBCTextureCompression();

    /// <summary>Gets the memory of all textures and buffers that are not disposed. The GPU can still need some that are.</summary>
    public GraphicsMemoryStatistics GetMemoryStatistics() => new(Volatile.Read(ref _allocationCount), (ulong)Volatile.Read(ref _usedBytes), Native.CurrentAllocatedSize());

    /// <summary>Creates a texture. A color target is cleared to zero, and the others have any content, as with XenoAtom.Graphics.</summary>
    /// <exception cref="GraphicsException">The description is not valid, or there is no memory.</exception>
    public Texture CreateTexture(in TextureDescription description)
    {
        ThrowIfUnusable();
        Check(description);
        var texture = Register(new Texture(this, description));
        if ((description.Usage & (TextureUsage.RenderTarget | TextureUsage.Staging)) == TextureUsage.RenderTarget)
        {
            try
            {
                lock (_uploads)
                {
                    BeginUpload().ClearTexture(texture);
                    EndUpload();
                }
            }
            catch
            {
                texture.Dispose();
                throw;
            }
        }
        return texture;
    }

    public TextureView CreateTextureView(in TextureViewDescription description)
    {
        ThrowIfUnusable();
        return Register(new TextureView(this, description));
    }

    public DeviceBuffer CreateBuffer(in BufferDescription description)
    {
        ThrowIfUnusable();
        return Register(new DeviceBuffer(this, description));
    }

    public Framebuffer CreateFramebuffer(in FramebufferDescription description)
    {
        ThrowIfUnusable();
        return Register(new Framebuffer(this, description));
    }

    public Shader CreateShader(in ShaderDescription description)
    {
        ThrowIfUnusable();
        return Register(new Shader(this, description));
    }

    public ResourceLayout CreateResourceLayout(in ResourceLayoutDescription description)
    {
        ThrowIfUnusable();
        return Register(new ResourceLayout(this, description));
    }

    public Pipeline CreateGraphicsPipeline(in GraphicsPipelineDescription description)
    {
        ThrowIfUnusable();
        return Register(new Pipeline(this, description));
    }

    public Pipeline CreateComputePipeline(in ComputePipelineDescription description)
    {
        ThrowIfUnusable();
        return Register(new Pipeline(this, description));
    }

    public TimestampQueryPool CreateTimestampQueryPool(uint count)
    {
        ThrowIfUnusable();
        return Register(new TimestampQueryPool(this, count));
    }

    public CommandBuffer CreateCommandBuffer()
    {
        ThrowIfUnusable();
        return Register(new CommandBuffer(this));
    }

    /// <summary>Gives a recording to the GPU, after all others.</summary>
    public SubmissionToken Submit(CommandBuffer commands)
    {
        ThrowIfUnusable();
        return new(commands.Commit());
    }

    /// <summary>Copies values into a buffer at once. No pending commands may use these bytes.</summary>
    public void UpdateBuffer<T>(DeviceBuffer buffer, uint offset, ReadOnlySpan<T> values) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(buffer.IsDisposed, buffer);
        var bytes = MemoryMarshal.AsBytes(values);
        bytes.CopyTo(new Span<byte>(buffer.Data, checked((int)buffer.SizeInBytes))[(int)offset..]);
    }

    public void UpdateTexture<T>(Texture texture, T[] values, uint x, uint y, uint z, uint width, uint height, uint depth, uint level, uint layer) where T : unmanaged
        => UpdateTexture<T>(texture, values.AsSpan(), x, y, z, width, height, depth, level, layer);

    /// <summary>Changes pixels of a texture for all commands that are submitted later.</summary>
    public void UpdateTexture<T>(Texture texture, ReadOnlySpan<T> values, uint x, uint y, uint z, uint width, uint height, uint depth, uint level, uint layer) where T : unmanaged
    {
        ThrowIfUnusable();
        var bytes = MemoryMarshal.AsBytes(values);
        var pitch = texture.Format.GetRowPitch(width);
        var length = pitch * texture.Format.GetRowCount(height) * depth;
        ArgumentOutOfRangeException.ThrowIfLessThan((uint)bytes.Length, length, nameof(values));
        lock (_uploads)
        {
            var commands = BeginUpload();
            commands.CopyToTexture(commands.WriteTransient(bytes[..(int)length]), pitch, texture, x, y, z, width, height, depth, level, layer);
            EndUpload();
        }
    }

    /// <summary>Gets the pixels of a staging texture, after the wait for the commands that write them.</summary>
    public MappedResource Map(Texture texture, MapMode mode) => Map(texture, mode, 0);

    /// <summary>Gets the pixels of a level of a staging texture.</summary>
    public MappedResource Map(Texture texture, MapMode mode, uint subresource)
    {
        ThrowIfUnusable();
        ObjectDisposedException.ThrowIf(texture.IsDisposed, texture);
        var (level, layer) = (subresource % texture.MipLevels, subresource / texture.MipLevels);
        var (offset, pitch) = texture.GetStagingLayout(level, layer);
        return new((nint)((byte*)texture.Buffer.Contents() + offset), pitch * texture.Format.GetRowCount(Math.Max(1, texture.Height >> (int)level)), pitch);
    }

    public MappedResourceView<T> Map<T>(Texture texture, MapMode mode) where T : unmanaged => new(Map(texture, mode));

    /// <summary>Does nothing: the CPU can always read a shared buffer.</summary>
    public void Unmap(Texture texture)
    {
    }

    /// <summary>Waits for all that was submitted.</summary>
    public void WaitForIdle()
    {
        ThrowIfUnusable();
        WaitForSubmitted();
        ThrowIfUnusable();
    }

    /// <summary>Finds the recordings that the GPU has finished. The next recording does it too.</summary>
    public void Refresh()
    {
        using var pool = new AutoreleasePool();
        lock (_lock)
        {
            Collect();
        }
    }

    /// <summary>Frees the transient memory that no recording uses.</summary>
    public void Trim()
    {
        using var pool = new AutoreleasePool();
        lock (_lock)
        {
            Collect();
            FreeChunks(long.MaxValue);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }
        using var pool = new AutoreleasePool();
        WaitForSubmitted();
        lock (_lock)
        {
            _isDisposed = true;
            Collect();
            foreach (var recording in _pending)
            {
                Release(recording);
            }
            _pending.Clear();
            FreeChunks(long.MaxValue);
            foreach (var recording in _freeRecordings)
            {
                recording.Free();
            }
            _freeRecordings.Clear();
        }
        _uploads.Dispose();
        LinearSampler.Dispose();
        objc_release(new(Queue.Handle));
    }

    /// <summary>Throws if the device is disposed or lost.</summary>
    public void ThrowIfUnusable()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (Volatile.Read(ref _isLost))
        {
            throw new GraphicsDeviceLostException();
        }
    }

    internal static string GetMessage(NSError error) => error.Handle == 0 ? "Metal does not say why." : error.LocalizedDescription().ToString();

    internal GraphicsException CreateMemoryException(string purpose) => new($"There is no memory {purpose}.");

    internal GraphicsException CreateException(string message, NSError error) => new($"{message}: {GetMessage(error)}");

    /// <summary>Counts an allocation, or one that ends if the number is negative.</summary>
    internal void AddMemory(long bytes)
    {
        ChangeMemory(bytes);
        Interlocked.Increment(ref _allocationCount);
    }

    internal void RemoveMemory(long bytes)
    {
        ChangeMemory(-bytes);
        Interlocked.Decrement(ref _allocationCount);
    }

    /// <summary>Changes the memory of a texture that is already counted.</summary>
    internal void ChangeMemory(long bytes) => Interlocked.Add(ref _usedBytes, bytes);

    /// <summary>Begins a recording in a new command buffer, or in one of the application.</summary>
    internal RecordingToken BeginRecording(MTLCommandBufferProtocol external = default)
    {
        ThrowIfUnusable();
        using var pool = new AutoreleasePool();
        var native = external.Handle != 0 ? external : Queue.CommandBuffer();
        if (native.Handle == 0)
        {
            throw CreateMemoryException("for a command buffer");
        }
        objc_retain(new(native.Handle));
        lock (_lock)
        {
            Collect();
            _recordingCount++;
            FreeChunks(_recordingCount - MaxIdleRecordings);
            var recording = _freeRecordings.Count > 0 ? _freeRecordings.Pop() : new CommandRecording(this);
            recording.Begin(native, external.Handle != 0);
            return new(recording, recording.Generation);
        }
    }

    /// <summary>Submits a recording, or lets the application do so.</summary>
    internal void EndRecording(CommandRecording recording)
    {
        lock (_lock)
        {
            recording.Submit();
            _pending.Add(recording);
        }
    }

    /// <summary>Forgets a recording that was not submitted.</summary>
    internal void DiscardRecording(CommandRecording recording)
    {
        lock (_lock)
        {
            Release(recording);
        }
    }

    internal bool IsReleased(CommandRecording recording, long generation)
    {
        if (Volatile.Read(ref recording.Generation) != generation)
        {
            return true;
        }
        using var pool = new AutoreleasePool();
        lock (_lock)
        {
            if (recording.Generation == generation && recording.IsCompleted())
            {
                _pending.RemoveAt(_pending.AsSpan().IndexOf(recording));
                Release(recording);
            }
            return recording.Generation != generation;
        }
    }

    /// <summary>Waits for a submitted recording.</summary>
    internal void Wait(CommandRecording recording, long generation)
    {
        using var pool = new AutoreleasePool();
        nint native = 0;
        lock (_lock)
        {
            if (recording.Generation == generation)
            {
                native = objc_retain(new(recording.Native.Handle)).Handle;
            }
        }
        if (native != 0)
        {
            new MTLCommandBufferProtocol(native).WaitUntilCompleted();
            objc_release(new(native));
            IsReleased(recording, generation);
        }
        ThrowIfUnusable();
        if (recording.FailedGeneration == generation)
        {
            throw new GraphicsException($"The GPU could not complete the commands: {recording.Failure}");
        }
    }

    internal void OnFailed(MTLCommandBufferError error)
    {
        Interlocked.Increment(ref _failureCount);
        if (error is MTLCommandBufferError.MTLCommandBufferErrorAccessRevoked or MTLCommandBufferError.MTLCommandBufferErrorDeviceRemoved)
        {
            Volatile.Write(ref _isLost, true);
        }
        else if (error == MTLCommandBufferError.MTLCommandBufferErrorMemoryless)
        {
            Volatile.Write(ref _needsDepthMemory, true);
        }
    }

    /// <summary>Gets memory for a recording, which gives it back when it is completed.</summary>
    internal TransientChunk TakeChunk(uint size)
    {
        lock (_lock)
        {
            var best = -1;
            for (var i = 0; i < _freeChunks.Count; i++)
            {
                if (_freeChunks[i].Size >= size && (best < 0 || _freeChunks[i].Size < _freeChunks[best].Size))
                {
                    best = i;
                }
            }
            if (best >= 0)
            {
                return _freeChunks.RemoveAtAndGet(best);
            }
        }
        size = size <= MinChunkSize ? MinChunkSize : size > 1 << 30 ? size : System.Numerics.BitOperations.RoundUpToPowerOf2(size);
        var buffer = Native.NewBufferWithLengthOptions(size, MTLResourceOptions.MTLResourceStorageModeShared | MTLResourceOptions.MTLResourceHazardTrackingModeUntracked);
        if (buffer.Handle == 0)
        {
            throw CreateMemoryException($"for {size} bytes of a frame");
        }
        AddMemory(size);
        return new(buffer, (nint)buffer.Contents(), size);
    }

    // The callers below have the lock.

    private void Collect()
    {
        var count = 0;
        var pending = _pending.AsSpan();
        foreach (var recording in pending)
        {
            if (recording.IsCompleted())
            {
                Release(recording);
            }
            else
            {
                pending[count++] = recording;
            }
        }
        pending[count..].Clear();
        _pending.UnsafeSetCount(count);
    }

    private void Release(CommandRecording recording)
    {
        foreach (ref var chunk in recording.Chunks.AsSpan())
        {
            chunk.LastUse = _recordingCount;
            _freeChunks.Add(chunk);
        }
        recording.Release();
        _freeRecordings.Add(recording);
    }

    private void FreeChunks(long before)
    {
        for (var i = _freeChunks.Count - 1; i >= 0; i--)
        {
            if (_freeChunks[i].LastUse < before)
            {
                var chunk = _freeChunks.RemoveAtAndGet(i);
                objc_release(new(chunk.Buffer.Handle));
                RemoveMemory(chunk.Size);
            }
        }
    }

    private void WaitForSubmitted()
    {
        for (; ; )
        {
            nint native = 0;
            lock (_lock)
            {
                Collect();
                foreach (var recording in _pending)
                {
                    if (!recording.IsExternal)
                    {
                        native = recording.Native.Handle;
                    }
                }
                if (native != 0)
                {
                    objc_retain(new(native)); // Another thread can release the recording
                }
            }
            if (native == 0)
            {
                return;
            }
            new MTLCommandBufferProtocol(native).WaitUntilCompleted();
            objc_release(new(native));
        }
    }

    // Metal does not return an error for a wrong description, but ends the process.
    private void Check(in TextureDescription description)
    {
        var (width, height, depth) = (description.Width, description.Height, description.Depth);
        var maxSize = description.Kind == TextureKind.Texture3D ? MaxVolumeSize : Adapter.Limits.MaxTextureSize;
        if (width == 0 || height == 0 || depth == 0 || width > maxSize || height > maxSize || depth > maxSize)
        {
            throw new GraphicsException($"A texture cannot have the size {width} × {height} × {depth}.");
        }
        if (description.MipLevels == 0 || description.MipLevels > BitOperations.Log2(Math.Max(depth, Math.Max(width, height))) + 1)
        {
            throw new GraphicsException($"A texture with {width} × {height} × {depth} pixels cannot have {description.MipLevels} levels.");
        }
        if (description.ArrayLayers is 0 or > MaxLayers)
        {
            throw new GraphicsException($"A texture cannot have {description.ArrayLayers} layers.");
        }
    }

    // The caller has the lock of the commands. An earlier upload can have failed halfway.
    private CommandBuffer BeginUpload()
    {
        _uploads.Reset();
        _uploads.Begin(CommandBufferBeginFlags.OneTime);
        return _uploads;
    }

    private void EndUpload()
    {
        _uploads.End();
        _uploads.Commit();
    }

    private T Register<T>(T item) where T : GraphicsObject
    {
        try
        {
            _onResourceCreated?.Invoke(item);
            return item;
        }
        catch
        {
            item.Dispose();
            throw;
        }
    }
}

/// <summary>Memory for what recordings read once.</summary>
internal struct TransientChunk(MTLBufferProtocol buffer, nint data, uint size)
{
    public readonly MTLBufferProtocol Buffer = buffer;
    public readonly nint Data = data;
    public readonly uint Size = size;

    /// <summary>How many recordings there were when it was given back.</summary>
    public long LastUse;
}

/// <summary>Says when nothing can execute a recording any more.</summary>
internal readonly record struct RecordingToken(CommandRecording? Recording, long Generation)
{
    public bool IsReleased => Recording is null || Recording.Device.IsReleased(Recording, Generation);
}

/// <summary>Says when the GPU has completed what was submitted.</summary>
internal readonly record struct SubmissionToken(RecordingToken Recording)
{
    public bool IsCompleted => Recording.IsReleased;

    public void Wait() => Recording.Recording?.Device.Wait(Recording.Recording, Recording.Generation);
}

/// <summary>A command buffer of Metal, and the memory that it needs. The device uses the object again for later ones, with another generation.</summary>
internal sealed unsafe class CommandRecording(GraphicsDevice device)
{
    // The runtime of Objective-C clears a weak reference at its address.
    private ObjCObject* _weak;
    private bool _isSubmitted;
    private UnsafeList<nint> _kept = new();

    public GraphicsDevice Device { get; } = device;

    /// <summary>Changes when the recording is released.</summary>
    public long Generation;

    /// <summary>The command buffer. It is null for one of the application that has all commands: only the application decides how long that lives.</summary>
    public MTLCommandBufferProtocol Native { get; private set; }

    /// <summary>Gets whether the command buffer belongs to the application.</summary>
    public bool IsExternal { get; private set; }

    /// <summary>Gets whether <see cref="Keep"/> is needed, because the command buffer does not keep its resources.</summary>
    public bool KeepsResources { get; private set; }

    /// <summary>The generation of the last recording that has failed.</summary>
    public long FailedGeneration { get; private set; } = -1;

    public string? Failure { get; private set; }

    public UnsafeList<TransientChunk> Chunks = new();

    /// <summary>How many bytes of the last chunk are used.</summary>
    public uint UsedBytes;

    /// <summary>Begins with a command buffer that is already retained.</summary>
    public void Begin(MTLCommandBufferProtocol native, bool isExternal)
    {
        (Native, IsExternal, _isSubmitted) = (native, isExternal, false);
        KeepsResources = isExternal && !native.RetainedReferences();
        UsedBytes = 0;
    }

    /// <summary>Keeps a resource as long as the command buffer needs it.</summary>
    public void Keep(nint handle)
    {
        if (handle != 0 && !_kept.AsSpan().Contains(handle))
        {
            _kept.Add(objc_retain(new(handle)).Handle);
        }
    }

    public void Submit()
    {
        _isSubmitted = true;
        if (!IsExternal)
        {
            Native.Commit();
            return;
        }

        // The command buffer gets what it still needs, and the runtime of Objective-C releases that after the command buffer itself, whether it was submitted or not.
        // Nothing here could do this in time: a weak reference is already empty when Metal begins to destroy the command buffer, on a thread of its own.
        foreach (var handle in _kept)
        {
            objc_setAssociatedObject(new(Native.Handle), (void*)handle, new(handle), objc_AssociationPolicy.OBJC_ASSOCIATION_RETAIN);
        }
        ReleaseKept();

        // If the application never submits it, nobody would see that it is gone while this object keeps it.
        if (_weak is null)
        {
            _weak = (ObjCObject*)NativeMemory.AllocZeroed((nuint)sizeof(ObjCObject));
        }
        objc_storeWeak(_weak, new(Native.Handle));
        objc_release(new(Native.Handle));
        Native = default;
    }

    /// <summary>Gets whether the GPU has done all commands, or will never do them.</summary>
    public bool IsCompleted()
    {
        if (!_isSubmitted)
        {
            return false;
        }
        if (!IsExternal)
        {
            return Check(Native);
        }
        var native = objc_loadWeakRetained(_weak);
        var isCompleted = native.Handle == 0 || Check(new(native.Handle));
        objc_release(native);
        return isCompleted;
    }

    public void Release()
    {
        if (Native.Handle != 0)
        {
            objc_release(new(Native.Handle));
            Native = default;
        }
        if (_weak is not null)
        {
            objc_storeWeak(_weak, default);
        }
        ReleaseKept();
        Chunks.Clear();
        _isSubmitted = false;
        Volatile.Write(ref Generation, Generation + 1);
    }

    /// <summary>Frees the memory of an object that is not used any more.</summary>
    public void Free()
    {
        NativeMemory.Free(_weak);
        _weak = null;
    }

    private void ReleaseKept()
    {
        foreach (var handle in _kept)
        {
            objc_release(new(handle));
        }
        _kept.Clear();
    }

    private bool Check(MTLCommandBufferProtocol native)
    {
        var status = native.Status();
        if (status == MTLCommandBufferStatus.MTLCommandBufferStatusError)
        {
            using var pool = new AutoreleasePool();
            var error = native.Error();
            (FailedGeneration, Failure) = (Generation, GraphicsDevice.GetMessage(error));
            Device.OnFailed(error.Handle == 0 ? MTLCommandBufferError.MTLCommandBufferErrorInternal : (MTLCommandBufferError)error.Code());
            return true;
        }
        return status == MTLCommandBufferStatus.MTLCommandBufferStatusCompleted;
    }
}
