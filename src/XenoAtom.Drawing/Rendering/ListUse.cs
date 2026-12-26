// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>
/// Finds out when the lists of an object are much larger than what its frames need, because an earlier frame was huge. The object then makes new
/// ones, which only get as large as the next frames need them.
/// </summary>
/// <remarks>
/// A picture that changes between large and small every second keeps its lists, so that it does not allocate them again and again. The last complete frame
/// always counts, and so does the last large one after it: a window can draw only small areas for hours, and then everything again. See <see cref="FrameClock"/>.
/// </remarks>
internal struct ListUse
{
    /// <summary>How many frames must have needed much less. With 60 frames in a second, these are 2 seconds.</summary>
    public const int FrameCount = 120;

    /// <summary>Lists with fewer bytes stay as they are.</summary>
    public const long LargeSize = 1 << 20;

    /// <summary>How many times larger than needed something can be before it goes.</summary>
    public const int MaxTimesTooLarge = 4;

    private long _size; // What the largest frame had since the lists are new. They keep the room for it.
    private long _used; // The same for the last frames
    private long _complete; // What the last complete frame had
    private long _large; // The same for the last one that was at least large
    private int _frame;

    /// <summary>Says that a frame is over.</summary>
    /// <param name="size">The bytes that it had in the lists, about.</param>
    /// <param name="extent">How much of its target it has drawn.</param>
    /// <returns>Whether to make new lists before the next frame. If so, the next calls are about the new ones.</returns>
    public bool EndFrame(long size, FrameExtent extent = FrameExtent.Complete)
    {
        _used = Math.Max(_used, size);
        _large = extent == FrameExtent.Small ? _large : size;
        _complete = extent == FrameExtent.Complete ? size : _complete;
        if (++_frame < FrameCount)
        {
            return false;
        }
        _used = Math.Max(_used, Math.Max(_complete, _large));
        var areTooLarge = _size >= LargeSize && _used < _size / MaxTimesTooLarge;
        _size = areTooLarge ? _used : Math.Max(_size, _used);
        (_used, _frame) = (0, 0);
        return areTooLarge;
    }

    /// <summary>Moves what is in a list to one that is just large enough.</summary>
    public static void Shrink<T>(ref UnsafeList<T> list)
    {
        var result = new UnsafeList<T>(list.Count);
        result.UnsafeSetCount(list.Count);
        list.AsSpan().CopyTo(result.AsSpan());
        list = result;
    }
}
