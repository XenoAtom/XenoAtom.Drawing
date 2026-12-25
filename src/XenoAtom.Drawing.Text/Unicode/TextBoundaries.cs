// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>What is at a place of a text: before a UTF-16 unit, or at the end.</summary>
[Flags]
internal enum TextBoundaries : byte
{
    /// <summary>The place is inside of a cluster.</summary>
    None = 0,

    /// <summary>Between two extended grapheme clusters: a caret can stand here.</summary>
    Cluster = 1,

    /// <summary>Between two words, or a word and what is around it.</summary>
    Word = 2,

    /// <summary>A line may end here.</summary>
    Line = 4,

    /// <summary>A line must end here. <see cref="Line"/> is set too.</summary>
    MandatoryLine = 8,
}
