// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A buffer of edges or a texture of coverage. A recording can still read it after a change of page.</summary>
internal abstract class TilePage(int capacity) : IDisposable
{
    public readonly int Capacity = capacity;
    public ReaderList Readers = new();
    public FrameUse LastUse;

    public abstract void Dispose();

    // A small request can be one step of a zoom. Age each spare separately, so a sequence
    // of small replacements neither drops the large pages immediately nor keeps them forever.
    public static void BeginFrame<T>(List<T> pages, T current, ref FrameClock clock, FrameExtent extent) where T : TilePage
    {
        clock.Begin(extent);
        current.LastUse = clock.Use(current.LastUse);
        for (var i = pages.Count - 1; i >= 0; i--)
        {
            var page = pages[i];
            // A spare has already been replaced in the frame that last used it.
            if (clock.IsOld(page.LastUse, ListUse.FrameCount - 1))
            {
                page.Dispose();
                pages.RemoveAt(i);
            }
        }
    }

    /// <summary>Takes the smallest spare that fits and leaves room for the current page.</summary>
    public static T? Take<T>(List<T> pages, int capacity, int maxSpares) where T : TilePage
    {
        var best = -1;
        var largest = (long)capacity * ListUse.MaxTimesTooLarge;
        for (var i = 0; i < pages.Count; i++)
        {
            var page = pages[i];
            if (page.Capacity >= capacity && page.Capacity <= largest && !page.Readers.HasAny())
            {
                best = i;
                largest = page.Capacity;
            }
        }
        if (best >= 0)
        {
            var result = pages[best];
            pages.RemoveAt(best);
            return result;
        }
        // A page goes to the end of the list when it stops being current.
        if (pages.Count == maxSpares)
        {
            pages[0].Dispose();
            pages.RemoveAt(0);
        }
        return null;
    }

    /// <summary>Frees the oldest spares first and returns how many bytes remain to free.</summary>
    public static long Release<T>(List<T> pages, long bytes, long itemSize) where T : TilePage
    {
        while (bytes > 0 && pages.Count > 0)
        {
            bytes -= pages[0].Capacity * itemSize;
            pages[0].Dispose();
            pages.RemoveAt(0);
        }
        return bytes;
    }
}
