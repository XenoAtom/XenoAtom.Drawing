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
    /// <summary>Four floating-point values for each pixel.</summary>
    public const int BytesPerPixel = 4 * sizeof(float);

    // What is in it is written before anything reads it.
    private readonly Vector4[] _colors = GC.AllocateUninitializedArray<Vector4>(capacity);

    /// <summary>Gets the pixels that it has.</summary>
    public Rect32 Pixels { get; private set; }

    /// <summary>Gets for how many pixels it has memory.</summary>
    public int Capacity => _colors.Length;

    // Its place among the surfaces that have to come back, even if a pass stops halfway.
    internal int Index;

    /// <summary>Gets when a frame needed it.</summary>
    public FrameUse LastUse { get; private set; }

    /// <summary>Gets a row of pixels.</summary>
    /// <param name="y">The row. It is one of <see cref="Pixels"/>.</param>
    public Span<Vector4> GetRow(int y) => _colors.AsSpan((y - Pixels.Top) * Pixels.Width, Pixels.Width);

    /// <summary>Starts a picture. Its colors are what was there before, until they are written.</summary>
    /// <param name="pixels">The pixels, not more than <see cref="Capacity"/>.</param>
    /// <param name="use">The new value of <see cref="LastUse"/>.</param>
    public void Begin(Rect32 pixels, FrameUse use) => (Pixels, LastUse) = (pixels, use);
}

/// <summary>Gives the surfaces for the blurs of a frame, and keeps their memory for the next frames.</summary>
/// <param name="maxPixels">How many pixels the surfaces that are in use can have together.</param>
internal sealed class LightSurfaces(int maxPixels)
{
    // A surface that so many frames did not need goes.
    private const int MaxIdleFrames = 60;

    // A smaller surface is not worth one of its own. A smaller picture counts as so many pixels too, or a million of them would take far more than the limit.
    private const int MinCapacity = 1 << 12;

    /// <summary>For how many of the largest surfaces there is room. A step of a blur needs two.</summary>
    public const int LargestInUse = 2;

    private UnsafeList<LightSurface> _free = new();
    private UnsafeList<LightSurface> _rented = new();
    private long _usedPixels;

    // For how many pixels all surfaces have memory, with the ones that are in use.
    private long _capacity;
    private FrameClock _clock;

    /// <summary>Gets how many pixels one surface can have.</summary>
    public int MaxPixelsOfOne { get; } = maxPixels / LargestInUse;

    /// <summary>
    /// Gets for how many pixels all surfaces have memory. This is a quarter more than there can be in use at most, because each one can be a little too large.
    /// </summary>
    public long Capacity => _capacity;

    /// <summary>
    /// Gets or sets how many pixels can be in use, until the next frame begins. A picture with a limit leaves some of them for others: see <see cref="PictureReserve"/>.
    /// </summary>
    public long MaxUsedPixels { get; set; } = maxPixels;

    /// <summary>Gets for how many pixels the surfaces count that are in use.</summary>
    public long UsedPixels => _usedPixels;

    /// <summary>Gets for how many pixels the frame has got surfaces, also the ones that came back.</summary>
    public long RentedPixels { get; private set; }

    /// <summary>Begins a frame. Old surfaces leave the pool.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void Begin(FrameExtent extent = FrameExtent.Complete)
    {
        EndFrame();
        _clock.Begin(extent);
        (_usedPixels, _capacity, MaxUsedPixels, RentedPixels) = (0, 0, maxPixels, 0);
        for (var i = _free.Count - 1; i >= 0; i--)
        {
            if (_clock.IsOld(_free[i].LastUse, MaxIdleFrames))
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
        if ((long)pixels.Width * pixels.Height > MaxPixelsOfOne || _usedPixels + count > MaxUsedPixels)
        {
            return null;
        }
        _usedPixels += count;
        RentedPixels += count;

        // Only one of the same size. A larger one stays free: a finished blur is small, but it keeps its surface until the frame ends. And it does not
        // matter which one it is, so a frame that is drawn again finds as many as it needs, whatever the frames between have taken and left.
        var capacity = GetCapacity((int)count);
        LightSurface? surface = null;
        for (var i = 0; i < _free.Count && surface is null; i++)
        {
            if (_free[i].Capacity == capacity)
            {
                surface = _free[i];
                RemoveFree(i);
            }
        }
        surface ??= Create(capacity);
        surface.Index = _rented.Count;
        _rented.Add(surface);
        surface.Begin(pixels, _clock.Use(surface.LastUse));
        return surface;
    }

    // There are four sizes from each power of two to the next one, so a picture can also grow a little in each frame.
    private static int GetCapacity(int count)
    {
        var step = 1 << (BitOperations.Log2((uint)count) - 2);
        return (count + step - 1) & -step;
    }

    /// <summary>Takes a surface back.</summary>
    public void Return(LightSurface surface)
    {
        var last = _rented.RemoveLast();
        if (last != surface)
        {
            last.Index = surface.Index;
            _rented[last.Index] = last;
        }
        _usedPixels -= GetCount(surface.Pixels);
        _free.Add(surface);
    }

    /// <summary>Returns the surfaces of passes interrupted before they could give their result to the frame.</summary>
    public void EndFrame()
    {
        while (_rented.Count > 0)
        {
            Return(_rented[_rented.Count - 1]);
        }
    }

    /// <summary>Gets for how many pixels a surface counts.</summary>
    /// <param name="pixels">Its pixels.</param>
    public static long GetCount(Rect32 pixels) => Math.Max((long)pixels.Width * pixels.Height, MinCapacity);

    private LightSurface Create(int capacity)
    {
        TrimTo(maxPixels - capacity);
        _capacity += capacity;
        return new(capacity);
    }

    /// <summary>Frees spare surfaces until the remaining capacity fits or all surfaces are in use.</summary>
    public void TrimTo(long pixels)
    {
        // The ones that nobody needed for the longest time go first.
        while (_capacity > pixels && _free.Count > 0)
        {
            var oldest = 0;
            for (var i = 1; i < _free.Count; i++)
            {
                oldest = _free[i].LastUse.Frame < _free[oldest].LastUse.Frame ? i : oldest;
            }
            _capacity -= _free[oldest].Capacity;
            RemoveFree(oldest);
        }
    }

    private void RemoveFree(int index)
    {
        _free[index] = _free[_free.Count - 1];
        _free.RemoveLast();
    }
}
