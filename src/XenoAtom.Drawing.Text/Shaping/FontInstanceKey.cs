// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>What makes two instances of the same face different.</summary>
/// <param name="coordinates">A value for each axis of the face, inside of its range.</param>
/// <param name="pointSize">The size, or 0 for a face whose glyphs have the same distances at all sizes.</param>
/// <param name="palette">The number of the palette.</param>
internal readonly struct FontInstanceKey(float[] coordinates, float pointSize, int palette) : IEquatable<FontInstanceKey>
{
    public readonly float[] Coordinates = coordinates;

    public readonly float PointSize = pointSize;

    public readonly int Palette = palette;

    public bool Equals(FontInstanceKey other) => PointSize == other.PointSize && Palette == other.Palette && Coordinates.AsSpan().SequenceEqual(other.Coordinates);

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontInstanceKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PointSize);
        hash.Add(Palette);
        foreach (var coordinate in Coordinates)
        {
            hash.Add(coordinate); // Not its bits: 0 and -0 are equal
        }
        return hash.ToHashCode();
    }
}
