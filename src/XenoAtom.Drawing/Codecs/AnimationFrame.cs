// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs;

/// <summary>A frame of an animation: the area that it changes, and what happens to this area before the next frame.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct AnimationFrame
{
    /// <summary>The area. A damaged file can have one that is not inside of the image.</summary>
    public Rect32 Area;

    public TimeSpan Duration;

    public FrameDisposal Disposal;

    /// <summary>Whether each pixel of the area is replaced, so that nothing of the frames before can be seen through it.</summary>
    public bool ReplacesArea;

    /// <summary>Whether all of the frame has arrived.</summary>
    public bool IsComplete;

    /// <summary>The last frame until this one that needs no earlier one.</summary>
    public int Start;
}
