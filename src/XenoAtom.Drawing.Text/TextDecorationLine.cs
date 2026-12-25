// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A line below or through a text, as a rectangle to fill.</summary>
/// <param name="Bounds">The place in the layout.</param>
/// <param name="Color">The color.</param>
public readonly record struct TextDecorationLine(RectF64 Bounds, Color Color);
