// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>What all glyphs of a source have in common, if their size on the screen is the same.</summary>
/// <param name="identity">An object that stands for the source. A source can keep the file of a font open, so no key holds it.</param>
/// <param name="matrix">Moves the outlines to pixels. Its translation does not matter.</param>
/// <param name="look">What else makes their pixels.</param>
internal readonly struct GlyphStrike(object identity, in Matrix3x2F64 matrix, GlyphLook look) : IEquatable<GlyphStrike>
{
    private readonly object _identity = identity;
    private readonly double _m11 = matrix.M11;
    private readonly double _m12 = matrix.M12;
    private readonly double _m21 = matrix.M21;
    private readonly double _m22 = matrix.M22;
    private readonly GlyphLook _look = look;

    public bool Equals(GlyphStrike other)
        => ReferenceEquals(_identity, other._identity) && _m11 == other._m11 && _m12 == other._m12 && _m21 == other._m21 && _m22 == other._m22 && _look == other._look;

    public override bool Equals(object? obj) => obj is GlyphStrike other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(_identity), _m11, _m12, _m21, _m22, _look);
}

/// <summary>What makes the image of a small glyph.</summary>
/// <param name="strike">A number for the <see cref="GlyphStrike"/>, below 2^24.</param>
/// <param name="glyph">The number of the glyph.</param>
/// <param name="fraction">Its place within a pixel, from <see cref="SmallGlyphs.GetFraction"/>.</param>
/// <param name="factor">What <see cref="CreateFactor"/> gave, the same number for all keys of a table.</param>
internal readonly struct GlyphImageKey(uint strike, uint glyph, uint fraction, ulong factor) : IEquatable<GlyphImageKey>
{
    // An odd factor gives another product for each number.
    private readonly ulong _value = (((ulong)((strike << 8) | fraction) << 32) | glyph) * factor;

    public bool Equals(GlyphImageKey other) => _value == other._value;

    public override bool Equals(object? obj) => obj is GlyphImageKey other && Equals(other);

    public override int GetHashCode() => (int)(_value >> 32);

    /// <summary>Creates a random factor. A text from the web can choose its glyphs, but it cannot know which ones have the same hash code.</summary>
    public static ulong CreateFactor() => ((ulong)Random.Shared.NextInt64() << 1) | 1;
}
