// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>How a <see cref="VulkanRenderer"/> draws a picture. The default value is a good choice.</summary>
public readonly struct RenderOptions
{
    private readonly bool _hasTransform;
    private readonly Matrix3x2F64 _transform;

    /// <summary>Gets the options without a change.</summary>
    public static RenderOptions Default => default;

    /// <summary>
    /// Gets the matrix from the space of the picture to the pixels of the target, such as the scale of the screen. By default, a unit is a
    /// pixel, and the origin is in the upper left corner. A matrix with an infinite number or <c>NaN</c> draws nothing.
    /// </summary>
    public Matrix3x2F64 Transform
    {
        get => _hasTransform ? _transform : Matrix3x2F64.Identity;
        init
        {
            _transform = value;
            _hasTransform = true;
        }
    }

    /// <summary>Gets what is mixed where a color is transparent. By default, it is linear light.</summary>
    public BlendSpace BlendSpace { get; init; }

    /// <summary>
    /// Gets whether the picture is first drawn into a target of the renderer with 16-bit floats, if the framebuffer has none, and converted
    /// once at its end. A target with 8 bits rounds after each draw, which can be seen when many shapes that are almost transparent lie on top
    /// of each other. This way is precise, but it takes 12 bytes more for each pixel, and more time. By default, the renderer only takes it if
    /// it has to.
    /// </summary>
    public bool IsPrecise { get; init; }
}
