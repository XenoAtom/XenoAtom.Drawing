// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How much of its target a frame draws.</summary>
internal enum FrameExtent
{
    /// <summary>Less than a quarter, such as a caret, or a continued recording of any size. Neither says what the next frame needs.</summary>
    Small,

    /// <summary>At least a quarter, such as the part of a window that scrolls.</summary>
    Large,

    /// <summary>All pixels.</summary>
    Complete,
}

/// <summary>When something was used, as <see cref="FrameClock.Use"/> gives it. The default value is for something that no frame has used yet.</summary>
/// <remarks>Each path has one, so it is a single number for the processor. After 2^32 frames, the numbers begin again: only their differences count.</remarks>
/// <param name="frame">The last frame that used it.</param>
/// <param name="largeFrame">The value of <see cref="LargeFrame"/>.</param>
internal readonly struct FrameUse(uint frame, uint largeFrame)
{
    private readonly ulong _value = frame | ((ulong)largeFrame << 32);

    /// <summary>Gets the last frame that used it.</summary>
    public uint Frame => (uint)_value;

    /// <summary>
    /// Gets the last frame that used it and was at least large. If the last complete frame has used it, this is that one, because it counts for longer.
    /// </summary>
    public uint LargeFrame => (uint)(_value >> 32);
}

/// <summary>Counts the frames of something that keeps memory for the next ones, and says what is too old there.</summary>
/// <remarks>
/// A window often draws only small areas for some seconds, and then everything again. So what the last complete frame has used is never too old, and
/// neither is what the last large one after it has used: a part of a window can scroll again and again without a complete frame.
/// </remarks>
internal struct FrameClock
{
    // The last complete frame, and the last one that was at least large. The current one counts too.
    private uint _complete;
    private uint _large;

    // The same without the current frame, which has not used everything yet.
    private uint _completeBefore;
    private uint _largeBefore;

    // What each thing gets that a complete frame uses.
    private FrameUse _completeUse;

    /// <summary>Gets the number of the current frame. The first one has the number 1.</summary>
    public uint Frame { get; private set; }

    /// <summary>Gets how much of its target the current frame draws.</summary>
    public FrameExtent Extent { get; private set; }

    /// <summary>Gets whether a frame before this one drew at least a quarter of its target.</summary>
    public readonly bool HasPreviousLargeFrame => _largeBefore != 0;

    /// <summary>Begins a frame.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void Begin(FrameExtent extent)
    {
        Frame++;
        _completeUse = new(Frame, Frame);
        Extent = extent;
        (_completeBefore, _largeBefore) = (_complete, _large);
        _large = extent == FrameExtent.Small ? _large : Frame;
        _complete = extent == FrameExtent.Complete ? Frame : _complete;
    }

    /// <summary>Gets what to keep for something that the current frame uses.</summary>
    /// <param name="lastUse">What it had before.</param>
    public readonly FrameUse Use(FrameUse lastUse) => Extent == FrameExtent.Complete ? _completeUse : UseInArea(lastUse);

    private readonly FrameUse UseInArea(FrameUse lastUse)
        => new(Frame, Extent == FrameExtent.Small || (lastUse.LargeFrame == _complete && _complete > 0) ? lastUse.LargeFrame : Frame);

    /// <summary>Gets whether the last complete frame before this one, or the last large one after that, has used something.</summary>
    /// <param name="lastUse">What <see cref="Use"/> gave.</param>
    public readonly bool IsKept(FrameUse lastUse) => lastUse.LargeFrame > 0 && (lastUse.LargeFrame == _completeBefore || lastUse.LargeFrame == _largeBefore);

    /// <summary>Gets whether nothing has needed something for so long that it can go.</summary>
    /// <param name="lastUse">What <see cref="Use"/> gave.</param>
    /// <param name="maxAge">How many frames it stays without a use.</param>
    public readonly bool IsOld(FrameUse lastUse, int maxAge) => Frame - lastUse.Frame > (uint)maxAge && !IsKept(lastUse);

    /// <summary>Gets how much of a target an area is.</summary>
    /// <param name="area">The pixels to draw. All of them are in the target.</param>
    /// <param name="size">The size of the target.</param>
    public static FrameExtent GetExtent(in PixelArea area, Size32 size)
    {
        var pixels = 0L;
        for (var i = 0; i < area.Count; i++)
        {
            pixels += (long)area[i].Width * area[i].Height;
        }
        var all = (long)size.Width * size.Height;
        return pixels == all ? FrameExtent.Complete : pixels >= all / 4 ? FrameExtent.Large : FrameExtent.Small;
    }
}
