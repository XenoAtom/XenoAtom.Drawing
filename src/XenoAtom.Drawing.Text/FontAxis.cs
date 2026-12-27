// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;

namespace XenoAtom.Drawing.Text;

/// <summary>An axis of a variable font: what can change without steps, such as the weight.</summary>
/// <remarks>
/// The values are in the units of OpenType. For the axis <c>slnt</c>, <see cref="Minimum"/>, <see cref="Default"/> and <see cref="Maximum"/> are in
/// degrees with the opposite sign from CSS and <see cref="FontStyle.ObliqueDegrees"/>: negative numbers lean to the right.
/// </remarks>
/// <seealso cref="FontFace.Axes"/>
[DebuggerDisplay("{ToString(),nq}")]
public sealed class FontAxis
{
    internal FontAxis(OpenTypeTag tag, string name, double minimum, double @default, double maximum, bool isHidden)
    {
        Tag = tag;
        Name = name;
        Minimum = minimum;
        Default = @default;
        Maximum = maximum;
        IsHidden = isHidden;
    }

    /// <summary>Gets the tag, such as <c>wght</c>.</summary>
    public OpenTypeTag Tag { get; }

    /// <summary>Gets the name for a user, in English if the font has it, such as <c>Weight</c>. It is empty when the font has none.</summary>
    public string Name { get; }

    /// <summary>Gets the lowest value.</summary>
    public double Minimum { get; }

    /// <summary>Gets the value that the font has when no other one is chosen.</summary>
    public double Default { get; }

    /// <summary>Gets the highest value.</summary>
    public double Maximum { get; }

    /// <summary>Gets whether the font asks not to show this axis to a user.</summary>
    public bool IsHidden { get; }

    /// <summary>Returns a text such as <c>wght: 100..900</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Tag}: {Minimum}..{Maximum}");
}
