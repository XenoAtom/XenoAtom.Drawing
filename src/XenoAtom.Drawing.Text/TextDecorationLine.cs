// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A line below or through a text, as a rectangle to fill.</summary>
public readonly record struct TextDecorationLine
{
    internal TextDecorationLine(RectF64 bounds, Color color) => (Bounds, Color) = (bounds, color);

    /// <summary>Gets the place in the layout.</summary>
    public RectF64 Bounds { get; }

    /// <summary>Gets the color.</summary>
    public Color Color { get; }
}
