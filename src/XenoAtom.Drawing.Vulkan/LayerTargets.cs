// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The textures of the pages with layers. Pages that are not needed at the same time get the same one.</summary>
/// <remarks>As with <see cref="WorkingTargets"/>, a recording clears one before it draws, and reads it before it ends. So all recordings can share them.</remarks>
internal sealed class LayerTargets(GraphicsDevice device) : IDisposable
{
    /// <summary>How many samples a pixel has in a seamless layer. The shaders have their places.</summary>
    public const int SamplesPerPixel = 16;

    /// <summary>How many of them are drawn at a time. All devices have so many, and some have no more.</summary>
    public const int SamplesPerDraw = 4;

    // Linear light needs more than 8 bits.
    private const PixelFormat Format = PixelFormat.R16_G16_B16_A16_Float;

    // A layer that grows needs a new texture again and again. Then the ones that nobody has used for some frames leave at once, if together they have
    // more pixels than the target and than this. An animation that starts again would miss the small ones.
    private const int MaxAgeWhileGrowing = 8;
    private const long MaxFreePixels = 1 << 22;

    // To clear a much larger texture costs more time than to create one.
    private const int MaxTimesTooLarge = 4;

    private readonly GraphicsDevice _device = device;
    private readonly int _maxLength = (int)Math.Min(device.Adapter.Limits.MaxRenderTargetSize, int.MaxValue);
    private readonly List<WorkingTarget> _free = [];
    private readonly List<WorkingTarget> _taken = [];
    private long _frame;

    /// <summary>Gets the number of textures.</summary>
    public int Count => _free.Count + _taken.Count;

    /// <summary>Gets where the seamless pages are drawn, one after the other. Null without such pages, or without memory for it.</summary>
    public WorkingTarget? Samples { get; private set; }

    /// <summary>Gets what the average of the samples goes into, if there already is something in the page. Otherwise null.</summary>
    public WorkingTarget? Average { get; private set; }

    /// <summary>
    /// Gets what has a copy of the pixels below a blend mode, at the same places as in the target. All passes share it. Null if no pass needs it.
    /// </summary>
    public WorkingTarget? Copy { get; private set; }

    /// <summary>Says that a frame begins, whether it has layers or not. All textures are free.</summary>
    public void BeginFrame()
    {
        _frame++;
        (Samples, Average, Copy) = (null, null, null);
        _free.AddRange(_taken);
        _taken.Clear();
        RemoveOlderThan(WorkingTargets.MaxAge);
    }

    /// <summary>
    /// Gives a texture with a depth to each page of a frame, before its first command. A page gets the one of another page whose last pass is
    /// over. The textures have old pixels.
    /// </summary>
    /// <param name="plan">The passes of the frame.</param>
    /// <param name="maxSize">The size of its target. Only a blur needs more, for what is beside the target.</param>
    /// <returns>
    /// Whether all pages have one. If there is no memory for one, its <see cref="LayerPage.Target"/> stays null. Without memory for a copy, the plan
    /// leaves out what needs it.
    /// </returns>
    public bool TryTakeAll(LayerPlan plan, Size32 maxSize)
    {
        var passes = plan.Passes;
        TryTakeCopy(plan, maxSize);
        var hasSamples = TryTakeSamples(passes, plan.MaxSizeWithSamples);
        var hasAll = hasSamples;
        for (var i = 0; i < passes.Length; i++)
        {
            if (passes[i].Page is { } page && page.FirstPass == i && (!page.HasSamples || hasSamples))
            {
                page.Target = TryTake(page.Size, maxSize, TextureSampleCount.Count1, isExact: page.HasFilter);
                hasAll &= page.Target is not null;
            }
            for (var last = passes[i].LastPages; last is not null; last = last.NextLastPage)
            {
                if (last.Target is { } target)
                {
                    _taken.Remove(target);
                    _free.Add(target);
                }
            }
        }
        return hasAll;
    }

