// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>A gradient whose colors turn around a point, as the <c>conic-gradient</c> of CSS.</summary>
/// <remarks>
/// The angles are in radians from the direction of x, clockwise if y points down. The colors begin at the <see cref="StartAngle"/> and turn to the
/// <see cref="EndAngle"/>. What is left of the circle has the last color, or repeats them, up to a hard change where the first color starts. What is beyond one
/// turn cannot be seen.
/// </remarks>
/// <example>
/// <code>
/// var wheel = new SweepGradient(new(50, 50), [new(0, Colors.Red), new(1.0 / 3, Colors.Lime), new(2.0 / 3, Colors.Blue), new(1, Colors.Red)]);
/// recorder.FillEllipse(new RectF64(0, 0, 100, 100), wheel);
///
/// // conic-gradient(from 45deg, red, blue). CSS counts from the top.
/// var cone = new SweepGradient(new(50, 50), Math.PI / 4 - Math.PI / 2, [new(0, Colors.Red), new(1, Colors.Blue)]) { Interpolation = ColorSpace.EncodedSrgb };
/// </code>
/// </example>
[DebuggerDisplay("{Center}, {StartAngle} to {EndAngle}, {Stops.Length} stops")]
public sealed class SweepGradient : Gradient
{
    /// <summary>Creates a gradient that turns once around a point from the direction of x, with any number of colors.</summary>
    /// <param name="center">The point, in the space of the shape that is filled.</param>
    /// <param name="stops">The colors in their order. Without any, nothing is drawn.</param>
    public SweepGradient(PointF64 center, ReadOnlySpan<GradientStop> stops) : this(center, 0, stops)
    {
    }

    /// <summary>Creates a gradient that turns once around a point from any direction, with any number of colors.</summary>
    /// <param name="center">The point, in the space of the shape that is filled.</param>
    /// <param name="startAngle">The angle at which the first turn starts, which is the offset 0, and ends, which is the offset 1.</param>
    /// <param name="stops">The colors in their order. Without any, nothing is drawn.</param>
    public SweepGradient(PointF64 center, double startAngle, ReadOnlySpan<GradientStop> stops) : base(stops)
    {
        // Beside a huge angle, one turn would be lost.
        startAngle = Math.Abs(startAngle) < 1e6 ? startAngle : startAngle % Math.Tau;
        (Center, StartAngle, EndAngle) = (center, startAngle, startAngle + Math.Tau);
    }

    /// <summary>Creates a gradient between two angles, with any number of colors.</summary>
    /// <param name="center">The point, in the space of the shape that is filled.</param>
    /// <param name="startAngle">The angle at the offset 0.</param>
    /// <param name="endAngle">The angle at the offset 1. It can be smaller: the colors then turn the other way.</param>
    /// <param name="stops">The colors in their order. Without any, nothing is drawn.</param>
    public SweepGradient(PointF64 center, double startAngle, double endAngle, ReadOnlySpan<GradientStop> stops) : base(stops)
        => (Center, StartAngle, EndAngle) = (center, startAngle, endAngle);

    /// <summary>Gets the point.</summary>
    public PointF64 Center { get; }

    /// <summary>Gets the angle at the offset 0, in radians.</summary>
    public double StartAngle { get; }

    /// <summary>Gets the angle at the offset 1, in radians.</summary>
    public double EndAngle { get; }

    /// <summary>
    /// Gets whether the angles of points go from 0 to 2π, as color fonts have it. A point between 0 and the <see cref="StartAngle"/> is before the start then, and
    /// not after the end.
    /// </summary>
    internal bool CountsFromZero { get; init; }

    /// <inheritdoc />
    internal override bool IsVisible => base.IsVisible && Center.IsFinite && double.IsFinite(StartAngle) && double.IsFinite(EndAngle);
}
