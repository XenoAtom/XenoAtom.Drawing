// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>What an element <c>image</c> shows: pixels, or the picture of another SVG in this one.</summary>
/// <param name="Source">The pixels, or <c>null</c>.</param>
/// <param name="Picture">The picture, or <c>null</c>.</param>
/// <param name="Size">The size.</param>
/// <param name="Steps">What it costs to draw the picture once more.</param>
internal sealed record SvgImage(ImageSource? Source, Picture? Picture, SizeF64 Size, long Steps)
{
    /// <summary>An image that cannot be read.</summary>
    public static SvgImage Missing { get; } = new(null, null, default, 0);

    public RectF64 Bounds => new(PointF64.Zero, Size);
}
