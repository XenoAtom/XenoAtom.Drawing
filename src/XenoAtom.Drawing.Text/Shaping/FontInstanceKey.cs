// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>What makes two instances of the same face different.</summary>
/// <param name="coordinates">A value for each axis of the face, inside of its range.</param>
/// <param name="pointSize">The size, or 0 for a face whose glyphs have the same distances at all sizes.</param>
/// <param name="palette">The number of the palette.</param>
/// <param name="paletteColors">The colors that take the place of those of the palette. Nobody changes the array.</param>
/// <param name="bold">How much thicker the strokes are, as a part of the size.</param>
/// <param name="slant">How many units a letter is moved to the right for each unit of its height.</param>
internal readonly struct FontInstanceKey(float[] coordinates, float pointSize, int palette, FontPaletteColor[] paletteColors, float bold, float slant) : IEquatable<FontInstanceKey>
{
    public readonly float[] Coordinates = coordinates;

    public readonly float PointSize = pointSize;

    public readonly int Palette = palette;

    public readonly FontPaletteColor[] PaletteColors = paletteColors;

    public readonly float Bold = bold;

    public readonly float Slant = slant;

    /// <summary>Gets the key of the same instance with the strokes that the font has.</summary>
    public FontInstanceKey WithoutBold() => new(Coordinates, PointSize, Palette, PaletteColors, 0, Slant);

    public bool Equals(FontInstanceKey other)
        => PointSize == other.PointSize && Palette == other.Palette && Bold == other.Bold && Slant == other.Slant && Coordinates.AsSpan().SequenceEqual(other.Coordinates)
            && PaletteColors.AsSpan().SequenceEqual(other.PaletteColors);

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontInstanceKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PointSize);
        hash.Add(Palette);
        hash.Add(Bold);
        hash.Add(Slant);
        foreach (var coordinate in Coordinates)
        {
            hash.Add(coordinate); // Not its bits: 0 and -0 are equal
        }
        foreach (var color in PaletteColors)
        {
            hash.Add(color);
        }
        return hash.ToHashCode();
    }
}
