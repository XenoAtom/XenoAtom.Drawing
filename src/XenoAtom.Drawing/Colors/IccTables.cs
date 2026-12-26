// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The part of an ICC profile that describes colors with tables: curves, a grid of colors, and curves again.</summary>
/// <remarks>
/// Evaluating them is slow. Images are converted with <see cref="Grid"/>, which has the results. The last profiles are kept with their grids,
/// because the photos of a page or of a folder often have the same one.
/// </remarks>
internal sealed class IccTables
{
    private const int MaxKeptCount = 4;

    // The tables of a printer have less than 1 MB. A file of a stranger must not fill the memory for longer than its image.
    private const int MaxKeptLength = 2 << 20;

    // The last one that was used is at the end.
    private static readonly List<IccTables> s_kept = [];

    private readonly byte[] _tag;
    private readonly bool _isLab;

    // The steps of a table, in this order. Each one but the last curves can be missing. All take and give numbers from 0 to 1.
    private ToneCurve[]? _inputCurves;
    private int[] _pointCounts;
    private int _pointStart;

    // 0 if there is no grid
    private int _pointBytes;
    private ToneCurve[]? _middleCurves;
    private ColorSpaceMatrix _matrix;
    private ColorVector _offset;
    private ToneCurve[] _outputCurves = [];

    // From the numbers at the end to Lab or XYZ
    private ColorVector _scale;
    private ColorVector _shift;

    private ColorGrid? _grid;

    private IccTables(ColorModel model, bool isLab, byte[] tag)
    {
        Model = model;
        _isLab = isLab;
        _tag = tag;
        _pointCounts = new int[ChannelCount];
        Array.Fill(_pointCounts, 2);
    }

    /// <summary>Gets what the channels are, red, green and blue, or four inks.</summary>
    public ColorModel Model { get; }

    /// <summary>Gets the number of channels.</summary>
    public int ChannelCount => Model == ColorModel.Cmyk ? 4 : 3;

    /// <summary>Gets the colors of all values. The first call computes them, and others that come at the same time wait for it.</summary>
    public ColorGrid Grid
    {
        get
        {
            if (_grid is { } grid)
            {
                return grid;
            }
            lock (_tag)
            {
                return _grid ??= new(this);
            }
        }
    }

    /// <summary>Reads a table that goes from the channels of an image to colors.</summary>
    /// <param name="tag">The part of the profile, such as <c>A2B0</c>.</param>
    /// <param name="model">What the channels are.</param>
    /// <param name="isLab">Whether the colors are Lab, or XYZ.</param>
    /// <returns><c>null</c> if the table is damaged or of another kind.</returns>
    public static IccTables? TryRead(ReadOnlySpan<byte> tag, ColorModel model, bool isLab)
    {
        if (tag.Length < 32)
        {
            return null;
        }
        lock (s_kept)
        {
            if (FindKept(tag, model, isLab) is { } kept)
            {
                return kept;
            }
        }

        var tables = new IccTables(model, isLab, tag.ToArray());
        if (!(tag.StartsWith("mft1"u8) || tag.StartsWith("mft2"u8) ? tables.TryReadTable() : tag.StartsWith("mAB "u8) && tables.TryReadStages()))
        {
            return null;
        }
        if (tag.Length > MaxKeptLength)
        {
            return tables;
        }
        lock (s_kept)
        {
            // Another thread may have read the same profile meanwhile, such as for the next photo of a page.
            if (FindKept(tag, model, isLab) is { } kept)
            {
                return kept;
            }
            if (s_kept.Count == MaxKeptCount)
            {
                s_kept.RemoveAt(0);
            }
            s_kept.Add(tables);
        }
        return tables;
    }

    // The caller has the lock.
    private static IccTables? FindKept(ReadOnlySpan<byte> tag, ColorModel model, bool isLab)
    {
        for (var i = s_kept.Count - 1; i >= 0; i--)
        {
            var kept = s_kept[i];
            if (kept.Model == model && kept._isLab == isLab && tag.SequenceEqual(kept._tag))
            {
                s_kept.RemoveAt(i);
                s_kept.Add(kept);
                return kept;
            }
        }
        return null;
    }

    /// <summary>Gets the number of points of the table in the direction of a channel. It is 2 if the profile has only curves.</summary>
    public int GetPointCount(int channel) => _pointCounts[channel];

    /// <summary>Gets where a value of a channel is between the first and the last point, from 0 to 1.</summary>
    /// <param name="channel">The channel.</param>
    /// <param name="value">The value, from 0 to 1. For an ink, 1 is as much of it as possible.</param>
    public double GetPosition(int channel, double value) => _inputCurves is null ? value : Evaluate(_inputCurves[channel], value);

