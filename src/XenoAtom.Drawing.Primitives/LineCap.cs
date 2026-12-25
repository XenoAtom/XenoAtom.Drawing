// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a stroke looks like at the ends of an open contour, and at the ends of each dash.</summary>
public enum LineCap : byte
{
    /// <summary>The stroke ends where the path ends. A contour without a length has no stroke.</summary>
    Butt,

    /// <summary>A half circle around the end. A contour without a length becomes a circle.</summary>
    Round,

    /// <summary>The stroke continues for half of its width. A contour without a length becomes a square.</summary>
    Square,
}
