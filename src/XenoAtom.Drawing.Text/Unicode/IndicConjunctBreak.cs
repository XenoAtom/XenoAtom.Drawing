// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The property <c>Indic_Conjunct_Break</c>, which rule GB9c of UAX #29 uses.</summary>
internal enum IndicConjunctBreak : byte
{
    /// <summary>All others.</summary>
    None,

    /// <summary>A sign that joins two consonants.</summary>
    Linker,

    /// <summary>A consonant.</summary>
    Consonant,

    /// <summary>A mark that can stand between a linker and a consonant.</summary>
    Extend,
}
