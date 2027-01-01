// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using Pomme;
using static Pomme.Foundation;
using static Pomme.Metal;
using static Pomme.Metal.MTLResourceOptions;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal.Graphics;

/// <summary>An object of a device. Metal keeps what a command buffer uses, so it can be disposed at any time.</summary>
internal abstract class GraphicsObject(GraphicsDevice device) : IDisposable
{
    private int _isDisposed;

    public GraphicsDevice Device { get; } = device;

    public string? Name { get; set; }

    public bool IsDisposed => Volatile.Read(ref _isDisposed) != 0;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
        {
            Destroy();
        }
    }

    protected abstract void Destroy();

    protected static void Release(nint handle)
    {
        if (handle != 0)
        {
            using var pool = new AutoreleasePool(); // The end of a texture or a buffer leaves its device there
            objc_release(new(handle));
        }
    }
}

internal sealed unsafe class Texture : GraphicsObject
{
    /// <summary>How many shapes a pass can have with a depth without memory.</summary>
    /// <remarks>
    /// The GPU first collects all shapes of a pass. Without a place for more of them, it draws those it has, and stores the depth for the others. If the depth has no
    /// memory, the whole command buffer fails. An Apple M4 with 16 GB has place for 4 million shapes, but not for 5.6 million. Their size does not matter.
    /// </remarks>
    public const int MaxShapesWithoutDepthMemory = 250_000;

    // How many frames keep the memory of a depth that they do not need
    private const int MaxIdleDepthFrames = 60;

    private readonly NativeReference? _reference;
    private MTLTextureProtocol _native;
    private MTLTextureProtocol _depthWithMemory;
    private int _idleDepthFrames;
    private bool _usesDepthMemory;
    private long _bytes;
    private TextureDescription _description;

    /// <summary>Creates a texture, or with <see cref="TextureUsage.Staging"/> a buffer with its pixels.</summary>
    public Texture(GraphicsDevice device, in TextureDescription description) : base(device)
    {
        _description = description;
        if ((description.Usage & TextureUsage.Staging) != 0)
        {
            var length = GetStagingLayout(description.MipLevels, 0).Offset * description.ArrayLayers;
            Buffer = device.Native.NewBufferWithLengthOptions((nuint)length, MTLResourceStorageModeShared);
            if (Buffer.Handle == 0)
            {
                throw device.CreateMemoryException($"for {length} bytes of a texture");
            }
            _bytes = (long)Buffer.AsMTLResourceProtocol.AllocatedSize();
        }
        else
        {
            // No pass loads or stores a depth (see CommandBuffer.BeginRenderEncoder): the memory of the tiles is enough, except for very many shapes.
            _native = Create(device, description, description.Usage == TextureUsage.DepthStencil ? MTLStorageMode.MTLStorageModeMemoryless : MTLStorageMode.MTLStorageModePrivate);
            _bytes = (long)Native.AsMTLResourceProtocol.AllocatedSize();
        }
        device.AddMemory(_bytes);
    }

    /// <summary>Creates an object that can show textures of the application. Until <see cref="Show"/>, it has none.</summary>
    public Texture(GraphicsDevice device) : base(device) => IsExternal = true;

    /// <summary>Creates an object for a texture of the application, which belongs to no device and needs no disposal.</summary>
    public Texture(MTLTextureProtocol texture, in TextureDescription description) : base(null!)
    {
        (IsExternal, _native, _description) = (true, texture, description);
        _reference = new(texture.Handle);
    }

    /// <summary>The texture, or null for a staging texture.</summary>
    public MTLTextureProtocol Native => _usesDepthMemory ? _depthWithMemory : _native;

    /// <summary>The pixels of a staging texture.</summary>
    public MTLBufferProtocol Buffer { get; }

    /// <summary>Gets whether the texture belongs to the application.</summary>
    public bool IsExternal { get; }

    public ref readonly TextureDescription Description => ref _description;

    public uint Width => _description.Width;

    public uint Height => _description.Height;

    public uint Depth => _description.Depth;

    public uint MipLevels => _description.MipLevels;

    public uint ArrayLayers => _description.ArrayLayers;

    public PixelFormat Format => _description.Format;

    public TextureUsage Usage => _description.Usage;

    public TextureKind Kind => _description.Kind;

    public TextureSampleCount SampleCount => _description.SampleCount;

