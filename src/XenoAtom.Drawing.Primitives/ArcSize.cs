// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Which of the two ways around an ellipse an arc takes, as in SVG.</summary>
public enum ArcSize : byte
{
    /// <summary>The shorter way, at most half of the ellipse. This is the flag <c>large-arc</c> 0 of SVG.</summary>
    Small,

    /// <summary>The longer way, at least half of the ellipse. This is the flag <c>large-arc</c> 1 of SVG.</summary>
    Large,
}
