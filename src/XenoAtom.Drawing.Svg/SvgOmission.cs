// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>Something of an SVG file that is not in its picture, or that looks different there.</summary>
/// <param name="Feature">What it is, for a person, such as <c>the element 'foreignObject'</c>.</param>
/// <param name="Line">The line of the first one in the file, from 1.</param>
public readonly record struct SvgOmission(string Feature, int Line)
{
    /// <summary>Returns a text such as <c>line 12: the element 'foreignObject'</c>.</summary>
    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"line {Line}: {Feature}");
}
