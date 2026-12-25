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
    }
}
