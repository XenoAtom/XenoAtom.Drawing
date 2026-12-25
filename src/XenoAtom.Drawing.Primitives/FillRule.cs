// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Decides which points are inside of a path when its contours overlap, or cross themselves.</summary>
/// <remarks>
/// Both rules look at the winding number of a point: how many times the contours turn around it, where turns in the other direction count
/// backwards.
/// </remarks>
public enum FillRule
{
    /// <summary>A point is inside if its winding number is not zero. A hole needs a contour in the other direction.</summary>
    NonZero,

    /// <summary>A point is inside if its winding number is odd. Every contour in another one is a hole, whatever its direction.</summary>
    EvenOdd,
}