    /// <summary>Gets the colors of a grid with other numbers of points than the profile has. They are interpolated in the space of the profile.</summary>
    /// <param name="counts">The number of points for each channel, at least 2. The points of the last channel follow each other.</param>
    /// <returns>The numbers of sRGB, which can be outside of 0 to 1. The alpha is 1.</returns>
    public Vector128<float>[] CreateColors(ReadOnlySpan<int> counts)
    {
        var points = ReadPoints();

        // One channel after the other. Those that lose points come first, so no step has more points than the profile or the result.
        Span<int> current = stackalloc int[counts.Length];
        _pointCounts.CopyTo(current);
        foreach (var isLoss in (ReadOnlySpan<bool>)[true, false])
        {
            for (var channel = 0; channel < counts.Length; channel++)
            {
                if (counts[channel] != current[channel] && counts[channel] < current[channel] == isLoss)
                {
                    points = Resample(points, Multiply(current[..channel]), current[channel], counts[channel], Multiply(current[(channel + 1)..]));
                    current[channel] = counts[channel];
                }
            }
        }
        foreach (ref var point in points.AsSpan())
        {
            var color = GetColor(point);
            point = VectorMath.EncodeSrgb(Vector128.Create((float)color.X, (float)color.Y, (float)color.Z, 0)).WithElement(3, 1);
        }
        return points;
    }

    private static int Multiply(ReadOnlySpan<int> counts)
    {
        var result = 1;
        foreach (var count in counts)
        {
            result *= count;
        }
        return result;
    }

    // Changes the number of points of one channel. The points are blocks for the channels before it, and rows for those behind it.
    private static Vector128<float>[] Resample(Vector128<float>[] points, int before, int oldCount, int newCount, int behind)
    {
        var result = new Vector128<float>[before * newCount * behind];
        var end = 0;
        for (var block = 0; block < before; block++)
        {
            for (var i = 0; i < newCount; i++)
            {
                var (index, rest) = Math.DivRem(i * (oldCount - 1), newCount - 1);
                var first = points.AsSpan((block * oldCount + index) * behind, behind);
                var target = result.AsSpan(end, behind);
                end += behind;
                if (rest == 0)
                {
                    first.CopyTo(target);
                    continue;
                }
                var second = points.AsSpan((block * oldCount + index + 1) * behind, behind);
                var weight = rest / (float)(newCount - 1);
                for (var j = 0; j < target.Length; j++)
                {
                    target[j] = first[j] + (second[j] - first[j]) * weight;
                }
            }
        }
        return result;
    }

    // The way of a point of the grid to a color in linear light with the primaries of sRGB. It can be outside of 0 to 1.
    private ColorVector GetColor(Vector128<float> point)
    {
        var color = new ColorVector(point[0], point[1], point[2]);
        if (_middleCurves is not null)
        {
            color = _matrix * Evaluate(_middleCurves, color);
            color = new(color.X + _offset.X, color.Y + _offset.Y, color.Z + _offset.Z);
        }
        color = Evaluate(_outputCurves, color);
        color = new(color.X * _scale.X + _shift.X, color.Y * _scale.Y + _shift.Y, color.Z * _scale.Z + _shift.Z);
        return ColorSpaceMatrix.XyzD50ToSrgb * (_isLab ? LabToXyz(color) : color);
    }

    private static ColorVector LabToXyz(ColorVector lab)
    {
        var y = (lab.X + 16) / 116;
        var white = ColorSpaceMatrix.D50;
        return new(white.X * Decode(y + lab.Y / 500), white.Y * Decode(y), white.Z * Decode(y - lab.Z / 200));

        static double Decode(double value) => value > 6 / 29.0 ? value * value * value : (value - 16 / 116.0) * (108 / 841.0);
    }

    private static ColorVector Evaluate(ToneCurve[] curves, ColorVector color)
        => new(Evaluate(curves[0], color.X), Evaluate(curves[1], color.Y), Evaluate(curves[2], color.Z));

    // Between two steps, numbers are clipped to the range that a profile can store.
    private static double Evaluate(ToneCurve curve, double value) => Math.Clamp(curve.Evaluate(Math.Clamp(value, 0, 1)), 0, 1);

    // The three numbers of each point, from 0 to 1
    private Vector128<float>[] ReadPoints()
    {
        if (_pointBytes == 0)
        {
            // Without a grid, the results are the channels: the 8 corners of the cube
            return Array.ConvertAll<int, Vector128<float>>([0, 1, 2, 3, 4, 5, 6, 7], static corner => Vector128.Create(corner >> 2, corner >> 1 & 1, corner & 1, 0f));
        }

        var points = new Vector128<float>[Multiply(_pointCounts)];
        var data = _tag.AsSpan(_pointStart, points.Length * 3 * _pointBytes);
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = _pointBytes == 1
                ? Vector128.Create((float)data[i * 3], data[i * 3 + 1], data[i * 3 + 2], 0) / 255
                : Vector128.Create((float)Read(data, i * 3), Read(data, i * 3 + 1), Read(data, i * 3 + 2), 0) / 65535;
        }
        return points;

