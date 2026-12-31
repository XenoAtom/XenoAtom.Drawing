// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Gpu;

/// <summary>What <see cref="GpuVideoJob.Flags"/> says. The shaders have the same numbers.</summary>
[Flags]
internal enum GpuVideoFlags : uint
{
    /// <summary>There are planes. Otherwise the picture is black, or transparent.</summary>
    HasFrame = 1,

    /// <summary>The color differences are pairs in one plane.</summary>
    HasPairs = 2,

    HasAlpha = 4,

    /// <summary>The picture is transparent without a frame.</summary>
    IsTransparent = 8,

    /// <summary>A sample has 16 bits, of which some may not count.</summary>
    Has16Bits = 16,

    /// <summary>The colors go through curves and a matrix. Without it, they are already the numbers of the texture.</summary>
    HasCurves = 32,

    /// <summary>The colors go into 8 bits as they are. They are numbers up to 255 then, and otherwise up to 65535, so that they are rounded to 8 bits only once.</summary>
    IsDirect = 64,

    /// <summary>The colors are multiplied by the alpha, which the curve does not expect.</summary>
    IsMultiplied = 128,
}

/// <summary>How a compute shader turns the planes of a video into the pixels of a texture. The shaders have the same structure.</summary>
/// <remarks>All pairs are those of <see cref="GpuImage.Pack"/>.</remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuVideoJob
{
    /// <summary>What the brightness gives to red, green and blue, for colors as large as an index of the curves. 0.5 is in the offset.</summary>
    public Vector4 FromY;

    /// <summary>What the first color difference gives, or blue without a matrix.</summary>
    public Vector4 FromU;

    /// <summary>What the second color difference gives, or red without a matrix.</summary>
    public Vector4 FromV;

    /// <summary>What is added to them.</summary>
    public Vector4 Offset;

    /// <summary>The first column of the matrix to the primaries of the texture, in linear light.</summary>
    public Vector4 ToTexture0;

    /// <summary>The second column.</summary>
    public Vector4 ToTexture1;

    /// <summary>The third column.</summary>
    public Vector4 ToTexture2;

    /// <summary>The size of the picture.</summary>
    public uint Size;

    /// <summary>The first visible sample of the brightness, in its plane.</summary>
    public uint First;

    /// <summary>The first sample of the color differences that belongs to a visible pixel, in their planes.</summary>
    public uint ChromaFirst;

    /// <summary>How many of these samples there are.</summary>
    public uint ChromaSize;

    /// <summary>Whether the first pixel is the second one of its color difference, in each direction.</summary>
    public uint IsSecond;

    /// <summary>Whether two pixels share a color difference, in each direction.</summary>
    public uint IsHalf;

    /// <summary>How much the next color difference counts: for the first and for the second pixel of one, then the same for the rows. Each has 8 bits.</summary>
    public uint FarWeights;

    /// <summary>The distance between two rows of the brightness in its buffer, in numbers with 32 bits.</summary>
    public uint StrideY;

    /// <summary>The distance between two rows of the color differences.</summary>
    public uint StrideChroma;

    /// <summary>The distance between two rows of the alpha.</summary>
    public uint StrideAlpha;

    /// <summary>Where the bits of a sample begin.</summary>
    public uint Shift;

    /// <summary>The bits of a sample, after the shift.</summary>
    public uint Mask;

    /// <summary>Makes an alpha as large as a color.</summary>
    public float AlphaScale;

    /// <summary>What the frame has.</summary>
    public GpuVideoFlags Flags;

    /// <summary>Where the curve for green begins.</summary>
    public uint GreenCurve;

    /// <summary>Where the curve for blue begins.</summary>
    public uint BlueCurve;
}

/// <summary>Job layout for the lazy highlight roll-off video compute shaders (<c>HAS_ROLL_OFF</c>).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuVideoRollOffJob
{
    public GpuVideoJob Base;

    // GpuVideoJob ends at 176 bytes (7 * 16 + 16 * 4 = 176), already 16-byte aligned for std430 vec4.
    public Vector4 RollOff;
}
