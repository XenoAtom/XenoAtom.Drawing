// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What makes the colors of a paint. The shaders have the same numbers.</summary>
internal enum GpuPaintKind : uint
{
    LinearGradient = 0,

    /// <summary>A <see cref="GpuImage"/>.</summary>
    Image = 128,

    /// <summary>
    /// An image in nine parts. The nine paints that follow are the images, row by row. <see cref="GpuPaint.Start"/> has the edges of the part in
    /// the middle: left, top, right and bottom.
    /// </summary>
    ImageInParts = 129,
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

    public uint Reserved;

    /// <summary>The first color in its space, multiplied by its alpha.</summary>
    public Vector4 Start;

    /// <summary>The last color.</summary>
    public Vector4 End;

    public static uint CreateFlags(GpuPaintKind kind, GradientSpread spread, GpuPaintSpace space, GpuPaintTarget target)
        => (uint)kind | ((uint)spread << 8) | ((uint)space << 12) | ((uint)target << 16);
}
