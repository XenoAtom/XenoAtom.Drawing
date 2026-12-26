// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>
/// The glyphs of a text of one font, direction and script, with the request that they answer. It is immutable. It does not depend on the size of the
/// font or on the place of the text in its paragraph, so <see cref="ShapingCache"/> has one for all of them. <see cref="ShapedText"/> adds both.
/// </summary>
internal sealed class ShapedGlyphs
{
    private static readonly GlyphRotation s_quarterTurn = new(Math.PI / 2);

    private readonly ShapedGlyph[] _glyphs;
    private readonly long[] _advances;
    private readonly CharacterFlags[] _flags;

    // Which glyphs are turned by 90 degrees, in a vertical text that has some
    private readonly bool[]? _turned;

    // The request, for a part that is shaped again
    private readonly string _text;
    private readonly int _before;
    private readonly int _after;
    private readonly bool _isParagraphStart;
    private readonly FontFeature[] _features;
    private readonly TextFeature[] _partFeatures;
    private readonly UnicodeScript _script;
    private readonly string _language;

    public ShapedGlyphs(in ShapingRequest request, ShapedGlyph[] glyphs, long[] advances, CharacterFlags[] flags, bool[]? turned = null)
    {
        _turned = turned;
        _glyphs = glyphs;
        _advances = advances;
        _flags = flags;
        _text = request.Text.ToString();
        _before = request.Before;
        _after = request.After;
        _isParagraphStart = request.IsParagraphStart;
        _features = request.Features;
        _partFeatures = request.PartFeatures.ToArray();
        _script = request.Script;
        _language = request.Language;
        Instance = request.Instance;
        IsRightToLeft = request.IsRightToLeft;
        IsVertical = request.IsVertical;
        foreach (var advance in advances)
        {
            Width += advance;
        }
        HasMissingGlyphs = FindMissing(0).Length > 0;
    }

    [Flags]
    internal enum CharacterFlags : byte
    {
        None = 0,

        /// <summary>The first glyphs of a cluster of the font belong to this place: a letter with its marks, or a ligature.</summary>
        ClusterStart = 1,

        /// <summary>The glyphs before and after this place depend on each other.</summary>
        UnsafeToCut = 2,

        /// <summary>The font does not have what must have one font here: see <see cref="FallbackUnit"/>. All units of it have the flag.</summary>
        Missing = 4,

        /// <summary>What is missing has a private character, for which no other font is right.</summary>
        MissingPrivateUse = 8,
    }

    public FontInstance Instance { get; }

    public bool IsRightToLeft { get; }

    /// <summary>Gets whether the glyphs stand below each other. What is said about left and right is above and below then.</summary>
    public bool IsVertical { get; }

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

    /// <summary>Gets about how many bytes the arrays take.</summary>
    public unsafe long Size =>
        2L * _text.Length + 2L * _language.Length + (long)sizeof(FontFeature) * _features.Length + (long)sizeof(TextFeature) * _partFeatures.Length
        + (long)sizeof(ShapedGlyph) * _glyphs.Length + (sizeof(long) + 1L) * _advances.Length + (_turned?.Length ?? 0);

    /// <summary>Tests whether these are the glyphs for a request.</summary>
    public bool Matches(in ShapingRequest request) =>
        _before == request.Before
        && _after == request.After
        && _isParagraphStart == request.IsParagraphStart
        && IsRightToLeft == request.IsRightToLeft
        && IsVertical == request.IsVertical
        && Instance == request.Instance
        && _script == request.Script
        && request.Text.SequenceEqual(_text)
        && _language == request.Language
        && request.Features.AsSpan().SequenceEqual(_features)
        && request.PartFeatures.SequenceEqual(_partFeatures);

    /// <summary>Tests whether two texts were shaped in the same way. The cache can have forgotten the first one before the second one was shaped.</summary>
    public bool HasSameRequest(ShapedGlyphs other) => ReferenceEquals(this, other) || Matches(other.CreateRequest(0, other.Length, other._partFeatures));

