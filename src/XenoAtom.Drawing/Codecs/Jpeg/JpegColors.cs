// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>What the components of a JPEG file are.</summary>
internal enum JpegColors
{
    Gray,

    /// <summary>One component for the brightness, and two for the color.</summary>
    YCbCr,

    Rgb,

    /// <summary>Four inks. As Adobe writes them, 255 is no ink and 0 the full one.</summary>
    Cmyk,

    /// <summary>The first three inks as YCbCr, and black.</summary>
    Ycck,
}

internal static class JpegColorsExtensions
{
    extension(JpegColors colors)
    {
        /// <summary>Gets for what a profile has to be.</summary>
        public ColorModel Model => colors switch
        {
            JpegColors.Gray => ColorModel.Gray,
            JpegColors.YCbCr or JpegColors.Rgb => ColorModel.Rgb,
            _ => ColorModel.Cmyk,
        };
    }
}