    /// <summary>Changes to another texture of the application, or to none. This allocates nothing.</summary>
    public void Show(MTLTextureProtocol texture, in TextureDescription description)
    {
        if (texture.Handle != 0)
        {
            objc_retain(new(texture.Handle));
        }
        Release(_native.Handle);
        (_native, _description) = (texture, description);
    }

    /// <summary>Gets whether a depth has memory, also if the last frame did not need it.</summary>
    public bool HasDepthMemory => _depthWithMemory.Handle != 0;

    /// <summary>Prepares a depth for a frame. With very many shapes, it needs memory.</summary>
    /// <exception cref="GraphicsException">There is no memory.</exception>
    public void PrepareDepth(int shapeCount)
    {
        _usesDepthMemory = false;
        if (shapeCount > MaxShapesWithoutDepthMemory || Device.Failures.NeedsDepthMemory)
        {
            if (_depthWithMemory.Handle == 0)
            {
                _depthWithMemory = Create(Device, _description, MTLStorageMode.MTLStorageModePrivate);
                ChangeBytes((long)_depthWithMemory.AsMTLResourceProtocol.AllocatedSize());
            }
            (_usesDepthMemory, _idleDepthFrames) = (true, 0);
        }
        else if (_depthWithMemory.Handle != 0 && ++_idleDepthFrames > MaxIdleDepthFrames)
        {
            ChangeBytes(-(long)_depthWithMemory.AsMTLResourceProtocol.AllocatedSize());
            Release(_depthWithMemory.Handle); // The command buffers keep it as long as they need it
            _depthWithMemory = default;
        }

        void ChangeBytes(long change)
        {
            _bytes += change;
            Device.ChangeMemory(change);
        }
    }

    /// <summary>Gets where a level of a layer is in a staging texture.</summary>
    public (ulong Offset, uint RowPitch) GetStagingLayout(uint level, uint layer)
    {
        var offset = 0ul;
        for (var i = 0u; i < MipLevels && (layer > 0 || i < level); i++)
        {
            offset += (ulong)Format.GetRowPitch(Math.Max(1, Width >> (int)i)) * Format.GetRowCount(Math.Max(1, Height >> (int)i)) * Math.Max(1, Depth >> (int)i);
        }
        return (layer > 0 ? offset * layer + GetStagingLayout(level, 0).Offset : offset, Format.GetRowPitch(Math.Max(1, Width >> (int)level)));
    }

    protected override void Destroy()
    {
        if (_reference is not null)
        {
            _reference.Dispose();
            return;
        }
        Release(_native.Handle);
        Release(_depthWithMemory.Handle);
        Release(Buffer.Handle);
        Device.RemoveMemory(_bytes);
    }

    private static MTLTextureProtocol Create(GraphicsDevice device, in TextureDescription description, MTLStorageMode storage)
    {
        using var pool = new AutoreleasePool();
        var native = MTLTextureDescriptor.New();
        try
        {
            native.SetPixelFormat(description.Format.ToMetal(description.Usage));
            native.SetWidth(description.Width);
            native.SetHeight(description.Height);
            native.SetDepth(description.Depth);
            native.SetMipmapLevelCount(description.MipLevels);
            var isCube = (description.Usage & TextureUsage.Cubemap) != 0;
            var isMultisampled = description.SampleCount != TextureSampleCount.Count1;
            native.SetTextureType(isCube ? MTLTextureType.MTLTextureTypeCube
                : description.Kind == TextureKind.Texture3D ? MTLTextureType.MTLTextureType3D
                : isMultisampled ? MTLTextureType.MTLTextureType2DMultisample
                : description.ArrayLayers > 1 ? MTLTextureType.MTLTextureType2DArray : MTLTextureType.MTLTextureType2D);
            native.SetArrayLength(isCube ? 1 : description.ArrayLayers);
            native.SetSampleCount(isMultisampled ? 4u : 1u);
            native.SetStorageMode(storage);

            var usage = MTLTextureUsage.MTLTextureUsageUnknown;
            if ((description.Usage & TextureUsage.Sampled) != 0)
            {
                usage |= MTLTextureUsage.MTLTextureUsageShaderRead;
            }
            if ((description.Usage & TextureUsage.Storage) != 0)
            {
                // A pass clears it: see CommandBuffer.ClearTexture
                usage |= MTLTextureUsage.MTLTextureUsageShaderWrite | MTLTextureUsage.MTLTextureUsageRenderTarget;
            }
            if ((description.Usage & (TextureUsage.RenderTarget | TextureUsage.DepthStencil)) != 0)
            {
                usage |= MTLTextureUsage.MTLTextureUsageRenderTarget;
            }
            native.SetUsage(usage);
            if (description.Format.NeedsOpaqueSwizzle())
            {
                native.SetSwizzle(TextureView.GetSwizzle(TextureSwizzle.Opaque, description.Format));
            }

            var texture = device.Native.NewTextureWithDescriptor(native);
            return texture.Handle != 0 ? texture : throw device.CreateMemoryException($"for a texture of {description.Width} × {description.Height} pixels, {description.Format}");
        }
        finally
        {
            Release(native.Handle);
        }
    }
}

