// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>How the outline of a path is drawn: the width of the line, its joins, its ends and its dashes.</summary>
/// <remarks>
/// <para>All lengths are in the space of the path. A matrix that scales the path makes its line wider too.</para>
/// <para>A stroke with a width that is not larger than 0, or not finite, draws nothing. So does <c>default</c>.</para>
/// </remarks>
/// <example>
/// <code>
/// var thin = new Stroke(1);
/// var dotted = new Stroke(4) { Cap = LineCap.Round, Dashes = [0, 8] };
/// </code>
/// </example>
public readonly struct Stroke : IEquatable<Stroke>
{
    private readonly double[]? _dashes;
    private readonly double? _miterLimit;

    /// <summary>Creates a stroke with miter joins, without caps and without dashes.</summary>
    /// <param name="width">The width of the line. Half of it is on each side of the path.</param>
    public Stroke(double width) => Width = width;

    /// <summary>
    /// Gets the width of the line. Half of it is on each side of the path. A width of 0, a negative one, an infinite one and <c>NaN</c> draw
    /// nothing.
    /// </summary>
    public double Width { get; init; }

    /// <summary>Gets what the line looks like where two segments meet.</summary>
    public LineJoin Join { get; init; }

    /// <summary>
    /// Gets how long a miter can be: the distance between its inner and its outer corner, divided by the width. A longer one becomes a bevel.
    /// The default is 4, enough for angles of 29° and more. Below 1, there are no miters.
    /// </summary>
    public double MiterLimit
    {
        get => _miterLimit ?? 4;
        init => _miterLimit = value;
    }

    /// <summary>Gets what the ends look like.</summary>
    public LineCap Cap { get; init; }

    /// <summary>
    /// Gets the lengths of the dashes and of the gaps between them, in turns: a dash, a gap, a dash... An odd number of lengths is used
    /// twice. If it is empty, the line is solid.
    /// </summary>
    /// <remarks>
    /// The line is also solid if a length is negative, if all are 0, or if a length or the offset is not finite. A dash with a length of 0 is a
    /// dot with round caps, and a square with square caps. The stroke copies the lengths into a new array. So keep a stroke with dashes, for example in a
    /// field, instead of creating it in each frame.
    /// </remarks>
    public ReadOnlySpan<double> Dashes
    {
        get => _dashes;
        init => _dashes = value.IsEmpty ? null : value.ToArray();
    }

    internal double[]? DashArray => _dashes;

    /// <summary>Gets where in <see cref="Dashes"/> each contour starts, as a length. It can be negative.</summary>
    public double DashOffset { get; init; }

    /// <inheritdoc />
    public bool Equals(Stroke other)
        => Width.Equals(other.Width) && Join == other.Join && MiterLimit.Equals(other.MiterLimit) && Cap == other.Cap
           && DashOffset.Equals(other.DashOffset) && Dashes.SequenceEqual(other.Dashes);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Stroke other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Width);
        hash.Add(Join);
        hash.Add(MiterLimit);
        hash.Add(Cap);
        hash.Add(DashOffset);
        foreach (var dash in Dashes)
        {
            hash.Add(dash);
        }
        return hash.ToHashCode();
    }

    /// <summary>Returns whether two strokes draw the same.</summary>
    /// <param name="left">The first stroke.</param>
    /// <param name="right">The second stroke.</param>
    /// <returns><c>true</c> if all their values are equal, also those of the dashes.</returns>
    public static bool operator ==(in Stroke left, in Stroke right) => left.Equals(right);

    /// <summary>Returns whether two strokes draw something different.</summary>
    /// <param name="left">The first stroke.</param>
    /// <param name="right">The second stroke.</param>
    /// <returns><c>true</c> if a value differs.</returns>
    public static bool operator !=(in Stroke left, in Stroke right) => !left.Equals(right);
}
