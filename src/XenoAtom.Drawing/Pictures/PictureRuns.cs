// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>
/// The glyphs that a recorder has copied from a <see cref="GlyphSpan"/>, all in the same lists. So a text that is new in each frame needs no object. A finished
/// picture has a <see cref="GlyphRun"/> for each of them, by which a renderer finds its images again.
/// </summary>
internal sealed class PictureRuns
{
    private UnsafeList<Entry> _entries = new();
    private UnsafeList<uint> _glyphs = new();
    private UnsafeList<PointF64> _positions = new();
    private UnsafeList<GlyphRotation> _rotations = new();

    public int Count => _entries.Count;

    /// <summary>Gets the bytes of the copies, without spare room in the lists.</summary>
    public long RecordedBytes => (long)Unsafe.SizeOf<Entry>() * _entries.Count + (long)sizeof(uint) * _glyphs.Count
        + (long)Unsafe.SizeOf<PointF64>() * _positions.Count + (long)Unsafe.SizeOf<GlyphRotation>() * _rotations.Count;

    /// <summary>Copies glyphs.</summary>
    /// <param name="run">The glyphs with their bounds.</param>
    /// <returns>Their index.</returns>
    public int Add(in PictureRun run)
    {
        ref readonly var span = ref run.Span;
        _entries.Add(new(span.Source, span.Size, run.Bounds, run.ReachOfGlyphs, _glyphs.Count, span.Glyphs.Length, _rotations.Count, span.Rotations.Length, span.IsVertical));
        PictureLayers.Append(ref _glyphs, span.Glyphs);
        PictureLayers.Append(ref _positions, span.Positions);
        PictureLayers.Append(ref _rotations, span.Rotations);
        return _entries.Count - 1;
    }

    public PictureRun this[int index]
    {
        get
        {
            ref readonly var entry = ref _entries.UnsafeGetRefAt(index);
            var span = new GlyphSpan(
                entry.Source, entry.Size, _glyphs.AsSpan().Slice(entry.First, entry.Count), _positions.AsSpan().Slice(entry.First, entry.Count),
                _rotations.AsSpan().Slice(entry.FirstRotation, entry.RotationCount)) { IsVertical = entry.IsVertical };
            return new(span, entry.Bounds, entry.ReachOfGlyphs);
        }
    }

    /// <summary>Gets a rectangle around everything that the glyphs draw.</summary>
    public RectF64 GetBounds(int index) => _entries.UnsafeGetRefAt(index).Bounds;

    /// <summary>Removes the last ones.</summary>
    /// <param name="count">How many stay.</param>
    public void RemoveFrom(int count)
    {
        if (count < _entries.Count)
        {
            _glyphs.UnsafeSetCount(_entries[count].First);
            _positions.UnsafeSetCount(_entries[count].First);
            _rotations.UnsafeSetCount(_entries[count].FirstRotation);
            _entries.AsSpan()[count..].Clear(); // Keeps no font alive
            _entries.UnsafeSetCount(count);
        }
    }

    /// <summary>Adds all glyphs of another recorder after the ones that are here.</summary>
    public void Append(PictureRuns other)
    {
        var (count, glyphs, rotations) = (_entries.Count, _glyphs.Count, _rotations.Count);
        PictureLayers.Append(ref _entries, other._entries.AsSpan());
        PictureLayers.Append(ref _glyphs, other._glyphs.AsSpan());
        PictureLayers.Append(ref _positions, other._positions.AsSpan());
        PictureLayers.Append(ref _rotations, other._rotations.AsSpan());
        if (count > 0)
        {
            foreach (ref var entry in _entries.AsSpan()[count..])
            {
                entry = entry with { First = entry.First + glyphs, FirstRotation = entry.FirstRotation + rotations };
            }
        }
    }

    /// <summary>Returns whether another recorder has copied the same glyphs in the same order.</summary>
    public bool HasSameContent(PictureRuns other)
    {
        if (_entries.Count != other._entries.Count)
        {
            return false;
        }
        for (var i = 0; i < _entries.Count; i++)
        {
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            ref readonly var second = ref other._entries.UnsafeGetRefAt(i);
            if (!ReferenceEquals(entry.Source, second.Source) || entry.Size != second.Size || entry.Count != second.Count || entry.RotationCount != second.RotationCount
                || entry.IsVertical != second.IsVertical)
            {
                return false;
            }
        }
        return PictureLayers.HasSameBits(_glyphs.AsSpan(), other._glyphs.AsSpan()) && PictureLayers.HasSameBits(_positions.AsSpan(), other._positions.AsSpan())
            && PictureLayers.HasSameBits(_rotations.AsSpan(), other._rotations.AsSpan());
    }

    private readonly record struct Entry(
        GlyphSource Source, double Size, RectF64 Bounds, double ReachOfGlyphs, int First, int Count, int FirstRotation, int RotationCount, bool IsVertical);
}

/// <summary>The glyphs of a command, from an object or from the <see cref="PictureRuns"/>.</summary>
internal readonly ref struct PictureRun
{
    /// <summary>The glyphs with their places.</summary>
    public readonly GlyphSpan Span;

    /// <summary>A rectangle around everything that they draw.</summary>
    public readonly RectF64 Bounds;

    /// <summary>How far a glyph draws from its origin at most, in the space of a glyph.</summary>
    public readonly double ReachOfGlyphs;

    /// <summary>Gets the glyphs of an object.</summary>
    public PictureRun(GlyphRun run) : this(new GlyphSpan(run), run.Bounds, run.ReachOfGlyphs)
    {
    }

    /// <summary>Gets glyphs whose bounds are known.</summary>
    public PictureRun(GlyphSpan span, RectF64 bounds, double reachOfGlyphs)
    {
        Span = span;
        Bounds = bounds;
        ReachOfGlyphs = reachOfGlyphs;
    }

    /// <summary>Gets glyphs of which only the places are known.</summary>
    public PictureRun(GlyphSpan span)
    {
        Span = span;
        Bounds = span.FindBounds(out ReachOfGlyphs);
    }

    /// <summary>Returns whether other glyphs are the same ones at the same places, bit by bit.</summary>
    /// <param name="other">The other glyphs.</param>
    /// <param name="pointsLeft">How many places can still be compared. If there are more, the answer is <c>false</c>.</param>
    public bool HasSameContent(in PictureRun other, ref int pointsLeft)
    {
        var count = Span.Glyphs.Length;
        if (!ReferenceEquals(Span.Source, other.Span.Source) || Span.Size != other.Span.Size || Span.IsVertical != other.Span.IsVertical || count != other.Span.Glyphs.Length)
        {
            return false;
        }
        if (Span.Glyphs == other.Span.Glyphs && Span.Positions == other.Span.Positions && Span.Rotations == other.Span.Rotations)
        {
            return true; // The same memory
        }
        if (count > pointsLeft)
        {
            return false;
        }
        pointsLeft -= count;
        return Span.Glyphs.SequenceEqual(other.Span.Glyphs) && MemoryMarshal.AsBytes(Span.Positions).SequenceEqual(MemoryMarshal.AsBytes(other.Span.Positions))
            && MemoryMarshal.AsBytes(Span.Rotations).SequenceEqual(MemoryMarshal.AsBytes(other.Span.Rotations));
    }
}