internal sealed class TextureView : GraphicsObject
{
    private readonly MTLTextureProtocol _own;

    /// <summary>Creates a view of all that a texture shows, also when it shows another one later. It has nothing to dispose.</summary>
    /// <param name="target">A texture of the application.</param>
    /// <param name="format">The format of all textures that it shows.</param>
    public TextureView(Texture target, PixelFormat format) : base(target.Device) => (Target, Format, MipLevels, ArrayLayers) = (target, format, 1, 1);

    public TextureView(GraphicsDevice device, in TextureViewDescription description) : base(device)
    {
        ObjectDisposedException.ThrowIf(description.Target.IsDisposed, description.Target);
        (Target, Format, BaseMipLevel, MipLevels, BaseArrayLayer, ArrayLayers, Swizzle)
            = (description.Target, description.Format, description.BaseMipLevel, description.MipLevels, description.BaseArrayLayer, description.ArrayLayers, description.Swizzle);
        using var pool = new AutoreleasePool();
        var type = ArrayLayers == 1 && Target.Kind == TextureKind.Texture2D ? MTLTextureType.MTLTextureType2D : Target.Native.TextureType();
        var format = Format.ToMetal(Target.Usage);
        var (levels, layers) = (new NSRange(BaseMipLevel, MipLevels), new NSRange(BaseArrayLayer, ArrayLayers));
        _own = Swizzle.IsIdentity && !Format.NeedsOpaqueSwizzle()
            ? Target.Native.NewTextureViewWithPixelFormatTextureTypeLevelsSlices(format, type, levels, layers)
            : Target.Native.NewTextureViewWithPixelFormatTextureTypeLevelsSlicesSwizzle(format, type, levels, layers, GetSwizzle(Swizzle, Format));
        if (_own.Handle == 0)
        {
            throw device.CreateMemoryException("for a view of a texture");
        }
    }

    public Texture Target { get; }

    public MTLTextureProtocol Native => _own.Handle != 0 ? _own : Target.Native;

    public PixelFormat Format { get; }

    public uint BaseMipLevel { get; }

    public uint MipLevels { get; }

    public uint BaseArrayLayer { get; }

    public uint ArrayLayers { get; }

    public TextureSwizzle Swizzle { get; }

    protected override void Destroy() => Release(_own.Handle);

    internal static MTLTextureSwizzleChannels GetSwizzle(TextureSwizzle swizzle, PixelFormat format)
    {
        return new()
        {
            red = Get(swizzle.Red, TextureComponent.Red),
            green = Get(swizzle.Green, TextureComponent.Green),
            blue = Get(swizzle.Blue, TextureComponent.Blue),
            alpha = Get(swizzle.Alpha, TextureComponent.Alpha),
        };

        MTLTextureSwizzle Get(TextureComponent component, TextureComponent own) => (component == TextureComponent.Identity ? own : component) switch
        {
            TextureComponent.Zero => MTLTextureSwizzle.MTLTextureSwizzleZero,
            TextureComponent.One => MTLTextureSwizzle.MTLTextureSwizzleOne,
            TextureComponent.Red => MTLTextureSwizzle.MTLTextureSwizzleRed,
            TextureComponent.Green => MTLTextureSwizzle.MTLTextureSwizzleGreen,
            TextureComponent.Blue => MTLTextureSwizzle.MTLTextureSwizzleBlue,
            _ => format.NeedsOpaqueSwizzle() ? MTLTextureSwizzle.MTLTextureSwizzleOne : MTLTextureSwizzle.MTLTextureSwizzleAlpha,
        };
    }
}

/// <summary>A buffer that the CPU and the GPU share.</summary>
internal sealed unsafe class DeviceBuffer : GraphicsObject
{
    private readonly long _bytes;

