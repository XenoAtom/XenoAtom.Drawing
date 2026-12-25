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
    // Linear light needs more than 8 bits.
    private const PixelFormat Format = PixelFormat.R16_G16_B16_A16_Float;

    // A layer that grows needs a new texture again and again. Then the ones that nobody has used for some frames leave at once.
    private const int MaxAgeWhileGrowing = 8;

    // To clear a much larger texture costs more time than to create one.
    private const int MaxTimesTooLarge = 4;

    private readonly GraphicsDevice _device = device;
    private readonly List<WorkingTarget> _free = [];
    private readonly List<WorkingTarget> _taken = [];
    private long _frame;

    /// <summary>Gets the number of textures.</summary>
    public int Count => _free.Count + _taken.Count;

    /// <summary>Says that a frame begins, whether it has layers or not. All textures are free.</summary>
    public void BeginFrame()
    {
        _frame++;
        _free.AddRange(_taken);
        _taken.Clear();
        RemoveOlderThan(WorkingTargets.MaxAge);
    }

    /// <summary>
    /// Gives a texture with a depth to each page of a frame, before its first command. A page gets the one of another page whose last pass is
    /// over. The textures have old pixels.
    /// </summary>
    /// <param name="plan">The passes of the frame.</param>
    /// <param name="maxSize">The size of its target. No page needs more.</param>
    /// <returns>Whether all pages have one. If there is no memory for one, its <see cref="LayerPage.Target"/> stays null.</returns>
    public bool TryTakeAll(LayerPlan plan, Size32 maxSize)
    {
        var hasAll = true;
        var passes = plan.Passes;
        for (var i = 0; i < passes.Length; i++)
        {
            if (passes[i].Page is { } page && page.FirstPass == i)
            {
                try
                {
                    page.Target = Take(page.Size, maxSize);
                }
                catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
                {
                    hasAll = false;
                }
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

    private WorkingTarget Take(Size32 size, Size32 maxSize)
    {
        var (best, bestArea) = (-1, (long)size.Width * size.Height * MaxTimesTooLarge + 1);
        for (var i = 0; i < _free.Count; i++)
        {
            var texture = _free[i].Texture;
            var area = (long)texture.Width * texture.Height;
            if (texture.Width >= size.Width && texture.Height >= size.Height && area < bestArea)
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
            RemoveOlderThan(MaxAgeWhileGrowing);
            result = new(_device, GetLength(size.Width, maxSize.Width), GetLength(size.Height, maxSize.Height), Format);
        }
        result.LastFrame = _frame;
        _taken.Add(result);
        return result;
    }

    // A little more than needed, so that a layer can grow in the same texture.
    private static uint GetLength(int length, int maxLength)
    {
        var step = Math.Max((int)BitOperations.RoundUpToPowerOf2((uint)length) / 8, 16);
        return (uint)Math.Min((length + (long)step - 1) / step * step, Math.Max(length, maxLength));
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
