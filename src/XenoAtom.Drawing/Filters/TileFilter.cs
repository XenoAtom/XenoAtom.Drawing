// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Repeats a part of a picture in all directions, as <c>feTile</c> of SVG.</summary>
/// <remarks>
/// <para>
/// This part is the <see cref="LayerFilter.Region"/> of the input, or the one that a step without neighbors has from its own input. In a
/// <see cref="LayerOptions.BackdropFilter"/>, it ends at the <see cref="LayerOptions.BackdropArea"/>. Without such an area, the step changes nothing.
/// </para>
/// <para>Its own region says how far it repeats. Without one, it fills all that can be seen: the clips around the layer end it.</para>
/// </remarks>
/// <example>
/// A square of 20 units again and again, as a pattern for a larger one:
/// <code>
/// var tile = new TileFilter { Input = new CropFilter(new RectF64(0, 0, 20, 20)), Region = new RectF64(0, 0, 200, 200) };
/// </code>
/// </example>
[DebuggerDisplay("Tile")]
public sealed class TileFilter : LayerFilter
{
    /// <summary>Gets what it repeats. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Tile;

    internal override int NumberCount => 0;

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