    /// <summary>Creates the request for a part of the text, with the same characters around it.</summary>
    /// <param name="start">The start of the part.</param>
    /// <param name="length">The length of the part.</param>
    /// <param name="partFeatures">The features of <see cref="PartFeatures"/> for the part, with places that count from its start.</param>
    public ShapingRequest CreateRequest(int start, int length, ReadOnlySpan<TextFeature> partFeatures) =>
        ShapingRequest.Create(
            _text, start, length, _before, _after, _isParagraphStart && start == 0, Instance, _features, partFeatures, IsRightToLeft, IsVertical, _script,
            _language);

    /// <summary>Gets the same text with some glyphs that are turned.</summary>
    /// <param name="request">The request of this text.</param>
    /// <param name="glyphs">All glyphs.</param>
    /// <param name="advances">The advances.</param>
    /// <param name="turned">Which glyphs are turned by 90 degrees.</param>
    public ShapedGlyphs WithTurnedGlyphs(in ShapingRequest request, ShapedGlyph[] glyphs, long[] advances, bool[] turned) =>
        new(request, glyphs, advances, _flags, turned);

    /// <summary>Gets the features for parts of the text.</summary>
    public ReadOnlySpan<TextFeature> PartFeatures => _partFeatures;

    /// <summary>Tests whether both sides of a place keep their glyphs when the text is cut there. If not, both have to be shaped again.</summary>
    public bool CanCutAt(int index) =>
        index == 0 || index == _flags.Length || (_flags[index] & (CharacterFlags.ClusterStart | CharacterFlags.UnsafeToCut)) == CharacterFlags.ClusterStart;

    /// <summary>Finds the first text that the font does not have and that ends after a place. Private characters and others are never in one piece.</summary>
    /// <returns>The piece, which can start before the place. It is empty if the font has everything from there on.</returns>
    public TextRange FindMissing(int place)
    {
        const CharacterFlags Kinds = CharacterFlags.Missing | CharacterFlags.MissingPrivateUse;
        while (place < _flags.Length && (_flags[place] & Kinds) == 0)
        {
            place++;
        }
        if (place == _flags.Length)
        {
            return default;
        }

        var (start, end, kind) = (place, place + 1, _flags[place] & Kinds);
        while (start > 0 && (_flags[start - 1] & Kinds) == kind)
        {
            start--;
        }
        while (end < _flags.Length && (_flags[end] & Kinds) == kind)
        {
            end++;
        }
        return new TextRange(start, end);
    }

    /// <summary>Finds the glyphs of a piece of the text, from left to right. A ligature belongs to the piece where its text starts.</summary>
    public (int Start, int Count) FindGlyphs(int start, int end)
    {
        if (start == 0 && end == Length)
        {
            return (0, _glyphs.Length);
        }
        var first = FindFirstGlyph(IsRightToLeft ? end : start);
        return (first, FindFirstGlyph(IsRightToLeft ? start : end) - first);
    }

    /// <inheritdoc cref="FindGlyphs"/>
    public ReadOnlySpan<ShapedGlyph> GetGlyphs(int start, int end)
    {
        var (first, count) = FindGlyphs(start, end);
        return _glyphs.AsSpan(first, count);
    }

    /// <summary>Gives glyphs their places. The space of each unit says where a cluster is, because it has all that was added.</summary>
    /// <param name="start">The start of the text.</param>
    /// <param name="glyphs">Its glyphs.</param>
    /// <param name="scale">The size of the font for each part of <see cref="FontInstance.PartsPerEm"/>.</param>
    /// <param name="origin">The left end of the text.</param>
    /// <param name="advances">The space of each unit of the text.</param>
    /// <param name="ids">Receives the number of each glyph.</param>
    /// <param name="places">Receives the place of each glyph.</param>
    public void CopyGlyphs(
        int start, ReadOnlySpan<ShapedGlyph> glyphs, double scale, PointF64 origin, ReadOnlySpan<double> advances, Span<uint> ids, Span<PointF64> places)
    {
        ids = ids[..glyphs.Length];
        places = places[..glyphs.Length];
        var isRightToLeft = IsRightToLeft;
        var place = isRightToLeft ? advances.Length : 0;
        var edge = 0.0; // Of the cluster: its left side, or its right side in a text from right to left.
        for (var i = 0; i < glyphs.Length;)
        {
            var cluster = glyphs[i].Cluster;
            var next = i;
            var clusterWidth = 0L;
            while (next < glyphs.Length && glyphs[next].Cluster == cluster)
            {
                clusterWidth += glyphs[next++].Advance;
            }

            var index = cluster - start;
            while (isRightToLeft ? place > index : place < index)
            {
                edge += advances[isRightToLeft ? --place : place++];
            }

            // What is added to a cluster stands after it, which is on its left side in a text from right to left.
            var x = isRightToLeft ? edge - clusterWidth * scale : edge;
            for (; i < next; i++)
            {
                ref readonly var glyph = ref glyphs[i];
                ids[i] = glyph.Id;
                places[i] = IsVertical
                    ? new PointF64(origin.X + glyph.OffsetX * scale, origin.Y + (x + glyph.OffsetY * scale))
                    : new PointF64(origin.X + (x + glyph.OffsetX * scale), origin.Y + glyph.OffsetY * scale);
                x += glyph.Advance * scale;
            }
        }
    }

