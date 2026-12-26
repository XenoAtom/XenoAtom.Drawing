// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How much of a file a <see cref="BitmapDecoder"/> has.</summary>
public enum BitmapDecodeStatus
{
    /// <summary>The data ends before the size of the image is known. <see cref="BitmapDecoder.Info"/> is still <c>null</c>.</summary>
    NeedsHeader,

    /// <summary>The size is known. The rest of the file can bring more rows, more details or more frames.</summary>
    NeedsData,

    /// <summary>All frames are there.</summary>
    Complete,
}
