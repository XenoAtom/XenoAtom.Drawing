// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Finds places on a segment by their distance from its start. A place is a parameter from 0 to 1.</summary>
internal ref struct StrokeRuler
{
    private readonly ref readonly StrokeSegment _segment;
    private readonly ReadOnlySpan<(double End, double Length)> _parts;
    private readonly double _accuracy;

    // The part of a curve where the last distance was.
    private int _index;
    private double _partStart;
    private double _partDistance;

    /// <param name="segment">The segment.</param>
    /// <param name="accuracy">How wrong the length of a part of a curve can be.</param>
    /// <param name="parts">A place for <see cref="StrokeCurve.MaxPartCount"/> parts of a curve.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)] // A line needs nearly nothing
    public StrokeRuler(ref readonly StrokeSegment segment, double accuracy, Span<(double End, double Length)> parts)
    {
        _segment = ref segment;
        _accuracy = accuracy;
        if (segment.IsCurve)
        {
            _parts = Measure(segment.Curve, accuracy, parts, out var length);
            Length = length;
        }
        else
        {
            Length = LengthOf(segment.End - segment.Start);
        }
    }

    /// <summary>Gets the length of the segment.</summary>
    public double Length { get; }

    /// <summary>Gets the place at a distance, which is not smaller than the last one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetParameter(double distance) => _segment.IsCurve ? GetCurveParameter(distance) : distance / Length;

    private double GetCurveParameter(double distance)
    {
        while (_index < _parts.Length - 1 && distance > _partDistance + _parts[_index].Length)
        {
            _partDistance += _parts[_index].Length;
            _partStart = _parts[_index++].End;
        }
        return _segment.Curve.GetParameter(_partStart, _parts[_index].End, _parts[_index].Length, distance - _partDistance, _accuracy);
    }

    /// <summary>Gets the distance of a place.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly double GetDistance(double t) => _segment.IsCurve ? GetCurveDistance(t) : Length * t;

    private static ReadOnlySpan<(double End, double Length)> Measure(in StrokeCurve curve, double accuracy, Span<(double End, double Length)> parts, out double length)
    {
        parts = parts[..curve.Measure(accuracy, parts)];
        length = 0;
        foreach (var part in parts)
        {
            length += part.Length;
        }
        return parts;
    }

    private readonly double GetCurveDistance(double t)
    {
        double distance = 0, start = 0;
        foreach (var part in _parts)
        {
            if (t < part.End)
            {
                return distance + _segment.Curve.GetLength(start, t);
            }
            distance += part.Length;
            start = part.End;
        }
        return distance;
    }

    /// <summary>Gets a length, also in units that are so large or so small that a square has no place in a double.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double LengthOf(SizeF64 way)
    {
        var length2 = way.LengthSquared;
        return length2 is > 1e-280 and < double.PositiveInfinity ? Math.Sqrt(length2) : double.Hypot(way.Width, way.Height);
    }
}
