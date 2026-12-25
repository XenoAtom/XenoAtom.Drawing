// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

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

    private long _frame;

    /// <summary>Says that a frame begins, whether it needs a target or not.</summary>
    public void BeginFrame()
    {
        _frame++;
        while (_targets.Count > 0 && _targets[0].LastFrame < _frame - MaxAge)
        {
            RemoveFirst();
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
                RemoveFirst();
            }
            result = new(_device, width, height, format);
        }
        result.LastFrame = _frame;
        _targets.Add(result);
        return result;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var target in _targets)
        {
            target.Dispose();
        }
        _targets.Clear();
    }

    private void RemoveFirst()
    {
        _targets[0].Dispose();
        _targets.RemoveAt(0);
    }
}

/// <summary>A texture to draw into and to read then.</summary>
internal sealed class WorkingTarget : IDisposable
{
    private readonly Texture? _depth;

    /// <summary>Creates a target. One with several samples for each pixel never has a depth.</summary>
    public WorkingTarget(GraphicsDevice device, uint width, uint height, PixelFormat format, TextureSampleCount sampleCount = TextureSampleCount.Count1, bool hasDepth = true)
    {
        var description = TextureDescription.Texture2D(width, height, 1, 1, format, TextureUsage.RenderTarget | TextureUsage.Sampled, sampleCount);
        Texture = device.CreateTexture(description);
        try
        {
            _depth = hasDepth && sampleCount == TextureSampleCount.Count1 ? device.CreateTexture(description with { Format = PixelFormat.R32_Float, Usage = TextureUsage.DepthStencil }) : null;
            Framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth, Texture));
        }
        catch
        {
            _depth?.Dispose();
            Texture.Dispose();
            throw;
        }
    }

    public Texture Texture { get; }

    public bool HasDepth => _depth is not null;

    public Framebuffer Framebuffer { get; }

    /// <summary>Gets or sets the last frame that used it.</summary>
    public long LastFrame { get; set; }

    /// <inheritdoc />
    public void Dispose()
    {
        Framebuffer.Dispose();
        _depth?.Dispose();
        Texture.Dispose();
    }
}
