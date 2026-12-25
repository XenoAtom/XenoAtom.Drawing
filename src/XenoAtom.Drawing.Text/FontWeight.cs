// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>How bold a font is, from 1 to 1000. The names are those of the usual steps, and a cast gives a weight between them.</summary>
public enum FontWeight
{
    /// <summary>100, the thinnest usual weight.</summary>
    Thin = 100,

    /// <summary>200.</summary>
    ExtraLight = 200,

    /// <summary>300.</summary>
    Light = 300,

    /// <summary>400, the weight of normal text.</summary>
    Regular = 400,

    /// <summary>500.</summary>
    Medium = 500,

    /// <summary>600.</summary>
    SemiBold = 600,

    /// <summary>700, the usual weight to stand out in a text.</summary>
    Bold = 700,

    /// <summary>800.</summary>
    ExtraBold = 800,

    /// <summary>900, the boldest usual weight.</summary>
    Black = 900,
}
