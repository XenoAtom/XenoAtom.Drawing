// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>A gradient whose colors turn around a point, as the <c>conic-gradient</c> of CSS.</summary>
/// <remarks>
/// The direction of a point has an angle from 0 to 2π, in radians from the direction of x, clockwise if y points down. No point has another
/// angle, so a gradient that starts below 0 or ends above 2π is only visible in part.
/// </remarks>
/// <example>
/// <code>
/// var wheel = new SweepGradient(new(50, 50), [new(0, Colors.Red), new(1.0 / 3, Colors.Lime), new(2.0 / 3, Colors.Blue), new(1, Colors.Red)]);
/// recorder.FillEllipse(new RectF64(0, 0, 100, 100), wheel);
/// </code>
/// </example>
[DebuggerDisplay("{Center}, {StartAngle} to {EndAngle}, {Stops.Length} stops")]
public sealed class SweepGradient : Gradient
{
    /// <summary>Creates a gradient that turns once around a point, with any number of colors.</summary>
    /// <param name="center">The point, in the space of the shape that is filled.</param>
    /// <param name="stops">The colors in their order. Without any, nothing is drawn.</param>
    public SweepGradient(PointF64 center, ReadOnlySpan<GradientStop> stops) : this(center, 0, Math.Tau, stops)
    {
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

    /// <inheritdoc />
    internal override bool IsVisible => base.IsVisible && Center.IsFinite && double.IsFinite(StartAngle) && double.IsFinite(EndAngle);
}
