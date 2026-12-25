// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What an <see cref="ImagePattern"/> shows outside of its image.</summary>
public enum ImageTile
{
    /// <summary>The border of the image goes on.</summary>
    Clamp = 0,

    /// <summary>The image starts again.</summary>
    Repeat = 1,

    /// <summary>The image starts again, and every second one is mirrored, so that no edge can be seen between two.</summary>
    Mirror = 2,

    /// <summary>Nothing. The edge of the image is mixed with it, unless the filter is <see cref="ImageFilter.Nearest"/>.</summary>
    None = 3,
}
