// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>An image that is split in nine parts: which pixels each part shows, and where.</summary>
internal readonly struct ImageParts
{
    private readonly RectF64 _source;
    private readonly RectF64 _center;
    private readonly RectF64 _destination;

    /// <summary>Finds the place of the parts.</summary>
    /// <param name="source">All pixels to show.</param>
    /// <param name="center">The ones in the middle. They are a part of the source.</param>
    /// <param name="scale">How many of the pixels in the corners are in one unit of the destination.</param>
    /// <param name="destination">Where the image goes.</param>
    public ImageParts(RectF64 source, RectF64 center, double scale, RectF64 destination)
    {
        _source = source;
        _center = center;
        _destination = destination;

        // The corners shrink if they are larger than the destination.
        double left = center.Left - source.Left, top = center.Top - source.Top, right = source.Right - center.Right, bottom = source.Bottom - center.Bottom;
        scale = Math.Max(scale, Math.Max((left + right) / destination.Width, (top + bottom) / destination.Height));
        var (x, y) = (Math.Min(destination.Left + left / scale, destination.Right), Math.Min(destination.Top + top / scale, destination.Bottom)); // It can be rounded
        Middle = new(x, y, Math.Max(x, destination.Right - right / scale), Math.Max(y, destination.Bottom - bottom / scale));
    }

    /// <summary>Gets where the part in the middle goes. Its edges are between the parts, and it can be empty.</summary>
    public RectF64 Middle { get; }

    /// <summary>Gets a part.</summary>
    /// <param name="column">0 for the left one, 1 for the middle, 2 for the right one.</param>
    /// <param name="row">0 for the one at the top, 1 for the middle, 2 for the one at the bottom.</param>
    /// <returns>The pixels of the part, and where they go. Both are empty if the image has no such part.</returns>
    public (RectF64 Source, RectF64 Destination) GetPart(int column, int row) => (GetPart(_source, _center, column, row), GetPart(_destination, Middle, column, row));

    private static RectF64 GetPart(RectF64 outer, RectF64 inner, int column, int row) => new(
        column switch { 0 => outer.Left, 1 => inner.Left, _ => inner.Right },
        row switch { 0 => outer.Top, 1 => inner.Top, _ => inner.Bottom },
        column switch { 0 => inner.Left, 1 => inner.Right, _ => outer.Right },
        row switch { 0 => inner.Top, 1 => inner.Bottom, _ => outer.Bottom });
}
