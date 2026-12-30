// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A picture that something reads with its neighbors, such as a blur: a rectangle of pixels with floats, multiplied by their alpha.</summary>
/// <remarks>It comes from a <see cref="LightSurfaces"/>, and goes back to it.</remarks>
internal sealed class LightSurface
{
    /// <summary>Four floating-point values for each pixel.</summary>
    public const int BytesPerPixel = 4 * sizeof(float);

    private Vector4[] _colors = [];
    private int _origin;

    /// <summary>Gets the pixels that it has.</summary>
    public Rect32 Pixels { get; private set; }

    // Its place among the surfaces that have to come back, even if a pass stops halfway.
    internal int Index;

    /// <summary>Gets the start of its pixels in the shared array.</summary>
    public int Start { get; private set; }

    /// <summary>Gets a row of pixels. The row is valid until the next rental.</summary>
    /// <param name="y">The row. It is one of <see cref="Pixels"/>.</param>
    public Span<Vector4> GetRow(int y) => _colors.AsSpan(unchecked(_origin + y * Pixels.Width), Pixels.Width);

    /// <summary>Starts a picture. Its colors are what was there before, until they are written.</summary>
    public void Begin(Rect32 pixels, Vector4[] colors, int start)
    {
        (Pixels, _colors, Start) = (pixels, colors, start);
        _origin = unchecked(start - pixels.Top * pixels.Width);
    }

    /// <summary>Moves the picture between passes. Its new place can overlap the old one.</summary>
    public void Move(Vector4[] colors, int start, int index)
    {
        Index = index;
        if (colors != _colors || start != Start)
        {
            _colors.AsSpan(Start, Pixels.Width * Pixels.Height).CopyTo(colors.AsSpan(start));
            Begin(Pixels, colors, start);
        }
    }
}

/// <summary>Shares the pixels of blurs, filters and planes between all sizes of pictures.</summary>
/// <param name="maxPixels">How many pixels the surfaces that are in use can have together.</param>
/// <param name="budget">How many pixels to keep after the frame, or null for the full array.</param>
internal sealed class LightSurfaces(int maxPixels, long? budget = null)
{
    // A million tiny pictures would take far more than the limit if only their pixels counted.
    private const int MinCapacity = 1 << 12;

    // When all effects disappear, there is no smaller picture to suggest a zoom.
    private const int UnusedFrameCount = 120;

    /// <summary>For how many of the largest surfaces there is room. A step of a blur needs two.</summary>
    public const int LargestInUse = 2;

    private Vector4[] _colors = [];
    private UnsafeList<(int Start, int End)> _free = new();
    private UnsafeList<LightSurface> _surfaces = new();
    private int _rented; // The first ones are in use. The rest can take any size.
    private int _lastReturn;
    private int _peak;
    private int _previousPeak;
    private int _complete;
    private int _large;
    private int _quietFrames;
    private int _quietPeak;
    private int _unusedFrames;
    private FrameExtent? _extent;
    private readonly int _budget = (int)Math.Min(budget ?? maxPixels, maxPixels);

    /// <summary>Gets how many pixels one surface can have.</summary>
    public int MaxPixelsOfOne { get; } = maxPixels / LargestInUse;

    /// <summary>Gets for how many pixels all surfaces have memory, including those in use.</summary>
    public long Capacity => _colors.Length;

    /// <summary>Gets how often the memory was thrown out, or replaced by less.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>
    /// Gets or sets how many pixels can be in use, until the next frame begins. A picture with a limit leaves some of them for others: see <see cref="PictureReserve"/>.
    /// </summary>
    public long MaxUsedPixels { get; set; } = maxPixels;

    /// <summary>Gets for how many pixels the surfaces count that are in use.</summary>
    public long UsedPixels { get; private set; }

    /// <summary>Gets for how many pixels the frame has got surfaces, also the ones that came back.</summary>
    public long RentedPixels { get; private set; }

    /// <summary>Counts the passes drawn in private worker buffers instead of rented surfaces.</summary>
    public void CountScratchPixels(long pixels) => RentedPixels += pixels;

    /// <summary>Begins a frame.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void Begin(FrameExtent extent = FrameExtent.Complete)
    {
        EndFrame();
        (_extent, _previousPeak, _peak, MaxUsedPixels, RentedPixels) = (extent, _peak, 0, maxPixels, 0);
    }

    /// <summary>Gets a surface, or null if there is no place for it. This only depends on the ones that are in use, and not on earlier frames.</summary>
    /// <param name="pixels">Its pixels. There is at least one.</param>
    public LightSurface? TryRent(Rect32 pixels)
    {
        var count = GetCount(pixels);
        if ((long)pixels.Width * pixels.Height > MaxPixelsOfOne || UsedPixels + count > MaxUsedPixels)
        {
            return null;
        }
        var start = Take((int)count);
        if (_rented == _surfaces.Count)
        {
            _surfaces.Add(new());
        }
        var surface = _surfaces[_rented];
        surface.Index = _rented++;
        surface.Begin(pixels, _colors, start);
        UsedPixels += count;
        RentedPixels += count;
        _peak = Math.Max(_peak, (int)UsedPixels);
        return surface;
    }

