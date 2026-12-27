// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>Keeps the finished pixels of small text over one opaque color: for each pair of colors, one for each coverage that a glyph can have.</summary>
/// <remarks>
/// An image of a glyph has 256 coverages, and a page of text has a few pairs of colors. So a pixel is looked up, and nobody blends floats and converts
/// them. The tables are made by the same kernels as the pixels of a cell, and have the same bits. If each color of a pixel has a coverage of its own, each
/// one takes its bits from another entry of a table for such text, because there the weight depends on each color too.
/// </remarks>
internal sealed class TextColors
{
    private const int CoverageCount = byte.MaxValue + 1;

    // The hash of a pair of colors says which eight tables it can have. The one that was not used for longest is replaced. With fewer, the dozen colors of
    // a program text could push each other out.
    private const int TableCount = 64;
    private const int TablesPerSet = 8;
    private const int SetShift = 3;

    // Making a table takes about as long as drawing a cell. A text in which each letter has another color must not pay for both.
    private const int UsesWithoutTable = 3;

    private readonly Pair[] _pairs = new Pair[TableCount];
    private readonly uint[] _hashes = new uint[TableCount];
    private uint[] _pixels = [];
    private uint _time;

    // The table that was found last, or -1. Most glyphs have the same colors as the one before.
    private int _lastTable = -1;
    private (BitmapFormat Format, BlendSpace BlendSpace, float Weight) _look;

    /// <summary>Begins to draw into a target. If its pixels are other ones than those of the last target, all tables are forgotten.</summary>
    /// <param name="target">The target.</param>
    /// <param name="weight">How much the weight of a text is corrected, from 0 to 1.</param>
    public void Begin(in CellTarget target, float weight)
    {
        var look = (target.Format, target.BlendSpace, weight);
        if (_look != look)
        {
            _look = look;
            _pairs.AsSpan().Clear();
            _hashes.AsSpan().Clear();
            _lastTable = -1;
        }
    }

