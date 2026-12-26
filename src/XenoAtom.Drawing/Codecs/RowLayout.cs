// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>How a decoder writes a row before it is converted to the format of the bitmap. Numbers with 16 bits have the order of the machine.</summary>
internal enum RowLayout
{
    Gray8,
    GrayAlpha8,
    Rgb8,
    Rgba8,

    /// <summary>The fourth byte is always 255.</summary>
    Rgbx8,

    /// <summary>Four inks, where 255 is no ink and 0 the full one. Only a profile for inks can convert them.</summary>
    Cmyk8,
    Gray16,
    GrayAlpha16,
    Rgb16,
    Rgba16,
}

internal static class RowLayoutExtensions
{
    extension(RowLayout layout)
    {
        public int Channels => layout switch
        {
            RowLayout.Gray8 or RowLayout.Gray16 => 1,
            RowLayout.GrayAlpha8 or RowLayout.GrayAlpha16 => 2,
            RowLayout.Rgb8 or RowLayout.Rgb16 => 3,
            _ => 4,
        };

        public bool Is16Bit => layout >= RowLayout.Gray16;

        public int BytesPerPixel => layout.Is16Bit ? layout.Channels * 2 : layout.Channels;

        public bool HasAlpha => layout is RowLayout.GrayAlpha8 or RowLayout.Rgba8 or RowLayout.GrayAlpha16 or RowLayout.Rgba16;

        public bool IsGray => layout is RowLayout.Gray8 or RowLayout.GrayAlpha8 or RowLayout.Gray16 or RowLayout.GrayAlpha16;

        public ColorModel Model => layout.IsGray ? ColorModel.Gray : layout == RowLayout.Cmyk8 ? ColorModel.Cmyk : ColorModel.Rgb;
    }
}