        static ushort Read(ReadOnlySpan<byte> data, int index) => BinaryPrimitives.ReadUInt16BigEndian(data[(index * 2)..]);
    }

    // The kinds "mft1" and "mft2": a table for each channel, the grid, and a table for each of the three results. Their matrix is only for XYZ.
    private bool TryReadTable()
    {
        ReadOnlySpan<byte> tag = _tag;
        var bytes = tag[3] == '1' ? 1 : 2;
        var start = bytes == 1 ? 48 : 52;
        if (tag.Length < start || tag[8] != ChannelCount || tag[9] != 3)
        {
            return false;
        }
        var (inputLength, outputLength) = bytes == 1 ? (256, 256) : (BinaryPrimitives.ReadUInt16BigEndian(tag[48..]), BinaryPrimitives.ReadUInt16BigEndian(tag[50..]));
        if (inputLength is < 2 or > 4096 || outputLength is < 2 or > 4096)
        {
            return false;
        }
        Span<int> counts = stackalloc int[ChannelCount];
        counts.Fill(tag[10]);
        var pointStart = start + ChannelCount * inputLength * bytes;
        if (!TrySetPoints(counts, pointStart, bytes, out var end) || tag.Length - end < 3 * outputLength * bytes)
        {
            return false;
        }

        _inputCurves = ReadCurves(tag[start..], ChannelCount, inputLength);
        _outputCurves = ReadCurves(tag[end..], 3, outputLength);

        // The version 2 of Lab with 16 bits has 100 at 0xFF00, and not at 0xFFFF.
        SetRange(bytes == 1 ? 1 : 65535 / 65280.0);
        return true;

        ToneCurve[] ReadCurves(ReadOnlySpan<byte> values, int count, int length)
        {
            var curves = new ToneCurve[count];
            for (var i = 0; i < count; i++)
            {
                var points = new ushort[length];
                for (var j = 0; j < length; j++)
                {
                    var index = i * length + j;
                    points[j] = bytes == 1 ? (ushort)(values[index] * 257) : BinaryPrimitives.ReadUInt16BigEndian(values[(index * 2)..]);
                }
                curves[i] = ToneCurve.CreateTable(points);
            }
            return curves;
        }
    }

    // The kind "mAB ": curves and a grid, curves and a matrix, and curves. Only the last ones are always there.
    private bool TryReadStages()
    {
        ReadOnlySpan<byte> tag = _tag;
        if (tag[8] != ChannelCount || tag[9] != 3)
        {
            return false;
        }

        // Where each part begins, or 0
        var outputs = GetStart(tag, 12);
        var matrix = GetStart(tag, 16);
        var middle = GetStart(tag, 20);
        var points = GetStart(tag, 24);
        var inputs = GetStart(tag, 28);

        // A matrix and the curves before it are both there or both not, and so are the points and the curves before them.
        if (matrix == 0 != (middle == 0) || points == 0 != (inputs == 0) || IccReader.ReadCurves(tag[outputs..], 3) is not { } outputCurves)
        {
            return false;
        }
        _outputCurves = outputCurves;
        SetRange(1);

        if (matrix != 0)
        {
            var numbers = tag[matrix..];
            if (numbers.Length < 48 || IccReader.ReadCurves(tag[middle..], 3) is not { } middleCurves)
            {
                return false;
            }
            _middleCurves = middleCurves;

            // Its numbers are stored by rows.
            _matrix = new(new(Read(numbers, 0), Read(numbers, 3), Read(numbers, 6)), new(Read(numbers, 1), Read(numbers, 4), Read(numbers, 7)), new(Read(numbers, 2), Read(numbers, 5), Read(numbers, 8)));
            _offset = new(Read(numbers, 9), Read(numbers, 10), Read(numbers, 11));
        }

        if (points == 0)
        {
            // Without a grid, there are as many channels as results.
            return ChannelCount == 3;
        }
        if (tag.Length - points < 20 || tag[points + 16] is not (1 or 2) || IccReader.ReadCurves(tag[inputs..], ChannelCount) is not { } inputCurves)
        {
            return false;
        }
        _inputCurves = inputCurves;
        Span<int> counts = stackalloc int[ChannelCount];
        for (var i = 0; i < counts.Length; i++)
        {
            counts[i] = tag[points + i];
        }
        return TrySetPoints(counts, points + 20, tag[points + 16], out _);

        static int GetStart(ReadOnlySpan<byte> tag, int index) => (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(tag[index..]), (uint)tag.Length);

        static double Read(ReadOnlySpan<byte> numbers, int index) => IccReader.ReadFixed(numbers[(index * 4)..]);
    }

    // Remembers where the points are, if the profile has them all.
    private bool TrySetPoints(ReadOnlySpan<int> counts, int start, int bytes, out int end)
    {
        end = 0;
        var length = 3L * bytes;
        foreach (var count in counts)
        {
            if (count < 2)
            {
                return false;
            }
            length *= count;
        }
        if (length > _tag.Length - start)
        {
            return false;
        }
        _pointCounts = counts.ToArray();
        _pointStart = start;
        _pointBytes = bytes;
        end = start + (int)length;
        return true;
    }

    // XYZ has 1 at 0x8000 in all kinds.
    private void SetRange(double labFactor)
    {
        const double xyzFactor = 65535 / 32768.0;
        _scale = _isLab ? new(100 * labFactor, 255 * labFactor, 255 * labFactor) : new(xyzFactor, xyzFactor, xyzFactor);
        _shift = _isLab ? new(0, -128, -128) : default;
    }
}
