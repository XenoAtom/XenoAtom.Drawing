// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>
/// Where the light comes from for a <see cref="DiffuseLightFilter"/> and a <see cref="SpecularLightFilter"/>. The default value is a distant light from the right, at the
/// height of the picture.
/// </summary>
/// <remarks>All places are in the space of the layer, and a height is above the picture, towards the viewer. If a number is infinite or <c>NaN</c>, nothing of the layer is drawn.</remarks>
public readonly struct LightSource : IEquatable<LightSource>
{
    /// <summary>How many numbers it has.</summary>
    internal const int NumberCount = 9;

    private const double RadiansPerDegree = Math.PI / 180;

    /// <summary>Gets the kind of light.</summary>
    public LightSourceKind Kind => _kind;

    /// <summary>Gets the direction of a distant light in the picture, in degrees.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is not <see cref="LightSourceKind.Distant"/>.</exception>
    public double AzimuthDegrees => _kind == LightSourceKind.Distant ? _x : throw WrongKind(nameof(AzimuthDegrees), LightSourceKind.Distant);

    /// <summary>Gets the elevation of a distant light in degrees.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is not <see cref="LightSourceKind.Distant"/>.</exception>
    public double ElevationDegrees => _kind == LightSourceKind.Distant ? _y : throw WrongKind(nameof(ElevationDegrees), LightSourceKind.Distant);

    /// <summary>Gets the position of a point light or spot.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is <see cref="LightSourceKind.Distant"/>.</exception>
    public PointF64 Position => _kind is LightSourceKind.Point or LightSourceKind.Spot ? new(_x, _y) : throw WrongKind(nameof(Position));

    /// <summary>Gets the height of a point light or spot.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is <see cref="LightSourceKind.Distant"/>.</exception>
    public double Height => _kind is LightSourceKind.Point or LightSourceKind.Spot ? _z : throw WrongKind(nameof(Height));

    /// <summary>Gets where a spot points.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is not <see cref="LightSourceKind.Spot"/>.</exception>
    public PointF64 Target => _kind == LightSourceKind.Spot ? new(_targetX, _targetY) : throw WrongKind(nameof(Target), LightSourceKind.Spot);

    /// <summary>Gets the height of the target of a spot.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is not <see cref="LightSourceKind.Spot"/>.</exception>
    public double TargetHeight => _kind == LightSourceKind.Spot ? _targetZ : throw WrongKind(nameof(TargetHeight), LightSourceKind.Spot);

    /// <summary>Gets the exponent of a spot.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is not <see cref="LightSourceKind.Spot"/>.</exception>
    public double Exponent => _kind == LightSourceKind.Spot ? _exponent : throw WrongKind(nameof(Exponent), LightSourceKind.Spot);

    /// <summary>Gets the angle of the cone of a spot in degrees.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Kind"/> is not <see cref="LightSourceKind.Spot"/>.</exception>
    public double ConeDegrees => _kind == LightSourceKind.Spot ? _coneDegrees : throw WrongKind(nameof(ConeDegrees), LightSourceKind.Spot);

    private InvalidOperationException WrongKind(string property, LightSourceKind expected)
        => new($"{property} is only available for a {expected} light, not {_kind}.");

    private InvalidOperationException WrongKind(string property)
        => new($"{property} is only available for a Point or Spot light, not {_kind}.");

    internal static LightSource FromNumbers(ReadOnlySpan<double> values)
        => new((LightSourceKind)values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7], values[8]);

    // For a distant light, the two angles. For the others, the place, and the one that a spot points to.
    private readonly LightSourceKind _kind;
    private readonly double _x;
    private readonly double _y;
    private readonly double _z;
    private readonly double _targetX;
    private readonly double _targetY;
    private readonly double _targetZ;
    private readonly double _exponent;
    private readonly double _coneDegrees;

    private LightSource(LightSourceKind kind, double x, double y, double z, double targetX = 0, double targetY = 0, double targetZ = 0, double exponent = 0, double coneDegrees = 0)
        => (_kind, _x, _y, _z, _targetX, _targetY, _targetZ, _exponent, _coneDegrees) = (kind, x, y, z, targetX, targetY, targetZ, exponent, coneDegrees);

    /// <summary>Creates a light that is so far away that it has the same direction everywhere, as <c>feDistantLight</c> of SVG.</summary>
    /// <param name="azimuthDegrees">The direction on the picture: 0 is from the right, and 90 from below.</param>
    /// <param name="elevationDegrees">The angle above the picture: with 90, the light comes from the viewer.</param>
    /// <returns>The light.</returns>
    public static LightSource CreateDistant(double azimuthDegrees, double elevationDegrees) => new(LightSourceKind.Distant, azimuthDegrees, elevationDegrees, 0);

    /// <summary>Creates a light that shines in all directions, as <c>fePointLight</c> of SVG.</summary>
    /// <param name="position">Where it is.</param>
    /// <param name="height">How far it is above the picture.</param>
    /// <returns>The light.</returns>
    public static LightSource CreatePoint(PointF64 position, double height) => new(LightSourceKind.Point, position.X, position.Y, height);

    /// <summary>Creates a light that is strongest in one direction, as <c>feSpotLight</c> of SVG without a <c>limitingConeAngle</c>.</summary>
    /// <param name="position">Where it is.</param>
    /// <param name="height">How far it is above the picture.</param>
    /// <param name="target">Where it points to.</param>
    /// <param name="targetHeight">How far this is above the picture.</param>
    /// <param name="exponent">How fast the light becomes weaker beside this direction: 1 in SVG if there is no other number. One below 0 counts as 0.</param>
    /// <returns>The light.</returns>
    public static LightSource CreateSpot(PointF64 position, double height, PointF64 target, double targetHeight, double exponent)
        => CreateSpot(position, height, target, targetHeight, exponent, 180);

    /// <summary>Creates a light that is strongest in one direction, with a cone that ends it, as <c>feSpotLight</c> of SVG.</summary>
    /// <param name="position">Where it is.</param>
    /// <param name="height">How far it is above the picture.</param>
    /// <param name="target">Where it points to.</param>
    /// <param name="targetHeight">How far this is above the picture.</param>
    /// <param name="exponent">How fast the light becomes weaker beside this direction: 1 in SVG if there is no other number. One below 0 counts as 0.</param>
    /// <param name="coneDegrees">The angle between this direction and the edge of the cone: <c>limitingConeAngle</c> of SVG. The light ends softly there.</param>
    /// <returns>The light.</returns>
    public static LightSource CreateSpot(PointF64 position, double height, PointF64 target, double targetHeight, double exponent, double coneDegrees)
        => new(LightSourceKind.Spot, position.X, position.Y, height, target.X, target.Y, targetHeight, exponent, coneDegrees);

    /// <inheritdoc />
    public bool Equals(LightSource other)
    {
        Span<double> numbers = stackalloc double[2 * NumberCount];
        CopyTo(numbers);
        other.CopyTo(numbers[NumberCount..]);
        for (var i = 0; i < NumberCount; i++)
        {
            if (BitConverter.DoubleToInt64Bits(numbers[i]) != BitConverter.DoubleToInt64Bits(numbers[NumberCount + i]))
            {
                return false;
            }
        }
        return true;
    }

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is LightSource other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        Span<double> numbers = stackalloc double[NumberCount];
        CopyTo(numbers);
        foreach (var number in numbers)
        {
            hash.Add(BitConverter.DoubleToInt64Bits(number));
        }
        return hash.ToHashCode();
    }

    /// <summary>Compares two lights.</summary>
    /// <param name="left">The first light.</param>
    /// <param name="right">The second light.</param>
    /// <returns><c>true</c> if both are of the same kind and have the same numbers.</returns>
    public static bool operator ==(in LightSource left, in LightSource right) => left.Equals(right);

    /// <summary>Compares two lights.</summary>
    /// <param name="left">The first light.</param>
    /// <param name="right">The second light.</param>
    /// <returns><c>true</c> if the kind or a number differs.</returns>
    public static bool operator !=(in LightSource left, in LightSource right) => !left.Equals(right);

    /// <summary>Writes its numbers.</summary>
    internal void CopyTo(Span<double> numbers)
    {
        (numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]) = ((int)_kind, _x, _y, _z, _targetX);
        (numbers[5], numbers[6], numbers[7], numbers[8]) = (_targetY, _targetZ, _exponent, _coneDegrees);
    }

    /// <summary>Gets what a renderer needs of the numbers of a light, still in the space of the layer.</summary>
    /// <param name="numbers">The numbers of <see cref="CopyTo"/>.</param>
    internal static LightNumbers GetNumbers(ReadOnlySpan<double> numbers)
    {
        var kind = (LightSourceKind)numbers[0];
        if (kind == LightSourceKind.Distant)
        {
            var ((sinX, cosX), (sinZ, cosZ)) = (Math.SinCos(numbers[1] * RadiansPerDegree), Math.SinCos(numbers[2] * RadiansPerDegree));
            return new() { Kind = kind, X = cosX * cosZ, Y = sinX * cosZ, Z = sinZ };
        }

        // Half of the way is finite for all numbers. Its longest side becomes 1 first, or the squares of large numbers would be infinite, and the ones of small ones 0.
        var (x, y, z) = (numbers[4] / 2 - numbers[1] / 2, numbers[5] / 2 - numbers[2] / 2, numbers[6] / 2 - numbers[3] / 2);
        var longest = Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), Math.Abs(z));
        (x, y, z) = longest > 0 ? (x / longest, y / longest, z / longest) : default;
        var length = Math.Sqrt(x * x + y * y + z * z);
        length = length > 0 ? 1 / length : 0;
        return new()
        {
            Kind = kind, X = numbers[1], Y = numbers[2], Z = numbers[3], AxisX = x * length, AxisY = y * length, AxisZ = z * length,
            Exponent = Math.Max(numbers[7], 0), Cone = Math.Cos(Math.Min(Math.Abs(numbers[8]), 180) * RadiansPerDegree),
        };
    }
}

/// <summary>What a <see cref="LightSource"/> is.</summary>
public enum LightSourceKind
{
    /// <summary>A direction.</summary>
    Distant,

    /// <summary>A place.</summary>
    Point,

    /// <summary>A place and a direction.</summary>
    Spot,
}

/// <summary>A <see cref="LightSource"/> without angles.</summary>
internal readonly struct LightNumbers
{
    public LightSourceKind Kind { get; init; }

    /// <summary>Where it is, or for a distant light the direction to it, with a length of 1.</summary>
    public double X { get; init; }

    /// <inheritdoc cref="X"/>
    public double Y { get; init; }

    /// <inheritdoc cref="X"/>
    public double Z { get; init; }

    /// <summary>For a spot, where it points to: a direction with a length of 1, or 0 if there is none.</summary>
    public double AxisX { get; init; }

    /// <inheritdoc cref="AxisX"/>
    public double AxisY { get; init; }

    /// <inheritdoc cref="AxisX"/>
    public double AxisZ { get; init; }

    public double Exponent { get; init; }

    /// <summary>The cosine of the angle of the cone.</summary>
    public double Cone { get; init; }
}
