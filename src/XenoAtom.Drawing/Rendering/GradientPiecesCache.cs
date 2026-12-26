// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Finds the <see cref="GradientPieces"/> for a gradient that is new, but has the colors of an earlier one, as an animation creates it in each frame.</summary>
/// <remarks>
/// <para>
/// A gradient keeps its pieces, so only a new one asks here. Each renderer has a cache of its own, so there is no lock.
/// </para>
/// <para>
/// There are at most <see cref="MaxCount"/> entries with together <see cref="MaxPieces"/> pieces, which are 7 MB. An entry leaves when no new gradient has asked
/// for it for <see cref="MaxAge"/> frames, see <see cref="FrameClock"/>. If there is no place, the ones of earlier frames leave, and otherwise only the
/// gradient keeps the pieces.
/// </para>
/// </remarks>
internal sealed class GradientPiecesCache
{
    internal const int MaxCount = 1024;
    internal const int MaxPieces = 1 << 16;
    internal const int MaxAge = 120;

    // They take turns, because what stays goes into the other one.
    private UnsafeDictionary<Key, Entry> _entries = new();
    private UnsafeDictionary<Key, Entry> _otherEntries = new();
    private int _pieceCount;
    private FrameClock _clock;
    private long _lastSweep;

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _entries.Count;

    /// <summary>Begins a frame, and frees what is too old.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void BeginFrame(FrameExtent extent = FrameExtent.Complete)
    {
        _clock.Begin(extent);
        if (_clock.Frame - _lastSweep >= MaxAge && _entries.Count > 0)
        {
            Sweep(hasNoPlace: false);
        }
    }

    /// <summary>Gets the pieces of a gradient.</summary>
    /// <param name="gradient">The gradient. It keeps them.</param>
    /// <param name="isEncoded">Whether the target has the numbers of sRGB, and not linear light.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GradientPieces GetPieces(Gradient gradient, bool isEncoded) => gradient.GetPieces(isEncoded) ?? AddPieces(gradient, isEncoded);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private GradientPieces AddPieces(Gradient gradient, bool isEncoded)
    {
        var key = new Key(gradient, isEncoded);
        ref var entry = ref _entries.GetValueRefOrNullRef(key, out var exists);
        if (exists)
        {
            entry.LastUse = _clock.Use(entry.LastUse);
            return gradient.KeepPieces(isEncoded, entry.Pieces);
        }

        var pieces = gradient.KeepPieces(isEncoded, new(gradient, isEncoded));
        var count = pieces.Pieces.Length;
        if (!HasPlace(count) && _lastSweep != _clock.Frame)
        {
            Sweep(hasNoPlace: true);
        }
        if (HasPlace(count))
        {
            _entries.Add(key, new() { Pieces = pieces, LastUse = _clock.Use(default) });
            _pieceCount += count;
        }
        return pieces;
    }

    private bool HasPlace(int count) => _entries.Count < MaxCount && _pieceCount + count <= MaxPieces;

    // Keeps only the entries that are not too old, or only the ones of this frame.
    private void Sweep(bool hasNoPlace)
    {
        _lastSweep = _clock.Frame;
        _pieceCount = 0;
        foreach (var (key, entry) in _entries)
        {
            if (hasNoPlace ? entry.LastUse.Frame == _clock.Frame : !_clock.IsOld(entry.LastUse, MaxAge))
            {
                _otherEntries.Add(key, entry);
                _pieceCount += entry.Pieces.Pieces.Length;
            }
        }
        _entries.Clear();
        (_entries, _otherEntries) = (_otherEntries, _entries);
    }

    private struct Entry
    {
        public GradientPieces Pieces;
        public FrameUse LastUse;
    }

    // What the pieces depend on. It has the array of the stops and not the gradient, whose other pieces nobody may need.
    // It compares the fields of a stop and not its bytes: some belong to no field and can contain anything, and 0 and -0 are equal.
    private readonly struct Key : IEquatable<Key>
    {
        private readonly GradientStop[] _stops;
        private readonly int _kind;
        private readonly int _hash;

        public Key(Gradient gradient, bool isEncoded)
        {
            _stops = gradient.StopArray;
            _kind = (int)gradient.Interpolation << 1 | (isEncoded ? 1 : 0);
            var hash = (ulong)(uint)_kind << 32 | (uint)_stops.Length;
            foreach (ref readonly var stop in _stops.AsSpan())
            {
                hash = (BitOperations.RotateLeft(hash, 5) ^ (uint)stop.GetHashCode()) * 0x9E3779B97F4A7C15;
            }
            _hash = (int)(hash >> 32);
        }

        public bool Equals(Key other) => _hash == other._hash && _kind == other._kind && _stops.AsSpan().SequenceEqual(other._stops);

        public override bool Equals(object? obj) => obj is Key other && Equals(other);

        public override int GetHashCode() => _hash;
    }
}
