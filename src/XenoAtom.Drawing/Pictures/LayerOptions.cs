// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How <see cref="PictureRecorder"/> draws a layer when it ends. The default value changes nothing.</summary>
public readonly struct LayerOptions
{
    private readonly float? _opacity;

    /// <summary>
    /// Gets what the alpha of the finished layer is multiplied with, from 0 to 1. The default is 1, and more counts as 1. With 0 or <c>NaN</c>,
    /// nothing of the layer is drawn.
    /// </summary>
    public float Opacity
    {
        get => _opacity ?? 1;
        init => _opacity = value;
    }
}
