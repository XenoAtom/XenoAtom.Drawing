// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>A list of points in an array of the shared pool. Give it back with <see cref="Free"/>.</summary>
internal struct PointList
{
    private PointF64[] _points;
    private int _count;

    public PointList(int capacity) => _points = ArrayPool<PointF64>.Shared.Rent(capacity);

    public readonly int Count => _count;

    public readonly ref PointF64 this[int index] => ref _points[index];

    /// <summary>Gets the last point.</summary>
    public readonly ref PointF64 Last => ref _points[_count - 1];

    public readonly Span<PointF64> Points => _points.AsSpan(0, _count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(PointF64 point)
    {
        var points = _points;
        var count = _count;
        if ((uint)count < (uint)points.Length)
        {
            points[count] = point;
            _count = count + 1;
        }
        else
        {
            AddSlow(point);
        }
    }

    /// <summary>Adds some points of the list again.</summary>
    public void Repeat(int start, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Add(_points[start + i]);
        }
    }

    public void AddReversed(ReadOnlySpan<PointF64> points)
    {
        for (var i = points.Length - 1; i >= 0; i--)
        {
            Add(points[i]);
        }
    }

    public void RemoveLast() => _count--;

    public void Clear() => _count = 0;

    public void Free()
    {
        ArrayPool<PointF64>.Shared.Return(_points);
        _points = [];
        _count = 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddSlow(PointF64 point)
    {
        var points = ArrayPool<PointF64>.Shared.Rent(_points.Length * 2);
        Points.CopyTo(points);
        ArrayPool<PointF64>.Shared.Return(_points);
        _points = points;
        _points[_count++] = point;
    }
}