    /// <summary>Gets a length for a texture that is read between its pixels: the next one that is the sum of two powers of two, or is one itself.</summary>
    /// <remarks>
    /// A shader divides a place by the length of the texture, and the device multiplies it by the length again. With such a length, this gives exactly the
    /// same place, if the place has no more than 23 bits: <c>n / (2^i + 2^j) * (2^i + 2^j)</c> is <c>n</c> in floating point. With another length, the last
    /// bit can change, and this depends on where a layer is in its page. This only holds for a division that is rounded exactly, as on a CPU. Vulkan lets a
    /// GPU be off by 2.5 units in the last place. There, what Filter.glsl adds to the place protects the result, so both are needed.
    /// </remarks>
    /// <param name="length">The least length.</param>
    internal static uint GetExactLength(uint length)
    {
        var first = 1u << BitOperations.Log2(length);
        var rest = length - first;
        return first + (rest == 0 ? 0 : BitOperations.RoundUpToPowerOf2(rest));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var target in (ReadOnlySpan<WorkingTarget>)[.. _free, .. _taken])
        {
            target.Dispose();
        }
        _free.Clear();
        _taken.Clear();
    }

    // All seamless pages share these.
    private bool TryTakeSamples(ReadOnlySpan<LayerPass> passes, Size32 maxSize)
    {
        Size32 size = default, averageSize = default;
        for (var i = 0; i < passes.Length; i++)
        {
            if (passes[i] is { HasSamples: true, Page: { } page })
            {
                size = new(Math.Max(size.Width, page.Size.Width), Math.Max(size.Height, page.Size.Height));
                averageSize = page.FirstPass == i ? averageSize : size;
            }
        }
        if (size.Width == 0)
        {
            return true;
        }
        var samples = TryTake(size, maxSize, TextureSampleCount.Count4);
        var average = averageSize.Width == 0 ? null : TryTake(averageSize, maxSize, TextureSampleCount.Count1);
        if (samples is null || (average is null && averageSize.Width > 0))
        {
            return false;
        }
        (Samples, Average) = (samples, average);
        return true;
    }

    private void TryTakeCopy(LayerPlan plan, Size32 maxSize)
    {
        Size32 size = default;
        var passes = plan.Passes;
        for (var i = 0; i < passes.Length; i++)
        {
            foreach (ref readonly var use in plan.GetUses(passes[i]))
            {
                if (use.Way == BlendWay.Copy && !plan.IsFirst(i))
                {
                    size = new(Math.Max(size.Width, use.Pixels.Right), Math.Max(size.Height, use.Pixels.Bottom));
                }
            }
        }
        if (size.Width > 0)
        {
            Copy = TryTake(size, maxSize, TextureSampleCount.Count1, hasDepth: false);
            if (Copy is null)
            {
                plan.LeaveOutCopies();
            }
        }
    }

    // Null if there is no memory.
    private WorkingTarget? TryTake(Size32 size, Size32 maxSize, TextureSampleCount sampleCount, bool hasDepth = true, bool isExact = false)
    {
        try
        {
            return Take(size, maxSize, sampleCount, hasDepth && sampleCount == TextureSampleCount.Count1, isExact);
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return null;
        }
    }

    private WorkingTarget Take(Size32 size, Size32 maxSize, TextureSampleCount sampleCount, bool hasDepth, bool isExact)
    {
        var (best, bestArea) = (-1, (long)size.Width * size.Height * MaxTimesTooLarge + 1);
        for (var i = 0; i < _free.Count; i++)
        {
            var texture = _free[i].Texture;
            var area = (long)texture.Width * texture.Height;
            if (texture.Width >= size.Width && texture.Height >= size.Height && texture.SampleCount == sampleCount && _free[i].HasDepth == hasDepth && area < bestArea
                && (!isExact || (GetExactLength(texture.Width) == texture.Width && GetExactLength(texture.Height) == texture.Height)))
            {
                (best, bestArea) = (i, area);
            }
        }
        WorkingTarget result;
        if (best >= 0)
        {
            result = _free[best];
            _free.RemoveAt(best);
        }
        else
        {
            if (_free.Sum(static target => (long)target.Texture.Width * target.Texture.Height) > Math.Max((long)maxSize.Width * maxSize.Height, MaxFreePixels))
            {
                RemoveOlderThan(MaxAgeWhileGrowing);
            }
            var (width, height) = (GetLength(size.Width, maxSize.Width), GetLength(size.Height, maxSize.Height));
            (width, height) = isExact ? (Math.Min(GetExactLength(width), (uint)_maxLength), Math.Min(GetExactLength(height), (uint)_maxLength)) : (width, height);
            result = new(_device, width, height, Format, sampleCount, hasDepth);
        }
        result.LastFrame = _frame;
        _taken.Add(result);
        return result;
    }

    // A little more than needed, so that a layer can grow in the same texture. But a layer as large as the target cannot grow.
    private uint GetLength(int length, int maxLength)
    {
        var step = Math.Max((int)BitOperations.RoundUpToPowerOf2((uint)length) / 8, 16);
        return (uint)Math.Min((length + (long)step - 1) / step * step, length <= maxLength ? maxLength : Math.Max(length, _maxLength));
    }

    private void RemoveOlderThan(int age)
    {
        for (var i = _free.Count - 1; i >= 0; i--)
        {
            if (_free[i].LastFrame < _frame - age)
            {
                _free[i].Dispose();
                _free.RemoveAt(i);
            }
        }
    }
}
