// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a <see cref="BitmapDecoder"/> knows about one frame of a file.</summary>
public readonly record struct BitmapFrameInfo
{
    /// <summary>Gets how long the frame is shown, exactly as the file says it.</summary>
    /// <value>The default is 0, also for an image that does not move. Animations have it too, and browsers show such a frame for some time.</value>
    public TimeSpan Duration { get; init; }

    /// <summary>Gets whether all of the frame has arrived, so that decoding it again gives nothing new.</summary>
    /// <value>The default is <c>false</c>.</value>
    public bool IsComplete { get; init; }

    /// <summary>
    /// Gets whether the frame changes only a part of the ones before it. To decode it out of order takes longer then: the decoder begins at the last
    /// frame that needs no other one.
    /// </summary>
    /// <value>The default is <c>false</c>.</value>
    public bool NeedsEarlierFrames { get; init; }
}
