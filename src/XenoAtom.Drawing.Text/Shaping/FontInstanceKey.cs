// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>What makes two instances of the same face different.</summary>
/// <param name="coordinates">A value for each axis of the face, inside of its range.</param>
/// <param name="pointSize">The size, or 0 for a face whose glyphs have the same distances at all sizes.</param>
internal readonly struct FontInstanceKey(float[] coordinates, float pointSize) : IEquatable<FontInstanceKey>
{
    public readonly float[] Coordinates = coordinates;

    public readonly float PointSize = pointSize;

    public bool Equals(FontInstanceKey other) => PointSize == other.PointSize && Coordinates.AsSpan().SequenceEqual(other.Coordinates);

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontInstanceKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PointSize);
        hash.AddBytes(MemoryMarshal.AsBytes(Coordinates.AsSpan()));
        return hash.ToHashCode();
    }
}
