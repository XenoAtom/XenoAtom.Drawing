// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The numbers that turn a brightness and two color differences into red, green and blue from 0 to 1.</summary>
/// <remarks>
/// red = Y · luma + V · redV + red offset, green = Y · luma + U · greenU + V · greenV + green offset, blue = Y · luma + U · blueU + blue offset.
/// Without a matrix, red = V · luma + red offset, green = Y · luma + green offset, blue = U · luma + blue offset. The color differences are larger than the
/// samples by the sum of the weights with which they were interpolated.
/// </remarks>
internal readonly struct VideoCoefficients
{
    public float Luma { get; init; }

    public float RedV { get; init; }

    public float GreenU { get; init; }

    public float GreenV { get; init; }

    public float BlueU { get; init; }

    public float RedOffset { get; init; }

    public float GreenOffset { get; init; }

    public float BlueOffset { get; init; }

    /// <summary>The number of black in the brightness.</summary>
    public int Black { get; init; }

    /// <summary>The number of a color difference that is 0, multiplied by the sum of the weights.</summary>
    public int Middle { get; init; }

    /// <summary>What a color difference is multiplied by without a matrix.</summary>
    public float ColorLuma { get; init; }

    /// <summary>What an alpha is multiplied by.</summary>
    public float Alpha { get; init; }

    /// <summary>Whether the planes are green, blue and red.</summary>
    public bool IsIdentity { get; init; }

    /// <summary>Gets the numbers for a format, with the weights of <see cref="VideoConverter"/>.</summary>
    public static VideoCoefficients Create(in VideoFormat format)
    {
        // Black, the distance from black to white, the middle of the color differences, and the distance between their ends
        var unit = 1 << (format.BitDepth - 8);
        var largest = 256 * unit - 1;
        double black = format.IsFullRange ? 0 : 16 * unit, range = format.IsFullRange ? largest : 219 * unit;
        double middle = 128 * unit, colorRange = format.IsFullRange ? largest : 224 * unit;

        // The sum of the weights with which the color differences were interpolated
        double weights = format.Subsampling switch { ChromaSubsampling.Chroma420 => 16, ChromaSubsampling.Chroma422 => 4, _ => 1 };
        var offset = -black / range;
        if (format.Matrix == VideoMatrix.Identity)
        {
            return new()
            {
                IsIdentity = true, Luma = (float)(1 / range), ColorLuma = (float)(1 / (range * weights)), Alpha = 1f / largest,
                RedOffset = (float)offset, GreenOffset = (float)offset, BlueOffset = (float)offset,
            };
        }

        // How much red and blue count for the brightness
        var (red, blue) = format.Matrix switch { VideoMatrix.Bt601 => (0.299, 0.114), VideoMatrix.Bt2020 => (0.2627, 0.0593), _ => (0.2126, 0.0722) };
        var green = 1 - red - blue;
        var (redV, blueU) = (2 * (1 - red) / colorRange, 2 * (1 - blue) / colorRange);
        var (greenU, greenV) = (-blueU * blue / green, -redV * red / green);
        return new()
        {
            Luma = (float)(1 / range), RedV = (float)(redV / weights), GreenU = (float)(greenU / weights), GreenV = (float)(greenV / weights), BlueU = (float)(blueU / weights),
            Black = (int)black, Middle = (int)(middle * weights),
            Alpha = 1f / largest, RedOffset = (float)(offset - middle * redV), GreenOffset = (float)(offset - middle * (greenU + greenV)), BlueOffset = (float)(offset - middle * blueU),
        };
    }

    /// <summary>Gets the numbers for the case that the two color differences have exchanged their places. The result then has blue in the place of red.</summary>
    public VideoCoefficients SwapRedBlue() => this with
    {
        RedV = BlueU, BlueU = RedV, GreenU = GreenV, GreenV = GreenU, RedOffset = BlueOffset, BlueOffset = RedOffset,
    };

    /// <summary>Gets the numbers for colors from 0 to another number than 1, which are rounded down afterwards.</summary>
    public VideoCoefficients ScaleAndRound(float largest) => this with
    {
        Luma = Luma * largest, RedV = RedV * largest, GreenU = GreenU * largest, GreenV = GreenV * largest, BlueU = BlueU * largest, ColorLuma = ColorLuma * largest, Alpha = Alpha * largest,
        RedOffset = RedOffset * largest + 0.5f, GreenOffset = GreenOffset * largest + 0.5f, BlueOffset = BlueOffset * largest + 0.5f,
    };
}
