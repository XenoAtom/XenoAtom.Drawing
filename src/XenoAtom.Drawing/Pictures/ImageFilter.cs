// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How the color of a place between the pixels of an image is made.</summary>
/// <remarks>All filters mix linear light that is multiplied by its alpha. A value that does not exist counts as <see cref="LinearMipmap"/>.</remarks>
public enum ImageFilter
{
    /// <summary>
    /// Mixes the four pixels around a place. Below 0.71 of its size, an image is mixed from smaller copies of itself, so nothing flickers. At exactly 1/2, 1/4 and
    /// so on of the size, on whole pixels, each pixel is the mean of the ones that it covers. This is the default.
    /// </summary>
    LinearMipmap = 0,

    /// <summary>
    /// Mixes the four pixels around a place, always of the image itself. Below half of its size, it skips pixels: this is sharper, but fine
    /// lines get holes.
    /// </summary>
    Linear = 1,

    /// <summary>Takes the nearest pixel, for pixel art and for looking at pixels.</summary>
    Nearest = 2,

    /// <summary>
    /// Mixes 16 pixels with the curve of Catmull and Rom, for an image that gets larger: it is sharper than <see cref="Linear"/>, and can be a
    /// bit brighter or darker than the pixels at an edge. An image that gets smaller in a direction is drawn as with
    /// <see cref="LinearMipmap"/>.
    /// </summary>
    Cubic = 3,

    /// <summary>
    /// Keeps pixels of the same size as in <c>image-rendering: pixelated</c> of CSS. Each axis of the image grows to the nearest whole multiple of its size,
    /// even when the image is turned, then scales with <see cref="Linear"/>. At a whole multiple this is the same as <see cref="Nearest"/>.
    /// An image that gets smaller without growing to a multiple on the other axis is drawn as with <see cref="LinearMipmap"/>.
    /// </summary>
    Pixelated = 4,
}
