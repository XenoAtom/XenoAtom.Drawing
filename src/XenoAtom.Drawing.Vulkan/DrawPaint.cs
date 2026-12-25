// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The paint of a draw, before anybody knows whether something of the draw can be seen.</summary>
/// <param name="content">The picture.</param>
/// <param name="command">The command that has the paint.</param>
/// <param name="matrix">Moves the space of the shape to pixels.</param>
internal readonly ref struct DrawPaint(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
{
    /// <summary>The color. With a source, it is white, and its alpha is the opacity.</summary>
    public readonly Color Color = command.Color;

    /// <summary>What has the colors, or <c>null</c>.</summary>
    public readonly PaintSource? Source = content.GetSource(command);

    public readonly ref readonly Matrix3x2F64 Matrix = ref matrix;

    /// <summary>Gets whether nothing can be seen through a whole pixel.</summary>
    public bool IsOpaque => Color.A >= 1 && (Source is null || Source.IsOpaque);
}
