// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>The direction of a paragraph. The words inside always have the direction of their script.</summary>
public enum TextDirection
{
    /// <summary>Each paragraph has the direction of its first letter. Without letters, it goes from left to right.</summary>
    Automatic,

    /// <summary>From left to right.</summary>
    LeftToRight,

    /// <summary>From right to left.</summary>
    RightToLeft,
}