    /// <summary>Gets the pixel for each coverage from 0 to 255.</summary>
    /// <param name="target">The target of <see cref="Begin"/>.</param>
    /// <param name="ground">The color below the text. Its alpha is 1.</param>
    /// <param name="text">The color of the text, multiplied by its alpha.</param>
    /// <param name="hasSubpixels">Whether each color of a pixel has a coverage of its own.</param>
    /// <param name="pixels">Gets the pixels, as the target has them.</param>
    /// <returns><c>false</c> if this pair of colors is too new for a table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet(in CellTarget target, Vector4 ground, Vector4 text, bool hasSubpixels, out ReadOnlySpan<uint> pixels)
    {
        var last = _lastTable;
        if (last >= 0 && _pairs[last].IsFor(ground, text, hasSubpixels))
        {
            pixels = _pixels.AsSpan(last * CoverageCount, CoverageCount);
            return true;
        }
        return TryFind(target, ground, text, hasSubpixels, out pixels);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryFind(in CellTarget target, Vector4 ground, Vector4 text, bool hasSubpixels, out ReadOnlySpan<uint> pixels)
    {
        _lastTable = -1;
        var hash = GetHash(ground, text);
        var firstTable = (int)(hash >> (32 - SetShift)) * TablesPerSet;
        var index = FindTable(hash, firstTable);
        if (index < 0 || !_pairs[index].IsFor(ground, text, hasSubpixels))
        {
            index = index < 0 ? FindOldestTable(firstTable) : index;
            _hashes[index] = hash;
            _pairs[index] = new() { Ground = ground, Text = text, HasSubpixels = hasSubpixels };
        }

        if (_pixels.Length == 0)
        {
            _pixels = new uint[TableCount * CoverageCount]; // Not later: the first table can be made after many frames
        }
        ref var pair = ref _pairs[index];
        pair.LastUse = ++_time;
        var isNew = pair.UseCount <= UsesWithoutTable;
        if (isNew && ++pair.UseCount <= UsesWithoutTable)
        {
            pixels = default;
            return false;
        }
        var table = _pixels.AsSpan(index * CoverageCount, CoverageCount);
        if (isNew)
        {
            Make(target, pair, _look.Weight, table);
        }
        pixels = table;
        _lastTable = index;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GetHash(Vector4 ground, Vector4 text)
    {
        // Many colors differ only in the highest bits of their floats. A product brings them together in its own ones.
        var bits = ground.AsVector128().AsUInt32() * Vector128.Create(0x9E3779B1u, 0x85EBCA77u, 0xC2B2AE3Du, 0x27D4EB2Fu)
            + text.AsVector128().AsUInt32() * Vector128.Create(0x165667B1u, 0x2545F491u, 0xD6E8FEB9u, 0xA0761D65u);
        bits ^= bits >>> 15;
        return Vector128.Sum(bits) * 0x9E3779B1u;
    }

    // Finds the table with a hash in a set, or returns -1. No hash is there twice.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FindTable(uint hash, int firstTable)
    {
        ref var hashes = ref MemoryMarshal.GetReference(_hashes.AsSpan(firstTable, TablesPerSet));
        var all = Vector128.Create(hash);
        var found = Vector128.Narrow(Vector128.Equals(Vector128.LoadUnsafe(ref hashes), all), Vector128.Equals(Vector128.LoadUnsafe(ref hashes, 4), all)).ExtractMostSignificantBits();
        return found == 0 ? -1 : firstTable + BitOperations.TrailingZeroCount(found);
    }

    private int FindOldestTable(int firstTable)
    {
        var oldest = firstTable;
        for (var i = firstTable + 1; i < firstTable + TablesPerSet; i++)
        {
            oldest = _pairs[i].LastUse < _pairs[oldest].LastUse ? i : oldest;
        }
        return oldest;
    }

    // Draws the text over 256 pixels, one with each coverage.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Make(in CellTarget target, in Pair pair, float weight, Span<uint> pixels)
    {
        const int tileSize = TileBuilder.TileSize;
        Span<float> coverage = stackalloc float[CoverageCount];
        CellGlyphs.GetCoverages(coverage);
        Span<float> cell = stackalloc float[TileBlendKernels.CellLength];
        TileBlendKernels.Fill(cell, pair.Ground);
        if (pair.HasSubpixels)
        {
            Span<float> coverages = stackalloc float[3 * CoverageCount];
            for (var part = 0; part < 3; part++)
            {
                coverage.CopyTo(coverages[(part * CoverageCount)..]);
            }
            Span<float> texts = stackalloc float[TileBlendKernels.CellLength];
            TileBlendKernels.Fill(texts, pair.Text);
            TextKernels.BlendSubpixels(cell, coverages, texts, weight, TileBox.All, isOpaque: true);
        }
        else
        {
            if (weight > 0)
            {
                TextKernels.ApplyWeight(coverage, TextKernels.GetLight(pair.Text), weight, TileBox.All);
            }
            TileBlendKernels.Blend(cell, coverage, pair.Text, TileBox.All, isOpaque: true);
        }
        Span<Vector4> colors = stackalloc Vector4[CoverageCount];
        for (var i = 0; i < colors.Length; i++)
        {
            var red = i / tileSize * 4 * tileSize + i % tileSize;
            colors[i] = new(cell[red], cell[red + tileSize], cell[red + 2 * tileSize], 1);
        }
        target.ConvertOpaque(colors, MemoryMarshal.AsBytes(pixels));
    }

    private struct Pair
    {
        public Vector4 Ground;
        public Vector4 Text;
        public uint LastUse;
        public int UseCount;
        public bool HasSubpixels;

        public readonly bool IsFor(Vector4 ground, Vector4 text, bool hasSubpixels) => Ground == ground && Text == text && HasSubpixels == hasSubpixels;
    }
}
