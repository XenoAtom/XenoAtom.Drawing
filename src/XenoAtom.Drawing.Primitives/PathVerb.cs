// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a path does next, and how many of its points that takes.</summary>
/// <remarks>Every contour starts with <see cref="Move"/>. After <see cref="Close"/>, there is a new contour or nothing.</remarks>
public enum PathVerb : byte
{
    /// <summary>Starts a contour. It takes one point: the start.</summary>
    Move,

    /// <summary>A line from the last point. It takes one point: the end.</summary>
    Line,

    /// <summary>A quadratic Bézier curve from the last point. It takes two points: the control point and the end.</summary>
    Quadratic,

    /// <summary>A cubic Bézier curve from the last point. It takes three points: the two control points and the end.</summary>
    Cubic,

    /// <summary>Goes back to the start of the contour in a straight line, and joins both. It takes no point.</summary>
    Close,
}
