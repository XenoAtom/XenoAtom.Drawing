// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The textures of the pages with layers. Pages that are not needed at the same time get the same one, and those of one size share their depth.</summary>
/// <remarks>As with <see cref="WorkingTargets"/>, a recording clears one before it draws, and reads it before it ends. So all recordings can share them.</remarks>
internal sealed class LayerTargets(GraphicsDevice device) : IDisposable
{
    // Linear light needs more than 8 bits.
    internal const PixelFormat Format = PixelFormat.R16_G16_B16_A16_Float;

    /// <summary>Gets what a pipeline has to know about the page of a layer with a depth target.</summary>
    internal static OutputDescription Output { get; } = WorkingTarget.GetOutput(Format);

    /// <summary>Gets what a pipeline has to know about the page of a filter step, seamless layer, or simple layer without a depth target.</summary>
    internal static OutputDescription OutputWithoutDepth { get; } = new(null, new OutputAttachmentDescription(Format));

    // A zoom can take hundreds of frames to come back. When a window grows every frame,
    // a new page can take the place of older ones much sooner.
    internal const int MaxAgeWhileGrowing = 8;

    // To clear a much larger texture costs more time than to create one.
    internal const int MaxTimesTooLarge = 4;

    private readonly GraphicsDevice _device = device;
    private readonly int _maxLength = (int)Math.Min(device.Adapter.Limits.MaxRenderTargetSize, int.MaxValue);
    private readonly List<WorkingTarget> _free = [];
    private readonly List<WorkingTarget> _taken = [];
    private FrameClock _clock;

    /// <summary>Gets the number of textures.</summary>
    public int Count => _free.Count + _taken.Count;

    /// <summary>Gets the bytes of all textures.</summary>
    public long Bytes => WorkingTarget.GetBytes(_free, _taken);

    /// <summary>Gets how many textures were thrown out since this was created.</summary>
    public long RemovedCount { get; private set; }

    private Texture? _pageCopy;
    private Texture? _frameCopy;

    /// <summary>Gets the copy of the pixels below a mode. All passes with the same format share it.</summary>
    public Texture? GetCopy(PixelFormat format) => format == Format ? _pageCopy : _frameCopy;

    /// <summary>Says that a frame begins, whether it has layers or not. All textures are free.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void BeginFrame(FrameExtent extent = FrameExtent.Complete)
    {
        _clock.Begin(extent);
        ReleaseTaken();
        RemoveOlderThan(ListUse.FrameCount);
    }

    /// <summary>Returns taken textures to the free list after all passes that read them have been recorded, without advancing the frame clock.</summary>
    public void ReleaseTaken()
    {
        _pageCopy = _frameCopy = null;
        _free.AddRange(_taken);
        _taken.Clear();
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
        var hasAll = true;
        for (var i = 0; i < passes.Length; i++)
        {
            if (passes[i].Page is { } page && page.FirstPass == i)
            {
                page.Target = TryTake(page.Size, maxSize, hasDepth: page.HasDepth, isExact: page.HasFilter);
                hasAll &= page.Target is not null;
            }
            for (var last = passes[i].LastPages; last is not null; last = last.NextLastPage)
            {
                if (last.Target is { } target)
                {
                    Return(target);
                }
            }
        }
        return hasAll;
    }

    /// <summary>Gives a texture that is needed for a part of a frame, until <see cref="Return"/>. It has old pixels, and can be larger.</summary>
    /// <param name="size">The size that it needs.</param>
    /// <param name="hasDepth">Whether it needs a depth.</param>
    /// <returns>The texture, or null if there is no memory for it.</returns>
    public WorkingTarget? TryTake(Size32 size, bool hasDepth) => TryTake(size, default, hasDepth, isExact: false);

