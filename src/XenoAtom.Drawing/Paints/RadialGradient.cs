// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>A gradient whose colors change from one circle to another, as SVG and the canvas of HTML have it.</summary>
/// <remarks>
/// <para>
/// Each offset has a circle between the two, or beyond them. Where several go through a point, the largest offset counts. If no circle contains
/// the other, some points are on none: nothing is drawn there.
/// </para>
/// <para>For an ellipse, use <see cref="Gradient.Transform"/>.</para>
/// </remarks>
/// <example>
/// <code>
/// var ball = new RadialGradient(new(40, 40), 0, new(50, 50), 50, Colors.White, Colors.SteelBlue);
/// recorder.FillEllipse(new RectF64(0, 0, 100, 100), ball);
/// </code>
/// </example>
[DebuggerDisplay("{StartCenter} {StartRadius}, {EndCenter} {EndRadius}, {Stops.Length} stops")]
public sealed class RadialGradient : Gradient
{
    /// <summary>How far circles in each other are at least apart, as a part of the difference of their radii. Closer ones may touch.</summary>
    internal const double MinDistance = 1e-6;

    /// <summary>Creates a gradient from the center of a circle to its edge.</summary>
    /// <param name="center">The center, in the space of the shape that is filled.</param>
    /// <param name="radius">The radius. If it is negative, nothing is drawn.</param>
    /// <param name="centerColor">The color in the center.</param>
    /// <param name="edgeColor">The color at the edge.</param>
    public RadialGradient(PointF64 center, double radius, Color centerColor, Color edgeColor) : this(center, 0, center, radius, centerColor, edgeColor)
    {
    }

    /// <summary>Creates a gradient from the center of a circle to its edge, with any number of colors.</summary>
    /// <param name="center">The center, in the space of the shape that is filled.</param>
    /// <param name="radius">The radius. If it is negative, nothing is drawn.</param>
    /// <param name="stops">The colors from the center to the edge. Without any, nothing is drawn.</param>
    public RadialGradient(PointF64 center, double radius, ReadOnlySpan<GradientStop> stops) : this(center, 0, center, radius, stops)
    {
    }

    /// <summary>Creates a gradient between two circles.</summary>
    /// <param name="startCenter">The center of the circle with the first color, in the space of the shape that is filled.</param>
    /// <param name="startRadius">Its radius. If it is negative, nothing is drawn.</param>
    /// <param name="endCenter">The center of the circle with the second color.</param>
    /// <param name="endRadius">Its radius. If it is negative, nothing is drawn.</param>
    /// <param name="startColor">The first color.</param>
    /// <param name="endColor">The second color.</param>
    public RadialGradient(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, Color startColor, Color endColor)
        : this(startCenter, startRadius, endCenter, endRadius, [new(0, startColor), new(1, endColor)])
    {
    }

    /// <summary>Creates a gradient between two circles, with any number of colors.</summary>
    /// <param name="startCenter">The center of the circle at the offset 0, in the space of the shape that is filled.</param>
    /// <param name="startRadius">Its radius. If it is negative, nothing is drawn.</param>
    /// <param name="endCenter">The center of the circle at the offset 1.</param>
    /// <param name="endRadius">Its radius. If it is negative, nothing is drawn.</param>
    /// <param name="stops">The colors in their order. Without any, nothing is drawn.</param>
    public RadialGradient(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, ReadOnlySpan<GradientStop> stops) : base(stops)
    {
        (StartCenter, StartRadius, EndCenter, EndRadius) = (startCenter, startRadius, endCenter, endRadius);

        // The squares of very small or large numbers would be 0 or infinite.
        CenterDistance = double.Hypot(endCenter.X - startCenter.X, endCenter.Y - startCenter.Y);
    }

    /// <summary>Gets the center of the circle at the offset 0.</summary>
    public PointF64 StartCenter { get; }

    /// <summary>Gets the radius of the circle at the offset 0.</summary>
    public double StartRadius { get; }

    /// <summary>Gets the center of the circle at the offset 1.</summary>
    public PointF64 EndCenter { get; }

    /// <summary>Gets the radius of the circle at the offset 1.</summary>
    public double EndRadius { get; }

    /// <summary>Gets how far the two centers are apart.</summary>
    internal double CenterDistance { get; }

    /// <inheritdoc />
    internal override bool IsVisible
        => base.IsVisible && StartCenter.IsFinite && EndCenter.IsFinite && double.IsFinite(StartRadius) && double.IsFinite(EndRadius) && Math.Min(StartRadius, EndRadius) >= 0
           && (Math.Max(StartRadius, EndRadius) > 0 || StartCenter == EndCenter);

    // Only if one circle is inside of the other, each point is on some circle. If they touch, there is nothing behind that point. A renderer
    // takes circles that almost touch for that, so this has a margin that is larger.
    /// <inheritdoc />
    internal override bool IsOpaque => base.IsOpaque && CenterDistance < Math.Abs(EndRadius - StartRadius) * (1 - MinDistance);
}
