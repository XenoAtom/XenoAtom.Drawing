// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>An image that a picture can draw: a <see cref="Bitmap"/>, a <see cref="WritableBitmap"/>, or one that a renderer offers.</summary>
public abstract class ImageSource
{
    private static long s_lastId;

    private protected ImageSource()
    {
    }

    /// <summary>Gets the width and the height in pixels. They never change.</summary>
    public abstract Size32 Size { get; }

    /// <summary>Gets a number that no other image has, also after this one is gone. A renderer finds its copy with it.</summary>
    internal long Id { get; } = Interlocked.Increment(ref s_lastId);

    /// <summary>Gets whether all pixels are opaque, so that nothing below them can be seen.</summary>
    internal abstract bool IsOpaque { get; }

    /// <summary>Gets whether a color can have numbers below 0 or above 1.</summary>
    internal abstract bool HasExtendedRange { get; }

    /// <summary>Gets whether its pixels can change.</summary>
    internal virtual bool IsLive => true;

    /// <summary>Gets a rectangle around all pixels that can have changed.</summary>
    /// <param name="revision">The number that this method gave the last time, or 0. It gets the one of the pixels as they are now.</param>
    internal virtual Rect32 GetChangesSince(ref long revision) => new(Point32.Zero, Size);

    /// <summary>Gets what a renderer draws, stretched to <see cref="Size"/>, if it does not know this kind of image.</summary>
    internal virtual Bitmap? FallbackBitmap => null;
}