    /// <summary>Lets the next part of a frame take a texture.</summary>
    public void Return(WorkingTarget target)
    {
        _taken.Remove(target);
        _free.Add(target);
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

    /// <summary>Frees spare layer targets that do not fit and returns the bytes left.</summary>
    public long TrimTo(long bytes)
    {
        var count = _free.Count;
        var left = WorkingTarget.TrimTo(_free, bytes);
        RemovedCount += count - _free.Count;
        return left;
    }

    /// <inheritdoc />
    public void Dispose() => Clear();

    /// <summary>Disposes all textures. The next frame can create others.</summary>
    public void Clear()
    {
        _pageCopy = _frameCopy = null;
        RemovedCount += Count;
        foreach (var target in (ReadOnlySpan<WorkingTarget>)[.. _free, .. _taken])
        {
            target.Dispose();
        }
        _free.Clear();
        _taken.Clear();
    }

    private void TryTakeCopy(LayerPlan plan, Size32 maxSize)
    {
        Size32 page = default, frame = default;
        var format = plan.FramePage.Target?.Texture.Format ?? Format;
        var passes = plan.Passes;
        for (var i = 0; i < passes.Length; i++)
        {
            ref var size = ref (format != Format && passes[i].Page is null ? ref frame : ref page);
            foreach (ref readonly var use in plan.GetUses(passes[i]))
            {
                if (use.Way == BlendWay.Copy && !plan.IsFirst(i))
                {
                    size = new(Math.Max(size.Width, use.Pixels.Right), Math.Max(size.Height, use.Pixels.Bottom));
                }
            }
        }
        if (page.Width > 0)
        {
            _pageCopy = TryTake(page, maxSize, hasDepth: false, isExact: false)?.Texture;
        }
        if (frame.Width > 0)
        {
            _frameCopy = TryTake(frame, maxSize, hasDepth: false, isExact: false, format)?.Texture;
        }
        if ((page.Width > 0 && _pageCopy is null) || (frame.Width > 0 && _frameCopy is null))
        {
            plan.LeaveOutCopies();
        }
    }

    // Null if there is no memory.
    private WorkingTarget? TryTake(Size32 size, Size32 maxSize, bool hasDepth, bool isExact, PixelFormat format = Format)
    {
        try
        {
            return Take(size, maxSize, hasDepth, isExact, format);
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            // The GPU may still have the memory. Make room for the next frame.
            RemoveOlderThan(1);
            return null;
        }
    }

    private WorkingTarget Take(Size32 size, Size32 maxSize, bool hasDepth, bool isExact, PixelFormat format)
    {
        var (best, bestArea) = (-1, (long)size.Width * size.Height * MaxTimesTooLarge + 1);
        for (var i = 0; i < _free.Count; i++)
        {
            var texture = _free[i].Texture;
            var area = (long)texture.Width * texture.Height;
            if (texture.Width >= size.Width && texture.Height >= size.Height && texture.Format == format && _free[i].HasDepth == hasDepth && area < bestArea
                && (!isExact || IsExact(texture)))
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
            // A blur that reaches past the target can grow in both directions. Leave a little room
            // in both before rounding to exact lengths, or one more pixel can cost a second full page.
            var extends = isExact && (size.Width > maxSize.Width || size.Height > maxSize.Height);
            var width = GetLength(size.Width, maxSize.Width, isExact, extends);
            var height = GetLength(size.Height, maxSize.Height, isExact, extends);
            var sibling = hasDepth ? _free.Concat(_taken).FirstOrDefault(target => target.HasDepth && target.Texture.Width == width && target.Texture.Height == height) : null;
            result = new(_device, width, height, format, hasDepth, sibling);
            RemoveOlderThan(MaxAgeWhileGrowing, result);
        }
        result.LastUse = _clock.Use(result.LastUse);
        _taken.Add(result);
        return result;
    }

    // A little more than needed, so that a layer can grow in the same texture. But a layer as large as the target cannot grow, and a very small one gets
    // no texture that is too large to be taken again.
    private uint GetLength(int length, int maxLength, bool isExact, bool extends)
    {
        if (extends)
        {
            return Math.Min(GetExactLength((uint)length + (uint)length / 16), (uint)_maxLength);
        }
        var power = (int)BitOperations.RoundUpToPowerOf2((uint)length);
        var step = Math.Min(power, Math.Max(power / 8, 16));
        var rounded = (uint)Math.Min((length + (long)step - 1) / step * step, length <= maxLength ? maxLength : Math.Max(length, _maxLength));
        return isExact ? Math.Min(GetExactLength(rounded), (uint)_maxLength) : rounded;
    }

    private static bool IsExact(Texture texture)
        => GetExactLength(texture.Width) == texture.Width && GetExactLength(texture.Height) == texture.Height;

    internal static bool CanReplace(Texture old, Texture replacement)
        => replacement.Width >= old.Width && replacement.Height >= old.Height && replacement.Format == old.Format
            && (long)replacement.Width * replacement.Height <= (long)old.Width * old.Height * MaxTimesTooLarge;

    private static bool CanReplace(WorkingTarget old, WorkingTarget replacement)
        => replacement.HasDepth == old.HasDepth && CanReplace(old.Texture, replacement.Texture)
            && (!IsExact(old.Texture) || IsExact(replacement.Texture));

    private void RemoveOlderThan(int age, WorkingTarget? replacement = null)
    {
        for (var i = _free.Count - 1; i >= 0; i--)
        {
            var old = _free[i];
            if (_clock.IsOld(old.LastUse, age) && (replacement is null || CanReplace(old, replacement)))
            {
                old.Dispose();
                _free.RemoveAt(i);
                RemovedCount++;
            }
        }
    }
}
