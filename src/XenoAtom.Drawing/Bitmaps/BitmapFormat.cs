// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How the pixels of a bitmap are stored, and what their numbers mean as colors.</summary>
/// <remarks>
/// <para>All formats have the primaries of sRGB, except those that name others. An alpha is never encoded.</para>
/// <para>
/// Later versions can have more formats. So code that reads pixels asks for the formats that it knows, and takes
/// <see cref="Bitmap.ConvertTo(BitmapFormat)"/> for all others.
/// </para>
/// </remarks>
public enum BitmapFormat
{
    /// <summary>Four bytes: red, green, blue, alpha. The colors are encoded for sRGB.</summary>
    Rgba8Srgb = 0,

    /// <summary>Four bytes: blue, green, red, alpha. The colors are encoded for sRGB. Windows often has this order.</summary>
    Bgra8Srgb = 1,

    /// <summary>One byte: gray, encoded for sRGB. There is no alpha.</summary>
    Gray8Srgb = 2,

    /// <summary>
    /// One <see cref="uint"/> with 10 bits for each color, encoded for sRGB: red in the lowest bits, then green, then blue. There is no
    /// alpha, and the upper two bits are set.
    /// </summary>
    Rgb10Srgb = 3,

    /// <summary>
    /// Four <see cref="Half"/>: red, green, blue, alpha, in linear light. Colors below 0 and above 1 are those that sRGB does not have.
    /// What is beyond the largest number, 65,504, becomes this number.
    /// </summary>
    RgbaF16Linear = 4,

    /// <summary>
    /// Four bytes: red, green, blue, alpha. The colors have the curve of sRGB, but the primaries of <see cref="ColorProfile.DisplayP3"/>. The photos of many
    /// phones are stored like this, so this format keeps their pixels with half the memory of <see cref="RgbaF16Linear"/>.
    /// </summary>
    Rgba8DisplayP3 = 5,
}
