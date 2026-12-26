// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>
/// A text of one font, direction and script as glyphs, with what a paragraph needs to know about it. It is immutable. It does not depend
/// on the size of the font: the lengths are parts of it.
/// </summary>
internal sealed class ShapedText
{
    private readonly ShapedGlyph[] _glyphs;
    private readonly long[] _advances;
    private readonly CharacterFlags[] _flags;

    internal ShapedText(FontInstance instance, bool isRightToLeft, ShapedGlyph[] glyphs, long[] advances, CharacterFlags[] flags)
    {
        Instance = instance;
        IsRightToLeft = isRightToLeft;
        _glyphs = glyphs;
        _advances = advances;
        _flags = flags;
        foreach (var advance in advances)
        {
            Width += advance;
        }
        foreach (var flag in flags)
        {
            HasMissingGlyphs |= (flag & CharacterFlags.MissingGlyph) != 0;
        }
    }

    [Flags]
    internal enum CharacterFlags : byte
    {
        None = 0,

        /// <summary>The first glyphs of a cluster of the font belong to this place: a letter with its marks, or a ligature.</summary>
        ClusterStart = 1,

        /// <summary>The glyphs before and after this place depend on each other.</summary>
        UnsafeToCut = 2,

        /// <summary>The font does not have the characters of the cluster.</summary>
        MissingGlyph = 4,
    }

    public FontInstance Instance { get; }

    public bool IsRightToLeft { get; }

    /// <summary>Gets the length of the text in UTF-16 units.</summary>
    public int Length => _advances.Length;

    /// <summary>Gets the sum of all advances.</summary>
    public long Width { get; }

    /// <summary>Gets whether the font does not have a part of the text.</summary>
    public bool HasMissingGlyphs { get; }

    /// <summary>Gets the glyphs from left to right, whatever the direction of the text.</summary>
    public ReadOnlySpan<ShapedGlyph> Glyphs => _glyphs;

    /// <summary>
    /// Gets a part of <see cref="Width"/> for each UTF-16 unit. The sum over a piece of text is the space that it takes, so the sum of
    /// all units before a place is the distance of a caret from the start of the text, also inside of a ligature. A grapheme can span
    /// several clusters of the font; only grapheme boundaries are caret positions.
    /// </summary>
    public ReadOnlySpan<long> Advances => _advances;

    /// <summary>Tests whether both sides of a place keep their glyphs when the text is cut there. If not, both have to be shaped again.</summary>
    public bool CanCutAt(int index) =>
        index == 0 || index == _flags.Length || (_flags[index] & (CharacterFlags.ClusterStart | CharacterFlags.UnsafeToCut)) == CharacterFlags.ClusterStart;

    /// <summary>Finds the end of the text whose glyphs start at a place: the place where those of the next text start.</summary>
    public int GetClusterEnd(int start)
    {
        do
        {
            start++;
        }
        while (start < _flags.Length && (_flags[start] & CharacterFlags.ClusterStart) == 0);
        return start;
    }

    /// <summary>Tests whether the glyphs of a cluster start at this place, and the font does not have its characters.</summary>
    public bool IsMissingAt(int index) => (_flags[index] & CharacterFlags.MissingGlyph) != 0;

    /// <summary>Tests whether the font does not have a part of a piece of the text.</summary>
    public bool HasMissing(int start, int end)
    {
        // The glyphs at the start can belong to a cluster that starts before.
        while (start > 0 && (_flags[start] & CharacterFlags.ClusterStart) == 0)
        {
            start--;
        }
        for (var i = start; i < end; i++)
        {
            if (IsMissingAt(i))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Gets the glyphs of a piece of the text, from left to right. <see cref="CanCutAt"/> is true for both of its ends.</summary>
    public ReadOnlySpan<ShapedGlyph> GetGlyphs(int start, int end)
    {
        var first = FindFirstGlyph(IsRightToLeft ? end : start);
        var last = FindFirstGlyph(IsRightToLeft ? start : end);
        return _glyphs.AsSpan(first, last - first);
    }

    /// <summary>Finds the first glyph, from the left, on the right side of a place in the text.</summary>
    private int FindFirstGlyph(int index)
    {
        var low = 0;
        var high = _glyphs.Length;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            var isBefore = IsRightToLeft ? _glyphs[middle].Cluster >= index : _glyphs[middle].Cluster < index;
            if (isBefore)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        return low;
    }
}
