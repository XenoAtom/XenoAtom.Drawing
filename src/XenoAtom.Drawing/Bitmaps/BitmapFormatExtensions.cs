// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>What a <see cref="BitmapFormat"/> says about its pixels.</summary>
public static class BitmapFormatExtensions
{
    extension(BitmapFormat format)
    {
        /// <summary>Gets the number of bytes of one pixel.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The format does not exist.</exception>
        public int BytesPerPixel => format switch
        {
            BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgb10Srgb or BitmapFormat.Rgba8DisplayP3 => 4,
            BitmapFormat.Gray8Srgb => 1,
            BitmapFormat.RgbaF16Linear => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "This format does not exist."),
        };

        /// <summary>Gets whether a pixel has an alpha.</summary>
        public bool HasAlpha => format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.RgbaF16Linear or BitmapFormat.Rgba8DisplayP3;

        /// <summary>Gets whether the colors are in linear light. The others are encoded with the curve of sRGB.</summary>
        public bool IsLinear => format == BitmapFormat.RgbaF16Linear;

        /// <summary>Gets whether a copy of the pixels for a renderer needs 16 bits for each number.</summary>
        internal bool NeedsFloat => format is BitmapFormat.Rgb10Srgb or BitmapFormat.RgbaF16Linear;

        /// <summary>Gets which numbers the pixels can have, as a renderer reads them.</summary>
        internal ImageColors Colors => format switch
        {
            BitmapFormat.RgbaF16Linear => ImageColors.Extended,
            BitmapFormat.Rgba8DisplayP3 => ImageColors.DisplayP3,
            _ => ImageColors.Srgb,
        };

        /// <summary>Gets the format in which the same bytes are the numbers of sRGB.</summary>
        internal BitmapFormat WithSrgbPrimaries => format == BitmapFormat.Rgba8DisplayP3 ? BitmapFormat.Rgba8Srgb : format;
    }
}
