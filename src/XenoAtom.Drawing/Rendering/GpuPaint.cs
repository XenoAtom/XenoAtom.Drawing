// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>What makes the colors of a paint. The shaders have the same numbers.</summary>
internal enum GpuPaintKind
{
    /// <summary>A linear gradient from <see cref="GpuPaint.Start"/> to <see cref="GpuPaint.End"/>. Only the renderer without a GPU has it.</summary>
    LinearGradient = 0,

    /// <summary>A linear gradient with stops.</summary>
    LinearStops = 1,

    /// <summary>
    /// A gradient between two circles with the same center, with stops. The place is the distance from it, multiplied by the first number of
    /// <see cref="GpuPaint.Start"/>, and the second one. The renderer without a GPU has <see cref="RadialStops"/> instead.
    /// </summary>
    CircleStops = 2,

    /// <summary>A gradient between any two circles, with stops.</summary>
    RadialStops = 3,

    /// <summary>A gradient around a point, with stops.</summary>
    SweepStops = 4,

    /// <summary>
    /// The shadow of a rounded rectangle. A place is in standard deviations from the middle of the rectangle. <see cref="GpuPaint.Start"/> has the
    /// color of the target, <see cref="GpuPaint.End"/> half of the size, and two stops have the radii of the corners in the order of
    /// <see cref="GpuShape.RadiusX"/>: the widths, then the heights.
    /// </summary>
    Shadow = 5,

    /// <summary>What <see cref="Shadow"/> leaves of the color.</summary>
    InnerShadow = 6,

    /// <summary>A <see cref="GpuImage"/>.</summary>
    Image = 128,

    /// <summary>
    /// An image in nine parts. The nine paints that follow are the images, row by row. <see cref="GpuPaint.Start"/> has the edges of the part in
    /// the middle: left, top, right and bottom.
    /// </summary>
    ImageInParts = 129,

    /// <summary>
    /// A finished layer, as a <see cref="GpuImage"/>: its <see cref="GpuImage.Offset"/> moves a pixel of the target to the one of its page. The numbers
    /// there are already the ones of the target.
    /// </summary>
    Layer = 130,

    /// <summary>A <see cref="GpuFilter"/>: a finished layer whose colors change on their way to the target.</summary>
    FilteredLayer = 131,
}

/// <summary>The space of the numbers of a paint. The shaders have the same numbers.</summary>
internal enum GpuPaintSpace : uint
{
    Linear = 0,
    Srgb = 1,
    Oklab = 2,
}

/// <summary>What the numbers of the target are. The shaders have the same flags.</summary>
[Flags]
internal enum GpuPaintTarget : uint
{
    /// <summary>Linear light of any size.</summary>
    None = 0,

    /// <summary>The numbers of sRGB, and not linear light.</summary>
    Encoded = 1,

    /// <summary>Only numbers from 0 to 1.</summary>
    Clipped = 2,

    /// <summary>The final target has 8 bits for each number, and gradients get a pattern against bands.</summary>
    Dithered8 = 4,

    /// <summary>The same with 10 bits.</summary>
    Dithered10 = 8,

    /// <summary>One of the two patterns.</summary>
    Dithered = Dithered8 | Dithered10,
}

/// <summary>A paint that is not one color, for one draw.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuPaint
{
    /// <summary>From pixels to the space of the paint: the two columns. The colors of a linear gradient go from 0 to 1 on x.</summary>
    public Vector4 Matrix;

    /// <summary>What the matrix adds.</summary>
    public Vector2 Offset;

    /// <summary>
    /// The <see cref="GpuPaintKind"/> (8 bits), the <see cref="GradientSpread"/> (4), the <see cref="GpuPaintSpace"/> (4) and the
    /// <see cref="GpuPaintTarget"/>.
    /// </summary>
    public uint Flags;

    /// <summary>
    /// The index of the first <see cref="GpuGradientStop"/>, for a kind with stops, or of what <see cref="GradientPieces.WriteRecords"/> has written. For an
    /// image in nine parts, the index of the first part among the paints.
    /// </summary>
    public uint FirstStop;

    /// <summary>The first color in its space, multiplied by its alpha. For a kind with stops, the numbers of its geometry.</summary>
    public Vector4 Start;

    /// <summary>The last color. For a kind with stops, their number, or the one of the pieces. It is at least 1.</summary>
    public Vector4 End;

    public static uint CreateFlags(GpuPaintKind kind, GradientSpread spread, GpuPaintSpace space, GpuPaintTarget target)
        => (uint)kind | ((uint)spread << 8) | ((uint)space << 12) | ((uint)target << 16);
}

/// <summary>A color at a place of a gradient.</summary>
/// <param name="color">The color in the space of its paint, multiplied by its alpha.</param>
/// <param name="offset">The place.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuGradientStop(Vector4 color, float offset)
{
    public readonly Vector4 Color = color;
    public readonly float Offset = offset;
    public readonly float Reserved0;
    public readonly float Reserved1;
    public readonly float Reserved2;
}
