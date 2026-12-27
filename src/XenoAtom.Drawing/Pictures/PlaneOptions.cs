// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How a <see cref="PictureRecorder.Plane(in Matrix4x4F64, in PlaneOptions)"/> is drawn.</summary>
public readonly record struct PlaneOptions
{
    private readonly double? _scale;

    /// <summary>Gets whether the plane is omitted when its back face is shown (as CSS <c>backface-visibility: hidden</c>).</summary>
    /// <remarks>
    /// Which side faces the viewer is decided with all transforms around the plane, including <see cref="RenderOptions.Transform"/>,
    /// so a mirrored picture shows the back face regardless of whether <see cref="Scale"/> is set.
    /// </remarks>
    public bool IsBackHidden { get; init; }

    /// <summary>
    /// Gets the rasterization scale in page pixels per unit of the plane, or <see langword="null"/> to choose it automatically.
    /// </summary>
    /// <remarks>
    /// When chosen automatically (<see langword="null"/>), the scale goes in steps of 2^(1/4) so text stays calm while a plane turns
    /// and is rasterized again only when a step changes; a plane outside of a space without perspective (<c>M14 = M24 = 0</c>, <c>M44 &gt; 0</c>)
    /// is drawn directly as a sharp layer without an intermediate page. An explicit scale never changes and always uses a page so an
    /// animation keeps one look across flat and tilted frames.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or is not positive.</exception>
    public double? Scale
    {
        get => _scale;
        init
        {
            if (value is { } s && !(s > 0 && double.IsFinite(s)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The scale must be finite and positive.");
            }
            _scale = value;
        }
    }
}
