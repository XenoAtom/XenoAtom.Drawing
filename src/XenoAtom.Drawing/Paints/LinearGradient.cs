// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>A gradient whose colors change along a line, and are the same across it.</summary>
/// <example>
/// <code>
/// var sky = new LinearGradient(new(0, 0), new(0, 200), Colors.SteelBlue, Colors.White);
/// recorder.FillRect(new RectF64(0, 0, 300, 200), sky);
///
/// // Stripes that fade over into each other, every 20 units
/// recorder.FillEllipse(new RectF64(50, 50, 150, 150), new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold) { Spread = GradientSpread.Reflect });
/// </code>
/// </example>
[DebuggerDisplay("{Start}, {End}, {Stops.Length} stops")]
public sealed class LinearGradient : Gradient
{
    /// <summary>Creates a gradient between two colors.</summary>
    /// <param name="start">Where the first color is, in the space of the shape that is filled.</param>
    /// <param name="end">Where the second color is.</param>
    /// <param name="startColor">The first color.</param>
    /// <param name="endColor">The second color.</param>
    public LinearGradient(PointF64 start, PointF64 end, Color startColor, Color endColor) : this(start, end, [new(0, startColor), new(1, endColor)])
    {
    }

    /// <summary>Creates a gradient with any number of colors.</summary>
    /// <param name="start">Where the offset 0 is, in the space of the shape that is filled.</param>
    /// <param name="end">Where the offset 1 is.</param>
    /// <param name="stops">The colors in their order. Without any, nothing is drawn.</param>
    public LinearGradient(PointF64 start, PointF64 end, ReadOnlySpan<GradientStop> stops) : base(stops) => (Start, End) = (start, end);

    /// <summary>Gets where the offset 0 is.</summary>
    public PointF64 Start { get; }

    /// <summary>Gets where the offset 1 is.</summary>
    public PointF64 End { get; }

    /// <inheritdoc />
    internal override bool IsVisible => base.IsVisible && Start.IsFinite && End.IsFinite;
}
