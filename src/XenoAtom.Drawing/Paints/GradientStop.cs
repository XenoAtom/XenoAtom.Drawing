// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A color at a place of a <see cref="Gradient"/>.</summary>
/// <param name="Offset">Where the color is: 0 is the start of the gradient, 1 its end. It can also be before or after them.</param>
/// <param name="Color">The color.</param>
public readonly record struct GradientStop(double Offset, Color Color);
