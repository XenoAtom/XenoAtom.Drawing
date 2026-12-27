// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>A curve that gives a number of a color a new value, for a <see cref="ColorCurveFilter"/>. The default value changes nothing.</summary>
/// <remarks>The numbers and the results are from 0 to 1. A curve with an infinite number or <c>NaN</c> draws nothing of the layer.</remarks>
public readonly struct ColorCurve : IEquatable<ColorCurve>
{
    /// <summary>The most values of a table.</summary>
    public const int MaxValueCount = 1024;

    // A color on the way through the steps is a little beside its exact number. If it is so near below a step, it counts as on it.
    internal const double NearStep = 1.0 / 2048;

    // The largest power, such as the one of 0 with an exponent below 0. For a shader, this times a factor is still finite.
    internal const float LargestPower = 1e18f;

    private readonly double[]? _values;

    private ColorCurve(ColorCurveKind kind, double[]? values, double factor = 0, double exponent = 0, double start = 0)
        => (Kind, _values, Factor, Exponent, Start) = (kind, values, factor, exponent, start);

    /// <summary>What it is.</summary>
    internal ColorCurveKind Kind { get; }

    /// <summary>The slope of a line, or the factor of a power.</summary>
    internal double Factor { get; }

    /// <summary>The exponent of a power.</summary>
    internal double Exponent { get; }

    /// <summary>What a line or a power has at 0.</summary>
    internal double Start { get; }

    /// <summary>The values of a table or of steps.</summary>
    internal ReadOnlySpan<double> Values => _values;

    /// <summary>Whether all its numbers are finite.</summary>
    internal bool IsFinite
    {
        get
        {
            foreach (var value in Values)
            {
                if (!double.IsFinite(value))
                {
                    return false;
                }
            }
            return double.IsFinite(Factor) && double.IsFinite(Exponent) && double.IsFinite(Start);
        }
    }

    /// <summary>Creates a curve of straight lines between values, as <c>type="table"</c> of SVG.</summary>
    /// <param name="values">The new numbers for 0, for 1, and for places between them that are as far from each other. Without one, the curve changes nothing.</param>
    /// <exception cref="ArgumentException">There are more than <see cref="MaxValueCount"/> values.</exception>
    public static ColorCurve CreateTable(params ReadOnlySpan<double> values) => Create(ColorCurveKind.Table, values);

    /// <summary>Creates a curve of steps that have the same width, as <c>type="discrete"</c> of SVG.</summary>
    /// <param name="values">The new number of each step. Without one, the curve changes nothing.</param>
    /// <exception cref="ArgumentException">There are more than <see cref="MaxValueCount"/> values.</exception>
    public static ColorCurve CreateSteps(params ReadOnlySpan<double> values) => Create(ColorCurveKind.Steps, values);

    /// <summary>Creates a straight line, as <c>type="linear"</c> of SVG.</summary>
    /// <param name="slope">What a number is multiplied by.</param>
    /// <param name="start">What is added.</param>
    public static ColorCurve CreateLine(double slope, double start) => new(ColorCurveKind.Line, null, slope, 1, start);

    /// <summary>Creates a power, as <c>type="gamma"</c> of SVG: <c>factor * pow(number, exponent) + start</c>.</summary>
    /// <param name="factor">What the power is multiplied by: <c>amplitude</c> of SVG.</param>
    /// <param name="exponent">The exponent. With one below 0, the number 0 gives the largest result.</param>
    /// <param name="start">What is added: <c>offset</c> of SVG.</param>
    public static ColorCurve CreatePower(double factor, double exponent, double start)
        => exponent == 0 || (factor == 0 && double.IsFinite(exponent)) ? CreateLine(0, factor + start) : exponent == 1 ? CreateLine(factor, start) : new(ColorCurveKind.Power, null, factor, exponent, start);

    /// <summary>Gets the new value of a number.</summary>
    /// <param name="number">The number. One outside of 0 to 1 counts as 0 or 1.</param>
    public double GetValue(double number)
    {
        number = Math.Clamp(number, 0, 1);
        var last = Values.Length - 1;
        var value = number;
        switch (Kind)
        {
            case ColorCurveKind.Line:
                value = Factor * number + Start;
                break;
            case ColorCurveKind.Power:
                value = Factor * Math.Min(Math.Pow(number, Exponent), LargestPower) + Start;
                break;
            case ColorCurveKind.Table:
                var place = number * last;
                var index = Math.Min((int)place, last - 1);
                value = last == 0 ? Values[0] : double.Lerp(Values[index], Values[index + 1], place - index);
                break;
            case ColorCurveKind.Steps:
                value = Values[Math.Min((int)((number + NearStep) * Values.Length), last)];
                break;
        }
        return Math.Clamp(value, 0, 1);
    }

    /// <inheritdoc />
    public bool Equals(ColorCurve other)
        => Kind == other.Kind && Factor.Equals(other.Factor) && Exponent.Equals(other.Exponent) && Start.Equals(other.Start) && Values.SequenceEqual(other.Values);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is ColorCurve other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(Factor);
        hash.Add(Exponent);
        hash.Add(Start);
        foreach (var value in Values)
        {
            hash.Add(value);
        }
        return hash.ToHashCode();
    }

    /// <summary>Compares two curves.</summary>
    /// <param name="left">The first curve.</param>
    /// <param name="right">The second curve.</param>
    /// <returns><c>true</c> if both are of the same kind and have the same numbers.</returns>
    public static bool operator ==(ColorCurve left, ColorCurve right) => left.Equals(right);

    /// <summary>Compares two curves.</summary>
    /// <param name="left">The first curve.</param>
    /// <param name="right">The second curve.</param>
    /// <returns><c>true</c> if their kind or a number differs.</returns>
    public static bool operator !=(ColorCurve left, ColorCurve right) => !left.Equals(right);

    private static ColorCurve Create(ColorCurveKind kind, ReadOnlySpan<double> values)
        => values.Length > MaxValueCount ? throw new ArgumentException($"A curve can have at most {MaxValueCount} values.", nameof(values))
            : values.IsEmpty ? default : new(kind, values.ToArray());
}

/// <summary>What a <see cref="ColorCurve"/> is.</summary>
internal enum ColorCurveKind
{
    /// <summary>It changes nothing.</summary>
    None,

    /// <summary>A straight line. The shaders have these four too, and take a line for nothing.</summary>
    Line,

    /// <summary>A power.</summary>
    Power,

    /// <summary>Straight lines between values.</summary>
    Table,

    /// <summary>A value for each part.</summary>
    Steps,
}
