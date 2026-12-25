// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a PNG file stores instead of each byte: its difference to a guess from the pixels around it.</summary>
public enum PngFilter
{
    /// <summary>Each row gets the filter that probably makes it the smallest. The best choice for most images.</summary>
    Adaptive = 0,

    /// <summary>The bytes as they are. Good for drawings with few colors.</summary>
    None = 1,

    /// <summary>The guess is the pixel at the left.</summary>
    Sub = 2,

    /// <summary>The guess is the pixel above.</summary>
    Up = 3,

    /// <summary>The guess is the average of the pixels at the left and above.</summary>
    Average = 4,

    /// <summary>The guess is one of the pixels at the left, above, and between both: the one that fits the best to a plane through the three.</summary>
    Paeth = 5,
}
