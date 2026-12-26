// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// What <see cref="BitmapDecoder.Decode(int, WritableBitmap, CancellationToken)"/> has written. The areas are those of the bitmap, so they are
/// turned if the image is.
/// </summary>
public readonly record struct BitmapDecodeResult
{
    /// <summary>Gets the area with pixels to show. All others are transparent, or black if the bitmap has no alpha.</summary>
    /// <value>It is empty as long as no pixels have arrived. The bitmap did not change then.</value>
    public Rect32 Available { get; init; }

    /// <summary>Gets the area that this call has written. It also has the pixels that it made transparent or black.</summary>
    /// <value>It is empty if nothing is new since the last call with the same bitmap.</value>
    public Rect32 Changed { get; init; }

    /// <summary>
    /// Gets whether the pixels are the last ones: more of the file changes nothing. Until then, they can be a preview, which has fewer details
    /// than the image. An interlaced PNG and a progressive JPEG begin with one.
    /// </summary>
    public bool IsFinal { get; init; }
}
