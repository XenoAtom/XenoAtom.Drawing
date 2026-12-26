// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>How the pixels of a BMP file are stored.</summary>
internal enum BmpCompression
{
    /// <summary>One after the other. With 16 and more bits, masks tell which of them belong to a color.</summary>
    None,

    /// <summary>As runs of pixels with 4, 8 or 24 bits. A file can leave out pixels.</summary>
    Runs,
}
