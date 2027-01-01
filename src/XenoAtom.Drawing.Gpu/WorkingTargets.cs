// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Gpu;

/// <summary>The targets of the renderer itself, for pictures that are converted at their end.</summary>
/// <remarks>
/// A recording clears such a target before it draws, and reads it before it ends. So all recordings can share one, whenever they are submitted.
/// </remarks>
internal sealed class WorkingTargets(GraphicsDevice device) : IDisposable
{
    // Windows with other sizes can take turns.
    private const int MaxCount = 4;

    // How many frames a target is kept without a use. A window that was closed or has another size now does not need it again.
    internal const int MaxAge = 120;

    private readonly GraphicsDevice _device = device;

    // The last one was used last.
    private readonly List<WorkingTarget> _targets = [];

    private FrameClock _clock;

    /// <summary>Gets the number of targets.</summary>
    public int Count => _targets.Count;

    /// <summary>Gets the bytes of all targets.</summary>
    public long Bytes => WorkingTarget.GetBytes(_targets);

    /// <summary>Gets how many targets were thrown out since this was created.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>Says that a frame begins, whether it needs a target or not.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void BeginFrame(FrameExtent extent = FrameExtent.Complete)
    {
        _clock.Begin(extent);
        for (var i = _targets.Count - 1; i >= 0; i--)
        {
            if (_clock.IsOld(_targets[i].LastUse, MaxAge))
            {
                Remove(i);
            }
        }
    }

    /// <summary>Gets a target with a depth.</summary>
    public WorkingTarget Get(uint width, uint height, PixelFormat format)
    {
        var index = _targets.Count - 1;
        for (; index >= 0; index--)
        {
            var texture = _targets[index].Texture;
            if (texture.Width == width && texture.Height == height && texture.Format == format)
            {
                break;
            }
        }
        WorkingTarget result;
        if (index >= 0)
        {
            result = _targets[index];
            _targets.RemoveAt(index);
        }
        else
        {
            if (_targets.Count == MaxCount)
            {
                Remove(0);
            }
            result = new(_device, width, height, format);
        }
        result.LastUse = _clock.Use(result.LastUse);
        _targets.Add(result);
        return result;
    }

    /// <summary>Frees conversion targets that do not fit and returns the bytes left.</summary>
    public long TrimTo(long bytes)
    {
        var count = _targets.Count;
        var left = WorkingTarget.TrimTo(_targets, bytes);
        RemovedCount += count - _targets.Count;
        return left;
    }

    /// <inheritdoc />
    public void Dispose() => Clear();

    /// <summary>Disposes all targets. The next frame can create others.</summary>
    public void Clear()
    {
        RemovedCount += _targets.Count;
        foreach (var target in _targets)
        {
            target.Dispose();
        }
        _targets.Clear();
    }

    private void Remove(int index)
    {
        _targets[index].Dispose();
        _targets.RemoveAt(index);
        RemovedCount++;
    }
}

/// <summary>A texture to draw into and to read then.</summary>
internal sealed class WorkingTarget : IDisposable
{
    private const PixelFormat DepthFormat = PixelFormat.R32_Float;

    private readonly SharedDepth? _depth;

    /// <summary>Gets what a pipeline has to know about a target with a depth.</summary>
    /// <param name="format">The format of its colors.</param>
    public static OutputDescription GetOutput(PixelFormat format) => new(new OutputAttachmentDescription(DepthFormat), new OutputAttachmentDescription(format));

    /// <summary>Creates a target.</summary>
    /// <param name="device">The device.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="format">The format of the colors.</param>
    /// <param name="hasDepth">Whether it has a depth.</param>
    /// <param name="sibling">A target with the same size that shares its depth with this one. Each pass clears it, so nobody needs it for longer.</param>
    public WorkingTarget(GraphicsDevice device, uint width, uint height, PixelFormat format, bool hasDepth = true, WorkingTarget? sibling = null)
    {
        var description = TextureDescription.Texture2D(width, height, 1, 1, format, TextureUsage.RenderTarget | TextureUsage.Sampled);
        Texture = device.CreateTexture(description);
        try
        {
            if (hasDepth)
            {
                _depth = sibling?._depth ?? new(device.CreateTexture(description with { Format = DepthFormat, Usage = TextureUsage.DepthStencil }));
                _depth.UserCount++;
            }
            Framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth?.Texture, Texture));
        }
        catch
        {
            ReleaseDepth();
            Texture.Dispose();
            throw;
        }
    }

    public Texture Texture { get; }

    public bool HasDepth => _depth is not null;

    public Framebuffer Framebuffer { get; }

    /// <summary>Gets or sets when a frame used it.</summary>
    public FrameUse LastUse { get; set; }

    /// <inheritdoc />
    public void Dispose()
    {
        Framebuffer.Dispose();
        ReleaseDepth();
        Texture.Dispose();
    }

    /// <summary>Keeps the most recently returned targets first, counting a shared depth texture only once.</summary>
    public static long TrimTo(List<WorkingTarget> targets, long bytes)
    {
        BeginCosts(targets);
        for (var i = targets.Count - 1; i >= 0; i--)
        {
            var target = targets[i];
            var cost = target.GetCost();
            if (cost > bytes)
            {
                target.Dispose();
                targets.RemoveAt(i);
                continue;
            }
            target.CountDepth();
            bytes -= cost;
        }
        return bytes;
    }

    /// <summary>Gets the bytes of the targets of one or two lists, counting a shared depth texture only once.</summary>
    public static long GetBytes(List<WorkingTarget> first, List<WorkingTarget>? second = null)
    {
        BeginCosts(first);
        if (second is null)
        {
            return Count(first);
        }
        BeginCosts(second);
        return Count(first) + Count(second);

        static long Count(List<WorkingTarget> targets)
        {
            var bytes = 0L;
            foreach (var target in targets)
            {
                bytes += target.GetCost();
                target.CountDepth();
            }
            return bytes;
        }
    }

    private static void BeginCosts(List<WorkingTarget> targets)
    {
        foreach (var target in targets)
        {
            if (target._depth is { } depth)
            {
                depth.Counted = false;
            }
        }
    }

    // The bytes of the colors, and of the depth if no other target has counted it.
    private long GetCost()
    {
        var size = (long)Texture.Width * Texture.Height;
        return size * FormatSizeHelpers.GetSizeInBytes(Texture.Format)
            + (_depth is { Counted: false } depth && GpuBackend.HasDepthMemory(depth.Texture) ? size * FormatSizeHelpers.GetSizeInBytes(DepthFormat) : 0);
    }

    private void CountDepth()
    {
        if (_depth is { } depth)
        {
            depth.Counted = true;
        }
    }

    private void ReleaseDepth()
    {
        if (_depth is not null && --_depth.UserCount == 0)
        {
            _depth.Texture.Dispose();
        }
    }

    private sealed class SharedDepth(Texture texture)
    {
        public Texture Texture { get; } = texture;

        public int UserCount { get; set; }

        /// <summary>Whether this depth texture already counts towards the budget in this sweep.</summary>
        public bool Counted { get; set; }
    }
}
