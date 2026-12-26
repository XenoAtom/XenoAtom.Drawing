// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a <see cref="BitmapOrientation"/> does with an image.</summary>
public static class BitmapOrientationExtensions
{
    extension(BitmapOrientation orientation)
    {
        /// <summary>Gets whether rows become columns, so that width and height are exchanged.</summary>
        public bool IsTransposed => orientation is >= BitmapOrientation.Transpose and <= BitmapOrientation.Rotate270;

        /// <summary>Gets the size of the upright image.</summary>
        /// <param name="storedSize">The size of the stored pixels.</param>
        public Size32 Turn(Size32 storedSize) => orientation.IsTransposed ? new(storedSize.Height, storedSize.Width) : storedSize;

        /// <summary>Gets the size of the upright image for one that is not in pixels, or numbers for both of its directions.</summary>
        internal SizeF64 Turn(SizeF64 storedSize) => orientation.IsTransposed ? new(storedSize.Height, storedSize.Width) : storedSize;

        /// <summary>Gets where an area of the stored pixels is in the upright image.</summary>
        internal Rect32 Turn(Rect32 area, Size32 storedSize)
        {
            var (left, top, right, bottom) = (area.Left, area.Top, area.Right, area.Bottom);
            if (orientation is BitmapOrientation.MirrorHorizontal or BitmapOrientation.Rotate180 or BitmapOrientation.Transverse or BitmapOrientation.Rotate270)
            {
                (left, right) = (storedSize.Width - right, storedSize.Width - left);
            }
            if (orientation is BitmapOrientation.Rotate180 or BitmapOrientation.MirrorVertical or BitmapOrientation.Rotate90 or BitmapOrientation.Transverse)
            {
                (top, bottom) = (storedSize.Height - bottom, storedSize.Height - top);
            }
            return orientation.IsTransposed ? new(top, left, bottom, right) : new(left, top, right, bottom);
        }
    }
}
