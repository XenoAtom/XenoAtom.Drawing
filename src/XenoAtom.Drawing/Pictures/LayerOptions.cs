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

    /// <summary>Gets whether shapes that share an edge leave no line of the background between them, as the areas of a map or the parts of a chart.</summary>
    /// <remarks>
    /// Without it, each shape is blended with the share of a pixel that it covers. Where two of them cover one half each, a quarter of the
    /// background is left. In a layer with joined edges, a pixel has 16 samples, and each one gets the color of the last shape that covers it. So
    /// an edge has 17 steps and not 256, and the layer takes more time and memory. Small text keeps its smooth edges.
    /// </remarks>
    public bool JoinsEdges { get; init; }
}
