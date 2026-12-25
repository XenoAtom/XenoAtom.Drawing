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

    private readonly GraphicsDevice _device = device;

    // The last one was used last.
    private readonly List<WorkingTarget> _targets = [];

    /// <summary>Gets a target with a depth.</summary>
    public WorkingTarget Get(uint width, uint height, PixelFormat format)
    {
        var index = _targets.FindIndex(target => target.Texture.Width == width && target.Texture.Height == height && target.Texture.Format == format);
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
                _targets[0].Dispose();
                _targets.RemoveAt(0);
            }
            result = new(_device, width, height, format);
        }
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
}

/// <summary>A texture to draw into and to read then.</summary>
internal sealed class WorkingTarget : IDisposable
{
    private readonly Texture _depth;

    public WorkingTarget(GraphicsDevice device, uint width, uint height, PixelFormat format)
    {
        var description = TextureDescription.Texture2D(width, height, 1, 1, format, TextureUsage.RenderTarget | TextureUsage.Sampled);
        Texture = device.CreateTexture(description);
        _depth = device.CreateTexture(description with { Format = PixelFormat.R32_Float, Usage = TextureUsage.DepthStencil });
        Framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth, Texture));
    }

    public Texture Texture { get; }

    public Framebuffer Framebuffer { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        Framebuffer.Dispose();
        _depth.Dispose();
        Texture.Dispose();
    }
}
