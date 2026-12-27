// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// An image that a picture can draw: a <see cref="Bitmap"/>, a <see cref="WritableBitmap"/>, an <see cref="ImageSlot"/>, a <see cref="PictureImage"/>, or
/// a <see cref="DrawingSurface.View"/>, a <see cref="SurfaceSnapshot"/> or one that a renderer offers.
/// </summary>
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

    /// <summary>Gets which numbers its pixels can have.</summary>
    internal abstract ImageColors Colors { get; }

    /// <summary>Gets whether its pixels can change, or the table of the frame, <see cref="FrameSlots"/>, knows more of it.</summary>
    internal virtual bool IsLive => true;

    /// <summary>Gets whether the pixels drawn for this image can depend on the display headroom of the frame.</summary>
    internal virtual bool DependsOnHeadroom => false;

    /// <summary>Gets whether it only shows another image, as an <see cref="ImageSlot"/> does. A frame reads it once, with <see cref="ReadSlot"/>.</summary>
    internal virtual bool IsSlot => false;

    /// <summary>
    /// Gets whether a renderer can keep a picture with this image in it as pixels, until a comparison finds a change. This is not so for what another program or
    /// the application draws with the GPU: its pixels are the ones of the moment when the GPU comes to it.
    /// </summary>
    internal virtual bool CanBeKept => true;

    /// <summary>Gets a rectangle around all pixels that can have changed.</summary>
    /// <param name="revision">The number that this method gave the last time, or 0. It gets the one of the pixels as they are now.</param>
    internal virtual Rect32 GetChangesSince(ref long revision) => new(Point32.Zero, Size);

    /// <summary>
    /// Gets what it shows now, for a frame. Only for one that <see cref="IsSlot"/>. Nobody asks the content while the slot is locked, because it can be a slot
    /// that has this one.
    /// </summary>
    internal virtual SlotState ReadSlot() => throw new NotSupportedException($"A {GetType().Name} is not a slot.");

    /// <summary>
    /// Says that a frame does not need this image any more, once for each <see cref="ReadSlot"/> that gave it as the content. An image that takes turns with
    /// others in a slot can be written again when nobody reads it. A <see cref="RedrawHistory"/> that the garbage collector takes never says it.
    /// </summary>
    internal virtual void EndRead()
    {
    }

    /// <summary>Gets what a renderer draws, stretched to <see cref="Size"/>, if it does not know this kind of image.</summary>
    internal virtual Bitmap? FallbackBitmap => null;
}
