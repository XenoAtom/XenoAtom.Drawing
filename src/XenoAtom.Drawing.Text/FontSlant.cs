// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Whether the letters of a font lean.</summary>
public enum FontSlant
{
    /// <summary>They stand.</summary>
    Upright,

    /// <summary>They lean and have forms of their own, as in handwriting.</summary>
    Italic,

    /// <summary>They lean and have the forms of the upright letters. <see cref="FontStyle.ObliqueDegrees"/> says how much.</summary>
    Oblique,
}