    public DeviceBuffer(GraphicsDevice device, in BufferDescription description) : base(device)
    {
        SizeInBytes = description.SizeInBytes;
        Usage = description.Usage;
        Native = device.Native.NewBufferWithLengthOptions(SizeInBytes, MTLResourceStorageModeShared);
        if (Native.Handle == 0)
        {
            throw device.CreateMemoryException($"for a buffer of {SizeInBytes} bytes");
        }
        Data = (byte*)Native.Contents();
        _bytes = (long)Native.AsMTLResourceProtocol.AllocatedSize();
        device.AddMemory(_bytes);
    }

    public MTLBufferProtocol Native { get; }

    public uint SizeInBytes { get; }

    public BufferUsage Usage { get; }

    /// <summary>The bytes. Only those that no pending commands use can be changed.</summary>
    public byte* Data { get; }

    protected override void Destroy()
    {
        Release(Native.Handle);
        Device.RemoveMemory(_bytes);
    }
}

/// <summary>The sampler of the images: linear between the pixels and the levels, and repeated.</summary>
internal sealed class Sampler : GraphicsObject
{
    public Sampler(GraphicsDevice device) : base(device)
    {
        var description = MTLSamplerDescriptor.New();
        description.SetMinFilter(MTLSamplerMinMagFilter.MTLSamplerMinMagFilterLinear);
        description.SetMagFilter(MTLSamplerMinMagFilter.MTLSamplerMinMagFilterLinear);
        description.SetMipFilter(MTLSamplerMipFilter.MTLSamplerMipFilterLinear);
        description.SetSAddressMode(MTLSamplerAddressMode.MTLSamplerAddressModeRepeat);
        description.SetTAddressMode(MTLSamplerAddressMode.MTLSamplerAddressModeRepeat);
        description.SetRAddressMode(MTLSamplerAddressMode.MTLSamplerAddressModeRepeat);
        Native = device.Native.NewSamplerStateWithDescriptor(description);
        Release(description.Handle);
        if (Native.Handle == 0)
        {
            throw device.CreateMemoryException("for a sampler");
        }
    }

    public MTLSamplerStateProtocol Native { get; }

    protected override void Destroy() => Release(Native.Handle);
}

internal sealed class Shader(GraphicsDevice device, in ShaderDescription description) : GraphicsObject(device)
{
    public ShaderStages Stage { get; } = description.Stage;

    public Gpu.CompiledShaders.CompressedShader Code { get; } = description.Code;

    protected override void Destroy()
    {
    }
}

internal sealed class ResourceLayout(GraphicsDevice device, in ResourceLayoutDescription description) : GraphicsObject(device)
{
    public ResourceLayoutElementDescription[] Elements { get; } = description.Elements;

    protected override void Destroy()
    {
    }
}

/// <summary>What a pass draws into.</summary>
internal sealed class Framebuffer : GraphicsObject
{
    private readonly FramebufferAttachment[] _colorTargets;

    public Framebuffer(GraphicsDevice device, in FramebufferDescription description) : base(device)
    {
        DepthTarget = description.DepthTarget is { } depth ? new(depth) : null;
        _colorTargets = [.. description.ColorTargets.Select(static target => new FramebufferAttachment(target))];
        Update();
    }

    public FramebufferAttachment? DepthTarget { get; private set; }

    public ReadOnlySpan<FramebufferAttachment> ColorTargets => _colorTargets;

    public OutputDescription OutputDescription { get; private set; }

    public uint Width { get; private set; }

    public uint Height { get; private set; }

    /// <summary>Changes the depth, and gets the size and the format of the color target again, for a <see cref="Texture"/> that shows another one now.</summary>
    public void SetDepth(Texture? depth)
    {
        DepthTarget = depth is null ? null : new(depth);
        Update();
    }

    protected override void Destroy()
    {
    }

    private void Update()
    {
        var first = _colorTargets.Length > 0 ? _colorTargets[0].Target : DepthTarget?.Target;
        (Width, Height) = (first?.Width ?? 0, first?.Height ?? 0);
        OutputAttachmentDescription? depth = DepthTarget is { } target ? new(target.Target.Format) : null;
        if (OutputDescription.DepthAttachment != depth || OutputDescription.ColorAttachments.Length != _colorTargets.Length
            || _colorTargets.Length > 0 && (OutputDescription.ColorAttachments[0].Format != first!.Format || OutputDescription.SampleCount != first.SampleCount))
        {
            OutputDescription = new(depth, _colorTargets.Select(static target => new OutputAttachmentDescription(target.Target.Format)).ToArray(), first?.SampleCount ?? default);
        }
    }
}

internal readonly record struct FramebufferAttachment(Texture Target)
{
    public PixelFormat Format => Target.Format;
}

