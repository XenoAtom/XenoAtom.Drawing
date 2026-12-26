// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>What the property <c>Joining_Type</c> says about a neighbor of an Arabic letter, or of a letter of another script that joins.</summary>
internal enum JoiningKind : byte
{
    /// <summary>It does not join, such as a space or U+200C (<c>U</c>).</summary>
    None,

    /// <summary>Letters join over it, such as marks and U+200E (<c>T</c>).</summary>
    Transparent,

    /// <summary>It joins on one side or on both, such as most letters and U+200D (<c>L</c>, <c>R</c>, <c>D</c> and <c>C</c>).</summary>
    Joins,
}
