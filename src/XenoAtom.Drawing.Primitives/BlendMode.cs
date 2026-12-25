// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How a layer, the source, is put on what is under it, the destination.</summary>
/// <remarks>
/// The modes are those of the specification Compositing and Blending of the W3C, which SVG, CSS and color fonts use. The first group says
/// which parts of both remain. The second group, from <see cref="Multiply"/> on, mixes the colors where both are, and keeps the rest of both.
/// </remarks>
public enum BlendMode
{
    /// <summary>The source is over the destination. This is what drawing usually does.</summary>
    SourceOver,

    /// <summary>Nothing remains.</summary>
    Clear,

    /// <summary>Only the source remains.</summary>
    Source,

    /// <summary>Only the destination remains.</summary>
    Destination,

    /// <summary>The destination is over the source.</summary>
    DestinationOver,

    /// <summary>The source remains where the destination is.</summary>
    SourceIn,

    /// <summary>The destination remains where the source is.</summary>
    DestinationIn,

    /// <summary>The source remains where the destination is not.</summary>
    SourceOut,

    /// <summary>The destination remains where the source is not.</summary>
    DestinationOut,

    /// <summary>The source is over the destination, but only where the destination is.</summary>
    SourceAtop,

    /// <summary>The destination is over the source, but only where the source is.</summary>
    DestinationAtop,

    /// <summary>Both remain where the other one is not.</summary>
    Xor,

    /// <summary>The sum of both.</summary>
    Plus,

    /// <summary>The product of both colors, which is never lighter than one of them.</summary>
    Multiply,

    /// <summary>The product of what both colors lack to white, which is never darker than one of them.</summary>
    Screen,

    /// <summary><see cref="Multiply"/> where the destination is dark, <see cref="Screen"/> where it is light.</summary>
    Overlay,

    /// <summary>The smaller number of both, for each of red, green and blue.</summary>
    Darken,

    /// <summary>The larger number of both, for each of red, green and blue.</summary>
    Lighten,

    /// <summary>The destination gets lighter where the source is light.</summary>
    ColorDodge,

    /// <summary>The destination gets darker where the source is dark.</summary>
    ColorBurn,

    /// <summary><see cref="Multiply"/> where the source is dark, <see cref="Screen"/> where it is light.</summary>
    HardLight,

    /// <summary>A softer form of <see cref="HardLight"/>.</summary>
    SoftLight,

    /// <summary>The difference of both colors.</summary>
    Difference,

    /// <summary>Like <see cref="Difference"/>, with less contrast.</summary>
    Exclusion,

    /// <summary>The hue of the source, with the saturation and the luminosity of the destination.</summary>
    Hue,

    /// <summary>The saturation of the source, with the hue and the luminosity of the destination.</summary>
    Saturation,

    /// <summary>The hue and the saturation of the source, with the luminosity of the destination.</summary>
    Color,

    /// <summary>The luminosity of the source, with the hue and the saturation of the destination.</summary>
    Luminosity,
}
