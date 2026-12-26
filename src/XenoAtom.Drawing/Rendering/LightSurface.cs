// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A picture that something reads with its neighbors, such as a blur: a rectangle of pixels with floats, multiplied by their alpha.</summary>
/// <remarks>It comes from a <see cref="LightSurfaces"/>, and goes back to it.</remarks>
/// <param name="capacity">For how many pixels it has memory.</param>
internal sealed class LightSurface(int capacity)
{
    // What is in it is written before anything reads it.
    private readonly Vector4[] _colors = GC.AllocateUninitializedArray<Vector4>(capacity);

    /// <summary>Gets the pixels that it has.</summary>
    public Rect32 Pixels { get; private set; }

    /// <summary>Gets for how many pixels it has memory.</summary>
    public int Capacity => _colors.Length;

    /// <summary>Gets the last picture that needed it.</summary>
    public int LastUse { get; private set; }

    /// <summary>Gets a row of pixels.</summary>
    /// <param name="y">The row. It is one of <see cref="Pixels"/>.</param>
    public Span<Vector4> GetRow(int y) => _colors.AsSpan((y - Pixels.Top) * Pixels.Width, Pixels.Width);

    /// <summary>Starts a picture. Its colors are what was there before, until they are written.</summary>
    /// <param name="pixels">The pixels, not more than <see cref="Capacity"/>.</param>
    /// <param name="use">The new value of <see cref="LastUse"/>.</param>
    public void Begin(Rect32 pixels, int use) => (Pixels, LastUse) = (pixels, use);
}

/// <summary>Gives the surfaces for the blurs of a frame, and keeps their memory for the next frames.</summary>
/// <param name="maxPixels">How many pixels the surfaces that are in use can have together.</param>
internal sealed class LightSurfaces(int maxPixels)
{
    // A surface that so many frames did not need goes.
    private const int MaxIdleFrames = 60;

    // A smaller surface is not worth one of its own. A smaller picture counts as so many pixels too, or a million of them would take far more than the limit.
    private const int MinCapacity = 1 << 12;

    private UnsafeList<LightSurface> _free = new();
    private long _usedPixels;

    // For how many pixels all surfaces have memory, with the ones that are in use.
    private long _capacity;
    private int _frame;

    /// <summary>Gets how many pixels one surface can have. A step of a blur needs two.</summary>
    public int MaxPixelsOfOne { get; } = maxPixels / 2;

    /// <summary>
    /// Gets for how many pixels all surfaces have memory. This is a quarter more than there can be in use at most, because each one can be a little too large.
    /// </summary>
    public long Capacity => _capacity;

    /// <summary>Begins a frame. Surfaces that did not come back, because of an exception, are forgotten.</summary>
    public void Begin()
    {
        _frame++;
        (_usedPixels, _capacity) = (0, 0);
        for (var i = _free.Count - 1; i >= 0; i--)
        {
            if (_frame - _free[i].LastUse > MaxIdleFrames)
            {
                RemoveFree(i);
            }
            else
            {
                _capacity += _free[i].Capacity;
            }
        }
    }

    /// <summary>Gets a surface, or null if there is no place for it. This only depends on the ones that are in use, and not on earlier frames.</summary>
    /// <param name="pixels">Its pixels. There is at least one.</param>
    public LightSurface? TryRent(Rect32 pixels)
    {
        var count = GetCount(pixels);
        if ((long)pixels.Width * pixels.Height > MaxPixelsOfOne || _usedPixels + count > maxPixels)
        {
            return null;
        }
        _usedPixels += count;

        // The first one that is no larger than a new one, or the smallest one that is large enough. A much larger one stays free: a finished blur is small,
        // but it keeps its surface until the frame ends.
        var (needed, best) = ((int)count, -1);
        for (var i = 0; i < _free.Count; i++)
        {
            var capacity = _free[i].Capacity;
            if (capacity >= needed && capacity <= needed + needed / 4 && (best < 0 || capacity < _free[best].Capacity))
            {
                best = i;
                if (capacity <= needed + needed / 8)
                {
                    break; // With thousands of small ones, looking at all of them takes longer than their blurs.
                }
            }
        }
        LightSurface surface;
        if (best >= 0)
        {
            surface = _free[best];
            RemoveFree(best);
        }
        else
        {
            // With some more, a picture can grow a little in each frame.
            surface = Create(needed + needed / 8);
        }
        surface.Begin(pixels, _frame);
        return surface;
    }

    /// <summary>Takes a surface back.</summary>
    public void Return(LightSurface surface)
    {
        _usedPixels -= GetCount(surface.Pixels);
        _free.Add(surface);
    }

    private static long GetCount(Rect32 pixels) => Math.Max((long)pixels.Width * pixels.Height, MinCapacity);

    private LightSurface Create(int capacity)
    {
        // The ones that nobody needed for the longest time go first.
        while (_capacity + capacity > maxPixels && _free.Count > 0)
        {
            var oldest = 0;
            for (var i = 1; i < _free.Count; i++)
            {
                oldest = _free[i].LastUse < _free[oldest].LastUse ? i : oldest;
            }
            _capacity -= _free[oldest].Capacity;
            RemoveFree(oldest);
        }
        _capacity += capacity;
        return new(capacity);
    }

    private void RemoveFree(int index)
    {
        _free[index] = _free[_free.Count - 1];
        _free.RemoveLast();
    }
}
