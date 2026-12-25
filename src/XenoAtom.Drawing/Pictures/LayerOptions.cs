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

    /// <summary>
    /// Gets how the finished layer is mixed with what the picture has drawn below it. The default is <see cref="BlendMode.SourceOver"/>, and a value
    /// that does not exist counts as this one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It mixes the numbers that the frame mixes: linear light, unless the renderer is told to mix the numbers of sRGB. What was in the target
    /// before the picture is not below it.
    /// </para>
    /// <para>
    /// <see cref="BlendMode.Clear"/>, <see cref="BlendMode.Source"/>, <see cref="BlendMode.SourceIn"/>, <see cref="BlendMode.SourceOut"/>,
    /// <see cref="BlendMode.DestinationIn"/> and <see cref="BlendMode.DestinationAtop"/> also change the pixels where the layer is empty: all that the
    /// clip around it shows.
    /// </para>
    /// </remarks>
    public BlendMode BlendMode { get; init; }

    /// <summary>Gets whether shapes that share an edge leave no seam between them, as the areas of a map or the parts of a chart.</summary>
    /// <remarks>
    /// Without it, each shape is blended with the share of a pixel that it covers. Where two of them cover one half each, a quarter of the
    /// background is left, and this is the seam. In a seamless layer, a pixel has 16 samples, and each one gets the color of the last shape that
    /// covers it. So an edge has 17 steps and not 256. Small text keeps its smooth edges.
    /// <para>
    /// The content is drawn four times, so the layer takes much more time and memory than another one. Put only the shapes into it that share
    /// edges, and do not use it for a whole window that changes in each frame.
    /// </para>
    /// </remarks>
    public bool IsSeamless { get; init; }
}