    /// <summary>Gives glyphs their places without anything between them. The sum is exact, so the places do not depend on how long the text is.</summary>
    /// <returns>The width of the glyphs, in parts of the size.</returns>
    /// <inheritdoc cref="CopyGlyphs(int, ReadOnlySpan{ShapedGlyph}, double, PointF64, ReadOnlySpan{double}, Span{uint}, Span{PointF64})"/>
    public static long CopyGlyphs(ReadOnlySpan<ShapedGlyph> glyphs, double scale, PointF64 origin, Span<uint> ids, Span<PointF64> places)
    {
        ids = ids[..glyphs.Length];
        places = places[..glyphs.Length];
        var x = 0L;
        for (var i = 0; i < glyphs.Length; i++)
        {
            ref readonly var glyph = ref glyphs[i];
            ids[i] = glyph.Id;
            places[i] = new PointF64(origin.X + (x + glyph.OffsetX) * scale, origin.Y + glyph.OffsetY * scale);
            x += glyph.Advance;
        }
        return x;
    }

    /// <summary>The same for a vertical text.</summary>
    /// <inheritdoc cref="CopyGlyphs(ReadOnlySpan{ShapedGlyph}, double, PointF64, Span{uint}, Span{PointF64})"/>
    public static void CopyVerticalGlyphs(ReadOnlySpan<ShapedGlyph> glyphs, double scale, PointF64 origin, Span<uint> ids, Span<PointF64> places)
    {
        ids = ids[..glyphs.Length];
        places = places[..glyphs.Length];
        var y = 0L;
        for (var i = 0; i < glyphs.Length; i++)
        {
            ref readonly var glyph = ref glyphs[i];
            ids[i] = glyph.Id;
            places[i] = new PointF64(origin.X + glyph.OffsetX * scale, origin.Y + (y + glyph.OffsetY) * scale);
            y += glyph.Advance;
        }
    }

    /// <summary>Gets how the glyphs of a piece of the text are turned.</summary>
    /// <param name="start">The start of the piece.</param>
    /// <param name="end">Its end.</param>
    /// <param name="rotations">Receives the rotation of each glyph.</param>
    public void CopyRotations(int start, int end, Span<GlyphRotation> rotations)
    {
        var (first, count) = FindGlyphs(start, end);
        rotations = rotations[..count];
        rotations.Clear();
        if (_turned is not null)
        {
            for (var i = 0; i < count; i++)
            {
                if (_turned[first + i])
                {
                    rotations[i] = s_quarterTurn;
                }
            }
        }
    }

    /// <summary>Gets the part of the text that each glyph shows.</summary>
    /// <param name="glyphs">Some of the glyphs.</param>
    /// <param name="offset">What is added to the places of the text.</param>
    /// <param name="clusters">Receives the part for each glyph.</param>
    public void CopyClusters(ReadOnlySpan<ShapedGlyph> glyphs, int offset, Span<TextRange> clusters)
    {
        clusters = clusters[..glyphs.Length];
        var (cluster, part) = (-1, default(TextRange));
        for (var i = 0; i < glyphs.Length; i++)
        {
            if (glyphs[i].Cluster != cluster)
            {
                cluster = glyphs[i].Cluster;
                part = new TextRange(offset + cluster, offset + GetClusterEnd(cluster));
            }
            clusters[i] = part;
        }
    }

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
