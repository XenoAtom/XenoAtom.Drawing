// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Moves a picture, as <c>feOffset</c> of SVG.</summary>
/// <remarks>
/// A picture can move by a part of a pixel. Then each pixel is a mix of the ones beside each other. Several offsets in a row are one move.
/// </remarks>
/// <param name="offset">How far it moves, in the space of the layer.</param>
[DebuggerDisplay("Offset {Offset}")]
public sealed class OffsetFilter(SizeF64 offset) : LayerFilter
{
    /// <summary>Gets how far the picture moves to the right and down, in the space of the layer.</summary>
    public SizeF64 Offset { get; } = offset;

    /// <summary>Gets what moves. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Offset;

    internal override int NumberCount => 2;

    internal override void CopyNumbers(Span<double> numbers) => (numbers[0], numbers[1]) = (Offset.Width, Offset.Height);
}
