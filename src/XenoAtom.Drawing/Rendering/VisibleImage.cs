// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>An image that <see cref="VisibleImages"/> has found, and how large it is drawn.</summary>
public readonly record struct VisibleImage
{
    internal VisibleImage(ImageSource image, SizeF64 size) => (Image, Size) = (image, size);

    /// <summary>Gets the image that the picture draws. For an <see cref="ImageSlot"/>, this is the slot itself, also while it is empty.</summary>
    public ImageSource Image { get; }

    /// <summary>
    /// Gets how many pixels of the target the whole image is wide and high, also if only a part of it is drawn: the lengths of its two sides, which can be
    /// turned. It is 0 if a matrix leaves nothing of a side, and infinite if a number is too large.
    /// </summary>
    public SizeF64 Size { get; }
}
