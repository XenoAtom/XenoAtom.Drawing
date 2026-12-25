// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A simple shape that a path has, and that can be drawn without its outline.</summary>
public enum PathShape
{
    /// <summary>Any other shape, or none.</summary>
    General,

    /// <summary>One straight line that is not closed: <see cref="GeometryPath.TryGetLine"/>.</summary>
    Line,

    /// <summary>A closed rectangle with horizontal and vertical edges: <see cref="GeometryPath.TryGetRect"/>.</summary>
    Rectangle,

    /// <summary>A closed rectangle with at least one round corner: <see cref="GeometryPath.TryGetRoundedRect"/>.</summary>
    RoundedRectangle,

    /// <summary>A whole ellipse with a horizontal and a vertical axis, such as a circle: <see cref="GeometryPath.TryGetEllipse"/>.</summary>
    Ellipse,
}
