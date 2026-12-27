// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Cuts a picture at a rectangle, as the region of a filter in SVG cuts what an element has drawn.</summary>
/// <remarks>The rectangle is the <see cref="LayerFilter.Region"/> of the step, so a <see cref="FilterChange"/> can move it.</remarks>
/// <example>
/// <code>
/// var graphic = new CropFilter(new RectF64(0, 0, 200, 100)); // Many steps can read it
/// </code>
/// </example>
[DebuggerDisplay("Crop {Region}")]
public sealed class CropFilter : LayerFilter
{
    /// <summary>Creates a step that cuts a picture.</summary>
    /// <param name="region">What stays, in the space of the layer.</param>
    public CropFilter(RectF64 region) => Region = region;

    /// <summary>Gets what is cut. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Crop;

    internal override int NumberCount => 0;

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
