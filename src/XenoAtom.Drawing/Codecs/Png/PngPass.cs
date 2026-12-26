// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>One of the seven passes of an interlaced image: its first pixel, the distance to the next one, and what each pixel stands for.</summary>
/// <param name="X">The column of the first pixel.</param>
/// <param name="Y">The row of the first pixel.</param>
/// <param name="StepX">The distance to the next pixel of a row.</param>
/// <param name="StepY">The distance to the next row.</param>
/// <param name="Width">How many pixels to the right show the same color until later passes come.</param>
/// <param name="Height">How many rows below show the same color until later passes come.</param>
internal readonly record struct PngPass(byte X, byte Y, byte StepX, byte StepY, byte Width, byte Height)
{
    private static readonly PngPass[] s_all =
    [
        new(0, 0, 8, 8, 8, 8), new(4, 0, 8, 8, 4, 8), new(0, 4, 4, 8, 4, 4), new(2, 0, 4, 4, 2, 4), new(0, 2, 2, 4, 2, 2), new(1, 0, 2, 2, 1, 2), new(0, 1, 1, 2, 1, 1),
    ];

    /// <summary>Gets the passes in their order.</summary>
    public static ReadOnlySpan<PngPass> All => s_all;

    /// <summary>Gets the size of the small image that the pass is. Without a pixel in it, there is no such pass in the file.</summary>
    public Size32 GetSize(Size32 size) => new((size.Width - X + StepX - 1) / StepX, (size.Height - Y + StepY - 1) / StepY);
}
