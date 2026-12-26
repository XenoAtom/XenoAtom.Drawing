// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>What makes the colors of a paint. The shaders have the same numbers.</summary>
internal enum GpuPaintKind
{
    /// <summary>A linear gradient.</summary>
    LinearStops = 1,

    /// <summary>
    /// A gradient between two circles with the same center. The place is the distance from it, multiplied by the first number of
    /// <see cref="GpuPaint.Start"/>, and the second one.
    /// </summary>
    CircleStops = 2,

    /// <summary>A gradient between any two circles.</summary>
    RadialStops = 3,

    /// <summary>A gradient around a point.</summary>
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
    /// The <see cref="GpuPaintKind"/> (8 bits), the <see cref="GradientSpread"/> (4), and the <see cref="GpuPaintTarget"/> from bit 16 on.
    /// </summary>
    public uint Flags;

    /// <summary>
    /// The index of the first <see cref="GpuGradientStop"/>. For a gradient, it is where <see cref="GradientPieces.WriteRecords"/> has written. For an image
    /// in nine parts, the index of the first part among the paints.
    /// </summary>
    public uint FirstStop;

    /// <summary>The numbers of the geometry of a gradient. Other kinds say what they have here.</summary>
    public Vector4 Start;

    /// <summary>For a gradient, the number of its pieces, at least 1.</summary>
    public Vector4 End;

    public static uint CreateFlags(GpuPaintKind kind, GradientSpread spread, GpuPaintTarget target) => (uint)kind | ((uint)spread << 8) | ((uint)target << 16);

    /// <summary>
    /// Gets whether a paint needs the shader that knows every paint. The code for the rare ones would make all others slower, so the shaders without
    /// <c>HasRarePaints</c> only have what is listed here. A new kind is rare until they know it.
    /// </summary>
    /// <param name="flags">Its <see cref="Flags"/>, or those of a <see cref="GpuImage"/>.</param>
    public static bool IsRare(uint flags) => (GpuPaintKind)(flags & 0xFF) switch
    {
        GpuPaintKind.LinearStops or GpuPaintKind.CircleStops or GpuPaintKind.SweepStops => (GradientSpread)((flags >> 8) & 0xF) != GradientSpread.Pad,
        GpuPaintKind.Image => GpuImage.IsRare(flags),
        GpuPaintKind.Layer => false,
        GpuPaintKind.Shadow or GpuPaintKind.InnerShadow or GpuPaintKind.FilteredLayer => false, // These have a pipeline of their own
        _ => true,
    };
}

/// <summary>Numbers that a paint needs beside its own: four of a shadow or a filter, or a part of the <see cref="GradientPieces"/> of a gradient.</summary>
/// <param name="color">The numbers of a shadow or a filter.</param>
/// <param name="offset">Another one.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuGradientStop(Vector4 color, float offset)
{
    public readonly Vector4 Color = color;
    public readonly float Offset = offset;
    public readonly float Reserved0;
    public readonly float Reserved1;
    public readonly float Reserved2;
}
