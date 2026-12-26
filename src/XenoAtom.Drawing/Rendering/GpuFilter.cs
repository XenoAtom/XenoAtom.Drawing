// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>What a filter does with the colors of a layer. The shaders have the same flags.</summary>
[Flags]
internal enum GpuFilterColors : uint
{
    None = 0,

    /// <summary>The first five stops have the matrix: the factors that give red, green, blue and the alpha, and what is added to them.</summary>
    Matrix = 1,

    /// <summary>The next stop has the color of all pixels, multiplied by its alpha.</summary>
    OneColor = 2,

    /// <summary>The alpha is multiplied by the brightness, after the matrix and before the one color.</summary>
    LuminanceMask = 4,
}

/// <summary>
/// How a draw reads a finished layer that has a filter: a step of a blur, or the last one. It has the size of a <see cref="GpuPaint"/>, and a place
/// among them.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuFilter
{
    /// <summary>From pixels to the ones that it reads.</summary>
    public Vector2 Scale;

    /// <summary>What this adds.</summary>
    public Vector2 Offset;

    /// <summary>1 in a direction in which pixels are mixed, and 0 in one in which each pixel is read as it is.</summary>
    public Vector2 Step;

    /// <summary>As <see cref="GpuPaint.Flags"/>.</summary>
    public uint Flags;

    /// <summary>The place of the texture in the array of the draw call.</summary>
    public uint Texture;

    /// <summary>The middle of the first and of the last pixel that it can read. What is beyond them has their color.</summary>
    public Vector4 Limits;

    /// <summary>The index of its first <see cref="GpuGradientStop"/>. For a step, each one has the offset of a tap, and its weight.</summary>
    public uint FirstStop;

    /// <summary>For a step, the number of its taps. For the last one, the <see cref="GpuFilterColors"/>.</summary>
    public uint Count;

    public uint Reserved0;
    public uint Reserved1;
}
