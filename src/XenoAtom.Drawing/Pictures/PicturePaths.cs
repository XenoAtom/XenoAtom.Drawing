// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// The paths that a recorder has copied from a <see cref="PathBuilder"/>: the verbs and the points of all are in two lists. So a path that is new in each
/// frame needs no object. A finished picture has a <see cref="GeometryPath"/> for each of them, by which a renderer finds its tiles again.
/// </summary>
internal sealed class PicturePaths
{
    private UnsafeList<Entry> _entries = new();
    private UnsafeList<PathVerb> _verbs = new();
    private UnsafeList<PointF64> _points = new();

    public int Count => _entries.Count;

    /// <summary>Gets the bytes of the copies, without spare room in the lists.</summary>
    public long RecordedBytes => (long)Unsafe.SizeOf<Entry>() * _entries.Count + (long)Unsafe.SizeOf<PathVerb>() * _verbs.Count
        + (long)Unsafe.SizeOf<PointF64>() * _points.Count;

    /// <summary>Copies a path. If it is the same as the last one, this one is used again: many paths are filled and then stroked.</summary>
    /// <param name="verbs">The verbs of at least one contour.</param>
    /// <param name="points">The points of all verbs, which are finite.</param>
    /// <param name="bounds">The smallest rectangle around the lines and the curves.</param>
    /// <param name="controlBounds">A rectangle around all the points, as for a finished path.</param>
    /// <returns>Its index, for a <see cref="PictureCommandKind.PathCopy"/>.</returns>
    public int Add(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, RectF64 bounds, RectF64 controlBounds)
    {
        var last = _entries.Count - 1;
        if (last < 0 || !HasSameContent(GetVerbs(last), GetPoints(last), verbs, points))
        {
            _entries.Add(new(bounds, PathData.GetMaxContourLength(controlBounds, points.Length), _verbs.Count, verbs.Length, _points.Count, points.Length));
            PictureLayers.Append(ref _verbs, verbs);
            PictureLayers.Append(ref _points, points);
            last++;
        }
        return last;
    }

    public double GetMaxContourLength(int index) => _entries.UnsafeGetRefAt(index).MaxContourLength;

    public RectF64 GetBounds(int index) => _entries.UnsafeGetRefAt(index).Bounds;

    public ReadOnlySpan<PathVerb> GetVerbs(int index)
    {
        ref readonly var entry = ref _entries.UnsafeGetRefAt(index);
        return _verbs.AsSpan().Slice(entry.FirstVerb, entry.VerbCount);
    }

    public ReadOnlySpan<PointF64> GetPoints(int index)
    {
        ref readonly var entry = ref _entries.UnsafeGetRefAt(index);
        return _points.AsSpan().Slice(entry.FirstPoint, entry.PointCount);
    }

    /// <summary>Removes the last paths.</summary>
    /// <param name="count">How many stay.</param>
    public void RemoveFrom(int count)
    {
        if (count < _entries.Count)
        {
            _verbs.UnsafeSetCount(_entries[count].FirstVerb);
            _points.UnsafeSetCount(_entries[count].FirstPoint);
            _entries.UnsafeSetCount(count);
        }
    }

    /// <summary>Adds all paths of another recorder after the ones that are here.</summary>
    public void Append(PicturePaths other)
    {
        var (count, verbs, points) = (_entries.Count, _verbs.Count, _points.Count);
        PictureLayers.Append(ref _entries, other._entries.AsSpan());
        PictureLayers.Append(ref _verbs, other._verbs.AsSpan());
        PictureLayers.Append(ref _points, other._points.AsSpan());
        if (count > 0)
        {
            foreach (ref var entry in _entries.AsSpan()[count..])
            {
                entry = entry with { FirstVerb = entry.FirstVerb + verbs, FirstPoint = entry.FirstPoint + points };
            }
        }
    }

    /// <summary>Returns whether two paths have the same verbs, and points with the same bits.</summary>
    public static bool HasSameContent(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, ReadOnlySpan<PathVerb> otherVerbs, ReadOnlySpan<PointF64> otherPoints)
        => verbs.Length == otherVerbs.Length && points.Length == otherPoints.Length && MemoryMarshal.AsBytes(points).SequenceEqual(MemoryMarshal.AsBytes(otherPoints))
            && MemoryMarshal.AsBytes(verbs).SequenceEqual(MemoryMarshal.AsBytes(otherVerbs));

    /// <summary>Returns whether another recorder has copied the same paths in the same order.</summary>
    public bool HasSameContent(PicturePaths other)
        => _entries.AsSpan().SequenceEqual(other._entries.AsSpan()) && HasSameContent(_verbs.AsSpan(), _points.AsSpan(), other._verbs.AsSpan(), other._points.AsSpan());

    private readonly record struct Entry(RectF64 Bounds, double MaxContourLength, int FirstVerb, int VerbCount, int FirstPoint, int PointCount);
}

/// <summary>The path of a command or of a clip: an object, or one of the <see cref="PicturePaths"/>. The default value is none.</summary>
internal readonly struct PicturePath
{
    private readonly PicturePaths? _paths;
    private readonly int _index;

    /// <summary>Gets a path that is an object.</summary>
    public PicturePath(GeometryPath path) => Object = path;

    /// <summary>Gets a path of a recorder.</summary>
    public PicturePath(PicturePaths paths, int index) => (_paths, _index) = (paths, index);

    /// <summary>Gets a path that is an object.</summary>
    public static implicit operator PicturePath(GeometryPath path) => new(path);

    /// <summary>Gets whether there is no path.</summary>
    public bool IsNone => Object is null && _paths is null;

    /// <summary>Gets the object, or null for the path of a recorder.</summary>
    public GeometryPath? Object { get; }

    public double MaxContourLength => Object?.MaxContourLength ?? _paths!.GetMaxContourLength(_index);

    public RectF64 Bounds => Object?.Bounds ?? _paths!.GetBounds(_index);

    public ReadOnlySpan<PathVerb> Verbs => Object is null ? _paths!.GetVerbs(_index) : Object.Verbs;

    public ReadOnlySpan<PointF64> Points => Object is null ? _paths!.GetPoints(_index) : Object.Points;

    /// <summary>Returns whether another path has the same lines and curves, wherever both have their points. None is not the same as none.</summary>
    public bool HasSameContent(in PicturePath other)
    {
        var pointsLeft = int.MaxValue;
        return !IsNone && !other.IsNone && HasSameContent(other, ref pointsLeft);
    }

    /// <summary>Returns whether another path has the same lines and curves.</summary>
    /// <param name="other">The other path.</param>
    /// <param name="pointsLeft">How many points can still be compared. If there are more, the answer is <c>false</c>.</param>
    public bool HasSameContent(in PicturePath other, ref int pointsLeft)
    {
        if (ReferenceEquals(Object, other.Object) && ReferenceEquals(_paths, other._paths) && _index == other._index)
        {
            return true;
        }
        var points = Points;
        if (points.Length != other.Points.Length || Bounds != other.Bounds || points.Length > pointsLeft)
        {
            return false;
        }
        pointsLeft -= points.Length;
        return PicturePaths.HasSameContent(Verbs, points, other.Verbs, other.Points);
    }
}