    private int Take(int count)
    {
        for (var i = 0; i < _free.Count; i++)
        {
            var (start, end) = _free[i];
            if (end - start < count)
            {
                continue;
            }
            if (end - start == count)
            {
                _free.RemoveAt(i);
            }
            else
            {
                _free[i] = (start + count, end);
            }
            return start;
        }
        return Pack(count);
    }

    // Between passes no thread holds a row. If the gaps together are large enough, close them in place.
    // A graph can replace many small inputs in turn with slightly larger outputs. Leave the gap near
    // the last input that came back, so the next one can join it without moving all the pictures after it.
    private int Pack(int count)
    {
        var needed = (int)UsedPixels + count;
        var colors = _colors;
        var split = _lastReturn;
        if (needed > colors.Length)
        {
            // Leave room for a change of scale. From 128 MB on, copying the live pictures is
            // expensive, so double the space to reach the limit in at most two more steps.
            var growth = colors.Length >= CellLimits.DefaultSurfacePixels / 4 ? colors.Length : colors.Length / 2;
            var capacity = Math.Max(needed + needed / 8, colors.Length + growth);
            var limit = needed <= _budget ? _budget : maxPixels;
            // If the budget dropped the array, get enough for the previous frame at once.
            colors = GC.AllocateUninitializedArray<Vector4>(Math.Max(_previousPeak, Math.Min(capacity, limit)));
            split = colors.Length;
            // At most one gap before each picture and one after the last. A different order of
            // returns in the next frame needs no more space.
            _free.Capacity = colors.Length / MinCapacity + 1;
        }
        var live = _surfaces.AsSpan()[.._rented];
        var order = new ByStart();
        live.SortByRef(in order);
        // Pack towards each end, outermost picture first. No move overwrites a picture yet to move.
        int left = 0, right = colors.Length;
        var i = 0;
        for (; i < live.Length && live[i].Start < split; i++)
        {
            var surface = live[i];
            surface.Move(colors, left, i);
            left += (int)GetCount(surface.Pixels);
        }
        for (var j = live.Length - 1; j >= i; j--)
        {
            var surface = live[j];
            right -= (int)GetCount(surface.Pixels);
            surface.Move(colors, right, j);
        }
        _colors = colors;
        ResetFreeSpace(left + count, right);
        return left;
    }

    private void ResetFreeSpace(int start, int end)
    {
        _free.Clear();
        if (start < end)
        {
            _free.Add((start, end));
        }
    }

    private readonly struct ByStart : IComparerByRef<LightSurface>
    {
        public bool LessThan(in LightSurface left, in LightSurface right) => left.Start < right.Start;
    }

    /// <summary>Takes a surface back. Adjacent gaps form one place for the next picture.</summary>
    public void Return(LightSurface surface)
    {
        var last = _surfaces[--_rented];
        last.Index = surface.Index;
        _surfaces[last.Index] = last;
        _surfaces[_rented] = surface;

        var count = (int)GetCount(surface.Pixels);
        UsedPixels -= count;
        int start = surface.Start, end = start + count;
        _lastReturn = start;
        surface.Begin(default, [], 0);
        var i = 0;
        while (i < _free.Count && _free[i].End < start)
        {
            i++;
        }
        if (i < _free.Count && _free[i].End == start)
        {
            start = _free[i].Start;
            _free.RemoveAt(i);
        }
        if (i < _free.Count && _free[i].Start == end)
        {
            _free[i] = (start, _free[i].End);
        }
        else
        {
            _free.Insert(i, (start, end));
        }
    }

    /// <summary>Returns the surfaces of passes interrupted before they could give their result to the frame.</summary>
    public void EndFrame(bool interrupted = false)
    {
        while (_rented > 0)
        {
            Return(_surfaces[_rented - 1]);
        }
        if (_extent is not { } extent)
        {
            return;
        }
        _extent = null;
        if (Capacity > _budget)
        {
            Shrink(0);
            return;
        }
        if (interrupted)
        {
            return;
        }
        // A caret can blink for hours. Keep the last complete frame and the last large area after it.
        _complete = extent == FrameExtent.Complete ? _peak : _complete;
        _large = extent == FrameExtent.Small ? _large : _peak;
        var needed = Math.Max(_peak, Math.Max(_complete, _large));
        if (needed * ListUse.MaxTimesTooLarge >= Capacity)
        {
            (_quietFrames, _quietPeak, _unusedFrames) = (0, 0, 0);
            return;
        }
        _unusedFrames = needed == 0 ? _unusedFrames + 1 : 0;
        if (_unusedFrames == UnusedFrameCount)
        {
            Shrink(0);
            return;
        }
        _quietPeak = Math.Max(_quietPeak, needed);
        if (++_quietFrames == ListUse.FrameCount)
        {
            // Nothing is live. No pixels need copying.
            Shrink(_quietPeak);
        }
    }

    /// <summary>Gets for how many pixels a surface counts.</summary>
    /// <param name="pixels">Its pixels.</param>
    public static long GetCount(Rect32 pixels) => Math.Max((long)pixels.Width * pixels.Height, MinCapacity);

    private void Shrink(int pixels)
    {
        RemovedCount += Capacity > 0 ? 1 : 0;
        _colors = pixels == 0 ? [] : GC.AllocateUninitializedArray<Vector4>(pixels);
        ResetFreeSpace(0, pixels);
        (_quietFrames, _quietPeak) = (0, 0);
        if (pixels == 0)
        {
            _unusedFrames = 0;
        }
    }
}
