// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>One component of a JPEG file, such as the brightness, and the size of its samples.</summary>
internal sealed class JpegComponent
{
    /// <summary>Gets the number by which scans name this component.</summary>
    public required byte Id { get; init; }

    /// <summary>Gets the number of blocks side by side in a unit of all components.</summary>
    public required int Horizontal { get; init; }

    /// <summary>Gets the number of blocks one above the other in a unit of all components.</summary>
    public required int Vertical { get; init; }

    /// <summary>Gets the number of the table that the first scan of this component finds.</summary>
    public required int QuantizationIndex { get; init; }

    /// <summary>Gets the number of blocks that contain a part of the image. A scan of this component alone has only these.</summary>
    public Size32 Blocks { get; private set; }

    /// <summary>Gets the number of blocks with those that fill up the last units.</summary>
    public Size32 AllBlocks { get; private set; }

    /// <summary>Gets the factors of the coefficients, in the order of rows. They are taken when the first scan of this component starts.</summary>
    public short[]? Quantization { get; set; }

    /// <summary>
    /// Gets the lowest bit that is known of each coefficient of a progressive file, in zigzag order, or -1 if no scan had it.
    /// </summary>
    public sbyte[] KnownBits { get; } = CreateKnownBits();

    public void SetSize(Size32 imageSize, int maxHorizontal, int maxVertical)
    {
        var width = DivideUp((long)imageSize.Width * Horizontal, maxHorizontal);
        var height = DivideUp((long)imageSize.Height * Vertical, maxVertical);
        Blocks = new(DivideUp(width, 8), DivideUp(height, 8));
        AllBlocks = new(DivideUp(imageSize.Width, 8 * maxHorizontal) * Horizontal, DivideUp(imageSize.Height, 8 * maxVertical) * Vertical);
        Debug.Assert(AllBlocks.Width >= Blocks.Width && AllBlocks.Height >= Blocks.Height);
    }

    public static int DivideUp(long value, int divisor) => (int)((value + divisor - 1) / divisor);

    private static sbyte[] CreateKnownBits()
    {
        var bits = new sbyte[64];
        Array.Fill(bits, (sbyte)-1);
        return bits;
    }
}
