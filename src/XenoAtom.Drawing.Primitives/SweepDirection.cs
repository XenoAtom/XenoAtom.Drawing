// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The way around an ellipse, as it looks on a screen, where y grows to the bottom.</summary>
public enum SweepDirection : byte
{
    /// <summary>To the left, against the hands of a clock. This is the flag <c>sweep</c> 0 of SVG.</summary>
    Counterclockwise,

    /// <summary>To the right, like the hands of a clock. This is the flag <c>sweep</c> 1 of SVG.</summary>
    Clockwise,
}
