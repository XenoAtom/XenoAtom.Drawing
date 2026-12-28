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
    /// <summary>How many consecutive frames must have needed much less. At 60 frames per second this is ten seconds.</summary>
    public const int FrameCount = 600;

    /// <summary>Lists with fewer bytes stay as they are.</summary>
    public const long LargeSize = 1 << 20;

    /// <summary>How many times larger than needed something can be before it goes.</summary>
    public const int MaxTimesTooLarge = 4;

    private long _size; // What the largest frame had since the lists are new. They keep the room for it.
    private long _complete; // What the last complete frame had
    private long _large; // The same for the last one that was at least large
    private int _quietFrames;

    /// <summary>Says that a frame is over.</summary>
    /// <param name="size">The bytes that it had in the lists, about.</param>
    /// <param name="extent">How much of its target it has drawn.</param>
    /// <param name="maxTimesTooLarge">How many times larger than the recent use the lists can be.</param>
    /// <returns>Whether to make new lists before the next frame. If so, the next calls are about the new ones.</returns>
    public bool EndFrame(long size, FrameExtent extent = FrameExtent.Complete, int maxTimesTooLarge = MaxTimesTooLarge)
    {
        _large = extent == FrameExtent.Small ? _large : size;
        _complete = extent == FrameExtent.Complete ? size : _complete;
        _size = Math.Max(_size, size);
        var needed = Math.Max(size, Math.Max(_complete, _large));
        if (_size < LargeSize || needed >= _size / maxTimesTooLarge)
        {
            _quietFrames = 0;
            return false;
        }
        if (++_quietFrames < FrameCount)
        {
            return false;
        }
        // The replacement starts with its own sizes. Nothing it has discarded counts again.
        this = default;
        return true;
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
