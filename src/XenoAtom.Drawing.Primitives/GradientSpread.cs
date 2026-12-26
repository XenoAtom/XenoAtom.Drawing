// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a gradient does before its start and after its end.</summary>
public enum GradientSpread
{
    /// <summary>The first and the last color go on.</summary>
    Pad,

    /// <summary>The gradient starts again.</summary>
    Repeat,

    /// <summary>The gradient goes back and forth.</summary>
    Reflect,
}