/// <summary>Times that the GPU writes at the beginning and at the end of the passes of a recording.</summary>
internal sealed unsafe class TimestampQueryPool : GraphicsObject
{
    private readonly RecordingToken[] _writers;

    public TimestampQueryPool(GraphicsDevice device, uint count) : base(device)
    {
        using var pool = new AutoreleasePool();
        _writers = new RecordingToken[count];
        var set = GetCounterSet(device);
        if (set.Handle == 0 || !device.Native.SupportsCounterSampling(MTLCounterSamplingPoint.MTLCounterSamplingPointAtStageBoundary))
        {
            throw new GraphicsException("The GPU cannot measure times.");
        }
        var description = MTLCounterSampleBufferDescriptor.New();
        description.SetCounterSet(set);
        description.SetStorageMode(MTLStorageMode.MTLStorageModeShared);
        description.SetSampleCount(count);
        NSError error = default;
        Native = device.Native.NewCounterSampleBufferWithDescriptorError(description, &error);
        Release(description.Handle);
        if (Native.Handle == 0)
        {
            throw new GraphicsException($"The times of the GPU cannot be measured: {GraphicsDevice.GetMessage(error)}");
        }
    }

    public MTLCounterSampleBufferProtocol Native { get; }

    /// <summary>Says which recording writes a time. Until it is completed, the time is not known.</summary>
    public void SetWriter(uint index, RecordingToken recording) => _writers[index] = recording;

    public bool TryGetTimestamp(uint index, out TimeSpan time)
    {
        time = default;
        if (!_writers[index].IsReleased)
        {
            return false;
        }
        using var pool = new AutoreleasePool();
        var data = Native.ResolveCounterRange(new(index, 1));
        if (data.Handle == 0 || data.Length() < sizeof(ulong))
        {
            return false;
        }
        var value = *(ulong*)data.Bytes();
        if (value is 0 or MTLCounterErrorValue)
        {
            return false;
        }
        time = TimeSpan.FromTicks((long)(value / TimeSpan.NanosecondsPerTick)); // Metal has converted it from the clock of the GPU
        return true;
    }

    protected override void Destroy() => Release(Native.Handle);

    private static MTLCounterSetProtocol GetCounterSet(GraphicsDevice device)
    {
        var sets = device.Native.CounterSets();
        var name = MTLCommonCounterSetTimestamp.ToString();
        for (nuint i = 0; sets.Handle != 0 && i < sets.Count(); i++)
        {
            var set = new MTLCounterSetProtocol(sets.ObjectAtIndex(i).Handle);
            if (set.Name().ToString() == name)
            {
                return set;
            }
        }
        return default;
    }
}

/// <summary>A part of a buffer that one recording uses.</summary>
internal readonly record struct TransientBufferRange(MTLBufferProtocol Buffer, uint Offset, uint SizeInBytes);

/// <summary>What a shader reads or writes. A disposed object throws when it is bound.</summary>
internal readonly struct BindableResource
{
    private readonly GraphicsObject? _object;

    private BindableResource(GraphicsObject? value, nint handle, uint offset = 0) => (_object, Handle, Offset) = (value, handle, offset);

    public nint Handle { get; }

    public uint Offset { get; }

    public static implicit operator BindableResource(DeviceBuffer buffer) => new(buffer, buffer.Native.Handle);

    public static implicit operator BindableResource(TransientBufferRange range) => new(null, range.Buffer.Handle, range.Offset);

    public static implicit operator BindableResource(Texture texture) => new(texture, texture.Native.Handle);

    public static implicit operator BindableResource(TextureView view) => new(view, view.Native.Handle);

    public static implicit operator BindableResource(Sampler sampler) => new(sampler, sampler.Native.Handle);

    public void ThrowIfDisposed()
    {
        if (_object is not null)
        {
            ObjectDisposedException.ThrowIf(_object.IsDisposed || _object is TextureView { Target.IsDisposed: true }, _object);
        }
    }
}

internal readonly unsafe struct MappedResource(nint data, uint sizeInBytes, uint rowPitch)
{
    public nint Data { get; } = data;

    public uint SizeInBytes { get; } = sizeInBytes;

    public uint RowPitch { get; } = rowPitch;
}

internal readonly unsafe struct MappedResourceView<T>(MappedResource resource) where T : unmanaged
{
    public MappedResource MappedResource { get; } = resource;

    public Span<T> Span => new((void*)MappedResource.Data, (int)(MappedResource.SizeInBytes / sizeof(T)));
}
