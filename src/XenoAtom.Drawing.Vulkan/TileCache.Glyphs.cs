// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The tiles of glyphs. They have entries as those of paths, only their key is another one.
internal sealed partial class TileCache
{
    // A source can keep the file of a font open, so the cache does not hold it. What is in the keys is an object that stands for it.
    private readonly ConditionalWeakTable<GlyphSource, object> _sources = [];
    private UnsafeDictionary<GlyphKey, int> _glyphs = new();
    private UnsafeDictionary<GlyphKey, int> _otherGlyphs = new();

    /// <summary>Gets the object that stands for a source in <see cref="GetTiles(GlyphSource, object, uint, in TilePlacement)"/>.</summary>
    public object GetIdentity(GlyphSource source) => _sources.GetValue(source, static _ => new());

    /// <summary>Gets the tiles of the outline of a glyph.</summary>
    /// <param name="source">What gives the outline.</param>
    /// <param name="identity">What <see cref="GetIdentity"/> gave for it.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="placement">Where it is.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    public int GetTiles(GlyphSource source, object identity, uint glyph, in TilePlacement placement)
    {
        var index = Find(ref _glyphs, new(identity, glyph, placement), placement, out var isNew);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(source, glyph, placement.Matrix, tiles.Region);
        }
        return index;
    }

    /// <summary>What makes the tiles of a glyph.</summary>
    private readonly struct GlyphKey(object identity, uint glyph, in TilePlacement placement) : IEquatable<GlyphKey>
    {
        private readonly object _identity = identity;
        private readonly double _m11 = placement.Matrix.M11;
        private readonly double _m12 = placement.Matrix.M12;
        private readonly double _m21 = placement.Matrix.M21;
        private readonly double _m22 = placement.Matrix.M22;
        private readonly uint _glyph = glyph;
        private readonly uint _fraction = placement.Fraction;

        public bool Equals(GlyphKey other)
            => ReferenceEquals(_identity, other._identity) && _glyph == other._glyph && _fraction == other._fraction
               && _m11 == other._m11 && _m12 == other._m12 && _m21 == other._m21 && _m22 == other._m22;

        public override bool Equals(object? obj) => obj is GlyphKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(_identity), _glyph, _fraction, _m11, _m12, _m21, _m22);
    }
}
