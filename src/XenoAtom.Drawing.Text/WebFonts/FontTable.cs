// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>A table of a font file.</summary>
internal struct FontTable
{
    /// <summary>Four letters, such as <c>glyf</c>.</summary>
    public uint Tag;

    /// <summary>Where the table starts, in bytes. What it counts from depends on who has the table.</summary>
    public int Start;

    /// <summary>The number of bytes, without the zeros behind them.</summary>
    public int Length;
}
