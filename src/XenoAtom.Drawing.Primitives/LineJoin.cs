// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a stroke looks like where two segments of a path meet.</summary>
public enum LineJoin : byte
{
    /// <summary>The outer edges continue until they meet. Where that is too far away, see <see cref="Stroke.MiterLimit"/>, the join is a <see cref="Bevel"/>.</summary>
    Miter,

    /// <summary>A circle around the point.</summary>
    Round,

    /// <summary>A straight line from one outer edge to the other.</summary>
    Bevel,
}
