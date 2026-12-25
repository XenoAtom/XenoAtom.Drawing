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
    /// pixel, and the origin is in the upper left corner.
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
}
