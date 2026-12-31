// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The planes of a video frame in memory, the top row first. They belong to the caller.</summary>
/// <remarks>
/// A plane has the size of the brightness, or the one of <see cref="VideoFormat.GetChromaSize"/>. A stride is the number of bytes from the start of a row to the start
/// of the next one, and the last row does not need a gap after it.
/// </remarks>
public readonly ref struct VideoPlanes
{
    /// <summary>Creates a frame with a plane for the brightness, and one with pairs of color differences, such as NV12 and P010.</summary>
    /// <param name="y">The brightness.</param>
    /// <param name="strideY">The stride of the brightness.</param>
    /// <param name="uv">The two color differences in turn, Cb before Cr.</param>
    /// <param name="strideUV">The stride of the color differences.</param>
    public VideoPlanes(ReadOnlySpan<byte> y, int strideY, ReadOnlySpan<byte> uv, int strideUV)
    {
        Y = y;
        StrideY = strideY;
        U = uv;
        StrideU = strideUV;
        HasPairs = true;
    }

    /// <summary>Creates a frame with three planes, such as I420 and I010.</summary>
    /// <param name="y">The brightness.</param>
    /// <param name="strideY">The stride of the brightness.</param>
    /// <param name="u">The first color difference, Cb.</param>
    /// <param name="strideU">The stride of the first color difference.</param>
    /// <param name="v">The second color difference, Cr.</param>
    /// <param name="strideV">The stride of the second color difference.</param>
    public VideoPlanes(ReadOnlySpan<byte> y, int strideY, ReadOnlySpan<byte> u, int strideU, ReadOnlySpan<byte> v, int strideV)
    {
        Y = y;
        StrideY = strideY;
        U = u;
        StrideU = strideU;
        V = v;
        StrideV = strideV;
    }

    /// <summary>Gets the brightness.</summary>
    public ReadOnlySpan<byte> Y { get; }

    /// <summary>Gets the stride of <see cref="Y"/>.</summary>
    public int StrideY { get; }

    /// <summary>Gets the first color difference, or the pairs of both.</summary>
    public ReadOnlySpan<byte> U { get; }

    /// <summary>Gets the stride of <see cref="U"/>.</summary>
    public int StrideU { get; }

    /// <summary>Gets the second color difference. It is empty if <see cref="HasPairs"/> is <c>true</c>.</summary>
    public ReadOnlySpan<byte> V { get; }

    /// <summary>Gets the stride of <see cref="V"/>.</summary>
    public int StrideV { get; }

    /// <summary>Gets whether <see cref="U"/> has the pairs of both color differences.</summary>
    public bool HasPairs { get; }

    /// <summary>
    /// Gets the alpha, or nothing if all pixels are opaque. It has the size and the bits of the brightness, and goes from 0 to the largest number, also if the
    /// colors have the limited range. <see cref="VideoFormat.IsAlphaPremultiplied"/> says whether the colors are multiplied by it.
    /// </summary>
    public ReadOnlySpan<byte> Alpha { get; init; }

    /// <summary>Gets the stride of <see cref="Alpha"/>.</summary>
    public int StrideAlpha { get; init; }
}
