// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What mixes the colors of a <see cref="BlendMode"/>.</summary>
internal enum BlendWay
{
    /// <summary>The GPU, with the usual shader and other factors.</summary>
    Factors,

    /// <summary>The GPU, with a second color from the shader: the factor of what is below. Without it, the coverage could not say how much stays.</summary>
    SecondColor,

    /// <summary>The shader, which reads a copy of what is below.</summary>
    Copy,

    /// <summary>The GPU, as for all other shapes, but with a shader for whole pixels only: a single large rectangle.</summary>
    Area,

    /// <summary>
    /// The GPU, as for all other shapes, but with the shader that can draw everything: a shadow, or a layer with a filter. What only a few shapes need
    /// would make the shader of all others slower.
    /// </summary>
    Effect,

    /// <summary>The GPU, with the dedicated perspective plane shader reading a mipmapped plane page.</summary>
    Plane,

    /// <summary>Nothing is mixed: a step of a filter, whose shader has the final numbers of a page.</summary>
    Filter,

    /// <summary>The same for the program of a <see cref="FilterPass"/>, which can read two pages.</summary>
    FilterProgram,

    /// <summary>The same for a program with operations that read the neighbors of a pixel, or compute a noise.</summary>
    FilterNeighbors,
}

/// <summary>
/// Draws that follow each other and have another pipeline: they are mixed with another mode than <see cref="BlendMode.SourceOver"/>, are a large area,
/// have an effect, or are a step of a filter.
/// </summary>
internal struct BlendUse
{
    public BlendMode Mode;
    public BlendWay Way;

    /// <summary>The draws, as in a <see cref="DrawRange"/>.</summary>
    public int FirstDraw;
    public int EndDraw;

    /// <summary>All pixels that they can change, in the target.</summary>
    public Rect32 Pixels;

    /// <summary>A number that all uses of the same layer have. A layer can need more than one.</summary>
    public int Group;

    /// <summary>For <see cref="BlendWay.FilterProgram"/> and <see cref="BlendWay.FilterNeighbors"/>, the page of the second picture, or null for none. The first one is among the images.</summary>
    public LayerPage? Second;

    /// <summary>The segment of the plan that has the draws.</summary>
    public int Segment;

    /// <summary>Whether the draws are not drawn, because there is no memory for something that they need.</summary>
    public bool IsLeftOut;

    /// <summary>Gets whether another use can go into the same draw call. The shader for areas takes one at a time.</summary>
    /// <param name="next">The use after this one.</param>
    public readonly bool CanShareDraw(in BlendUse next) => Way != BlendWay.Area && Way == next.Way && Mode == next.Mode && Second == next.Second && IsLeftOut == next.IsLeftOut;

    /// <summary>Gets what mixes the colors.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="hasSecondColor">Whether the GPU can blend with two colors.</param>
    public static BlendWay GetWay(BlendMode mode, bool hasSecondColor) => mode switch
    {
        BlendMode.DestinationOver or BlendMode.DestinationOut or BlendMode.SourceAtop or BlendMode.Xor or BlendMode.Plus or BlendMode.Screen or BlendMode.Exclusion => BlendWay.Factors,
        <= BlendMode.Multiply when hasSecondColor => BlendWay.SecondColor,
        _ => BlendWay.Copy,
    };
}
