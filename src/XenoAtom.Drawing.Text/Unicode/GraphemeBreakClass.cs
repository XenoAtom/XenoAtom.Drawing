// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The property <c>Grapheme_Cluster_Break</c> of UAX #29.</summary>
internal enum GraphemeBreakClass : byte
{
    /// <summary>All others.</summary>
    Other,

    /// <summary>Carriage return.</summary>
    CR,

    /// <summary>Line feed.</summary>
    LF,

    /// <summary>Control characters and line separators.</summary>
    Control,

    /// <summary>Marks and other characters that extend a cluster.</summary>
    Extend,

    /// <summary>Zero width joiner.</summary>
    ZWJ,

    /// <summary>Half of a flag.</summary>
    RegionalIndicator,

    /// <summary>Characters that belong to what follows.</summary>
    Prepend,

    /// <summary>Marks with a width of their own.</summary>
    SpacingMark,

    /// <summary>Leading Hangul consonant.</summary>
    L,

    /// <summary>Hangul vowel.</summary>
    V,

    /// <summary>Trailing Hangul consonant.</summary>
    T,

    /// <summary>Hangul syllable without a trailing consonant.</summary>
    LV,

    /// <summary>Hangul syllable with a trailing consonant.</summary>
    LVT,
}
