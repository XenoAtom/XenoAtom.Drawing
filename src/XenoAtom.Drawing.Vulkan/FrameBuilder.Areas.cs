// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// Large rectangles of whole pixels that are blended and have a gradient, a shadow, an image or a layer as their paint. On an Apple M4 Pro, the
// shader for shapes takes 1.2 to 3 times as long for each of their pixels as one that only has the paint. But another pipeline is another draw call, so it
// is not for small ones. It is not for one color either, where a GPU of NVIDIA or AMD saves less than a microsecond.
internal sealed partial class FrameBuilder
{
    /// <summary>How many pixels a rectangle needs, so that the time of another draw call is worth it.</summary>
    internal const int DefaultMinAreaPixels = 512 * 512;

    /// <summary>Overrides the minimum area for a separate draw call. By default shadows use a lower limit than other paints.</summary>
    public long? MinAreaPixels { get; set; }

    // Whether what comes next already has a pipeline of its own.
    private bool _isBlended;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsLarge(Rect32 pixels, int defaultLimit = DefaultMinAreaPixels) => (long)pixels.Width * pixels.Height >= (MinAreaPixels ?? defaultLimit);

    // Whether the pixels are blended, and either complete or not visible. A part of a frame decides as the complete one, with all pixels of the clip: another
    // shader could round the last bit of a color in another way. But where nothing is drawn, there is no draw call.
    private bool CanBeLargeArea(Rect32 pixels, int draw, bool isOpaque, int clip, int defaultLimit = DefaultMinAreaPixels)
    {
        if (!(Draws[draw].Color.W < 0) || (_hasDepth && isOpaque) || _isSeamless || _isBlended || HasTiles(clip))
        {
            return false;
        }
        ref readonly var state = ref _clips.UnsafeGetRefAt(clip);
        var visible = Rect32.Intersect(pixels, state.Pixels);
        return IsLarge(visible, defaultLimit) && state.Solid.Contains(visible) && visible.IntersectsWith(state.Drawn);
    }

    // Gives the last draw, which only has this rectangle, the pipeline for whole pixels.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLargeArea(Rect32 pixels, bool isOpaque, int clip)
    {
        if (CanBeLargeArea(pixels, Draws.Count - 1, isOpaque, clip))
        {
            Layers.AddUse(new() { Mode = BlendMode.SourceOver, Way = BlendWay.Area, FirstDraw = Draws.Count - 1, EndDraw = Draws.Count, Pixels = pixels, Group = Layers.AddGroup() });
        }
    }
}
