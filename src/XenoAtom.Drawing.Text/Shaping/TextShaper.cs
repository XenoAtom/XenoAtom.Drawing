// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Text;
using XenoAtom.Drawing.Text.Unicode;
using static XenoAtom.Interop.harfbuzz;
using CharacterFlags = XenoAtom.Drawing.Text.Shaping.ShapedText.CharacterFlags;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>
/// Finds the glyphs of a text and their places, with HarfBuzz. It remembers the last texts. One thread at a time can use it.
/// </summary>
internal sealed unsafe class TextShaper : IDisposable
{
    /// <summary>The budget of the cache: some thousands of short texts.</summary>
    public const long DefaultCacheBudget = 4 * 1024 * 1024;

    /// <summary>How many characters around a text HarfBuzz looks at.</summary>
    private const int ContextLength = 5;

    /// <summary>HarfBuzz 15 keeps at most 63 bytes of a language tag.</summary>
    private const int MaximumLanguageLength = 63;

    /// <summary>After a text of more characters, the buffer is given back instead of kept.</summary>
    private const int MaximumKeptLength = 1 << 16;

    private static readonly SearchValues<char> s_languageCharacters =
        SearchValues.Create("-0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    private readonly ShapingCache _cache;
    private hb_buffer_t _buffer;
    private bool _isDisposed;
    private string _language = "";
    private hb_language_t _nativeLanguage;

    /// <summary>Creates a shaper whose cache has the default budget.</summary>
    public TextShaper()
        : this(DefaultCacheBudget)
    {
    }

    /// <summary>Creates a shaper.</summary>
    /// <param name="cacheBudget">The number of bytes that the shaped texts in the cache may take, about.</param>
    public TextShaper(long cacheBudget)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cacheBudget);
        _cache = new ShapingCache(cacheBudget);
    }

    ~TextShaper() => DestroyBuffer();

    internal ShapingCache Cache => _cache;

    public void ThrowIfDisposed(object owner) => ObjectDisposedException.ThrowIf(_isDisposed, owner);

    public void Dispose()
    {
        _isDisposed = true;
        DestroyBuffer();
        GC.SuppressFinalize(this);
    }

    /// <summary>Shapes a piece of a paragraph.</summary>
    /// <param name="paragraph">The paragraph. The characters around the piece can change its glyphs, such as letters that join.</param>
    /// <param name="start">The start of the piece, between two clusters.</param>
    /// <param name="length">The length of the piece, which ends between two clusters.</param>
    /// <param name="font">The font.</param>
    /// <param name="isRightToLeft">Whether the piece goes from right to left.</param>
    /// <param name="script">The script of the piece.</param>
    /// <param name="language">The language as a BCP 47 tag, such as <c>sr</c>, or <see langword="null"/>. Tags longer than 63 characters are ignored.</param>
    /// <exception cref="ArgumentOutOfRangeException">The piece is not inside of the paragraph.</exception>
    /// <exception cref="ObjectDisposedException">The shaper is disposed.</exception>
    public ShapedText Shape(ReadOnlySpan<char> paragraph, int start, int length, Font font, bool isRightToLeft, UnicodeScript script, string? language)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)start, (uint)paragraph.Length, nameof(start));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)length, (uint)(paragraph.Length - start), nameof(length));

        // The result depends on the request alone, and HarfBuzz gets nothing else. So what is found in the cache is right.
        var end = start + length;
        var hasContext = CanJoin(script);
        var contextStart = hasContext ? GetContextStart(paragraph, start) : start;
        var contextEnd = hasContext ? GetContextEnd(paragraph, end) : end;
        var request = new ShapingRequest
        {
            Context = paragraph[contextStart..contextEnd],
            Start = start - contextStart,
            Length = length,
            IsParagraphStart = start == 0 && length > 0 && paragraph[0] >= '\u0300', // No character before this one is a mark.
            Instance = font.Instance,
            Features = font.FeatureArray,
            IsRightToLeft = isRightToLeft,
            Script = script,
            Language = language is { Length: <= MaximumLanguageLength } ? language : "",
        };
        if (!_cache.TryGet(request, out var result))
        {
            result = Shape(request);
            _cache.Add(request, result);
        }
        return result;
    }

    private ShapedText Shape(in ShapingRequest request)
    {
        if (request.Length == 0)
        {
            return new ShapedText(request.Instance, request.IsRightToLeft, [], [], []);
        }

        if (_buffer == default)
        {
            _buffer = hb_buffer_create();
        }
        var buffer = _buffer;
        hb_buffer_clear_contents(buffer);
        hb_buffer_set_flags(buffer, request.IsParagraphStart ? hb_buffer_flags_t.HB_BUFFER_FLAG_BOT : hb_buffer_flags_t.HB_BUFFER_FLAG_DEFAULT);
        var direction = GetDirection(request);
        var script = hb_script_from_iso15924_tag(UnicodeData.GetScriptTag(request.Script));
        var scriptDirection = hb_script_get_horizontal_direction(script);
        AddText(request, isReversed: scriptDirection != direction && scriptDirection != hb_direction_t.HB_DIRECTION_INVALID);
        if (hb_buffer_get_length(buffer) == 0 || hb_buffer_allocation_successful(buffer) == 0)
        {
            DestroyBuffer();
            throw new OutOfMemoryException("There is not enough memory to shape the text.");
        }

        hb_buffer_set_direction(buffer, direction);
        hb_buffer_set_script(buffer, script);
        hb_buffer_set_language(buffer, GetLanguage(request.Language));

        var features = request.Features.Length <= 32 ? stackalloc hb_feature_t[request.Features.Length] : new hb_feature_t[request.Features.Length];
        for (var i = 0; i < features.Length; i++)
        {
            var feature = request.Features[i];
            features[i] = new hb_feature_t { tag = feature.Tag.Value, value = (uint)feature.Value, start = HB_FEATURE_GLOBAL_START, end = HB_FEATURE_GLOBAL_END };
        }
        hb_shape(request.Instance.Handle, buffer, features);

        // A broken font can make more and more glyphs of a few characters. HarfBuzz stops it, and what is in the buffer has no meaning then.
        var result = hb_buffer_allocation_successful(buffer) != 0 ? ReadBuffer(request) : CreateMissing(request);
        if (request.Length > MaximumKeptLength || hb_buffer_allocation_successful(buffer) == 0)
        {
            DestroyBuffer();
        }
        GC.KeepAlive(this);
        GC.KeepAlive(request.Instance);
        return result;
    }

    /// <summary>Gives the text to HarfBuzz, with the characters around it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="isReversed">
    /// Whether the text has not the direction of its script. HarfBuzz turns such a text around before it joins the letters, but not what
    /// stands around it, so that has to change sides here.
    /// </param>
    private void AddText(in ShapingRequest request, bool isReversed)
    {
        scoped var before = request.Context[..request.Start];
        scoped var after = request.Context[(request.Start + request.Length)..];
        if (isReversed)
        {
            var other = before;
            before = Reverse(after, stackalloc char[2 * ContextLength]);
            after = Reverse(other, stackalloc char[2 * ContextLength]);
        }

        // HarfBuzz keeps the characters before the first call and after the last one. The clusters count from the start of the text.
        if (!before.IsEmpty)
        {
            hb_buffer_add_utf16(_buffer, before, (uint)before.Length, 0);
        }
        hb_buffer_add_utf16(_buffer, request.Text, 0, request.Length);
        if (!after.IsEmpty)
        {
            hb_buffer_add_utf16(_buffer, after, 0, 0);
        }

        static ReadOnlySpan<char> Reverse(ReadOnlySpan<char> text, Span<char> buffer)
        {
            var end = text.Length;
            foreach (var rune in text.EnumerateRunes())
            {
                end -= rune.EncodeToUtf16(buffer[(end - rune.Utf16SequenceLength)..]);
            }
            return buffer[end..text.Length];
        }
    }

    private ShapedText ReadBuffer(in ShapingRequest request)
    {
        var infos = hb_buffer_get_glyph_infos(_buffer);
        var positions = hb_buffer_get_glyph_positions(_buffer);
        var glyphs = new ShapedGlyph[infos.Length];
        var advances = new long[request.Length];
        var flags = new CharacterFlags[request.Length];
        var glyphCount = (uint)request.Instance.Face.GlyphCount;
        var clusterCount = 0;
        for (var i = 0; i < glyphs.Length; i++)
        {
            ref readonly var info = ref infos[i];
            ref readonly var position = ref positions[i];
            var cluster = (int)info.cluster;

            // A damaged font can give the number of a glyph that it does not have.
            var id = info.codepoint < glyphCount ? info.codepoint : 0;
            glyphs[i] = new ShapedGlyph(id, cluster, position.x_advance, position.x_offset, -position.y_offset);
            advances[cluster] += position.x_advance;

            ref var flag = ref flags[cluster];
            clusterCount += flag == CharacterFlags.None ? 1 : 0;
            flag |= CharacterFlags.ClusterStart;
            if ((hb_glyph_info_get_glyph_flags(info) & hb_glyph_flags_t.HB_GLYPH_FLAG_UNSAFE_TO_BREAK) != 0)
            {
                flag |= CharacterFlags.UnsafeToCut;
            }
            if (id == 0)
            {
                flag |= CharacterFlags.MissingGlyph;
            }
        }

        if (clusterCount < request.Length)
        {
            SplitLigatures(request, glyphs, advances);
        }
        return new ShapedText(request.Instance, request.IsRightToLeft, glyphs, advances, flags);
    }

    /// <summary>Gives each character of a ligature its part of the advance.</summary>
    private static void SplitLigatures(in ShapingRequest request, ReadOnlySpan<ShapedGlyph> glyphs, Span<long> advances)
    {
        var properties = ArrayPool<CharacterProperties>.Shared.Rent(request.Length);
        var boundaries = ArrayPool<TextBoundaries>.Shared.Rent(request.Length + 1);
        try
        {
            boundaries.AsSpan(0, request.Length + 1).Clear();
            UnicodeData.GetProperties(request.Text, properties);
            ClusterBreaker.Find(properties.AsSpan(0, request.Length), boundaries.AsSpan(0, request.Length + 1));

            var previousCluster = request.Length;
            for (var i = 0; i < glyphs.Length;)
            {
                var cluster = glyphs[i].Cluster;
                var next = i + 1;
                while (next < glyphs.Length && glyphs[next].Cluster == cluster)
                {
                    next++;
                }

                // The text of the cluster goes to the next one. In a text from right to left, that is the one before.
                var end = request.IsRightToLeft ? previousCluster : next < glyphs.Length ? glyphs[next].Cluster : request.Length;
                var characterCount = 1;
                for (var place = cluster + 1; place < end; place++)
                {
                    characterCount += (boundaries[place] & TextBoundaries.Cluster) != 0 ? 1 : 0;
                }
                if (characterCount > 1)
                {
                    SplitLigature(request, glyphs[i..next], boundaries.AsSpan(cluster, end - cluster), characterCount, advances.Slice(cluster, end - cluster));
                }

                previousCluster = cluster;
                i = next;
            }
        }
        finally
        {
            ArrayPool<CharacterProperties>.Shared.Return(properties);
            ArrayPool<TextBoundaries>.Shared.Return(boundaries);
        }
    }

    /// <param name="request">The request.</param>
    /// <param name="glyphs">The glyphs of one cluster.</param>
    /// <param name="boundaries">Where the characters of the cluster start.</param>
    /// <param name="characterCount">How many characters a reader sees in the cluster.</param>
    /// <param name="advances">The advances of the cluster. The first one has the whole width.</param>
    private static void SplitLigature(
        in ShapingRequest request, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextBoundaries> boundaries, int characterCount, Span<long> advances)
    {
        var width = advances[0];
        var carets = characterCount <= 64 ? stackalloc int[characterCount - 1] : new int[characterCount - 1];
        var hasCarets = TryGetCarets(request, glyphs, width, carets, out var origin);

        // The carets go from left to right, the characters in the direction of the text.
        var previous = request.IsRightToLeft ? width : 0;
        var character = 0;
        for (var place = 0; place < advances.Length; place++)
        {
            if (place == 0 || (boundaries[place] & TextBoundaries.Cluster) != 0)
            {
                character++;
                var part = request.IsRightToLeft ? characterCount - character : character;
                var caret = part == 0 ? 0 : part == characterCount ? width
                    : hasCarets ? origin + carets[part - 1] : width / characterCount * part + width % characterCount * part / characterCount;
                advances[place] = request.IsRightToLeft ? previous - caret : caret - previous;
                previous = caret;
            }
        }
    }

    /// <summary>Reads the places between the letters of a ligature from the font.</summary>
    private static bool TryGetCarets(in ShapingRequest request, ReadOnlySpan<ShapedGlyph> glyphs, long width, Span<int> carets, out long origin)
    {
        origin = 0;
        long left = 0;
        foreach (ref readonly var glyph in glyphs)
        {
            if (hb_ot_layout_get_ligature_carets(request.Instance.Handle, GetDirection(request), glyph.Id, 0, out _, carets) == (uint)carets.Length)
            {
                origin = left + glyph.OffsetX;
                long previous = 0;
                foreach (var position in carets)
                {
                    var caret = origin + position;
                    if (caret < previous || caret > width)
                    {
                        return false;
                    }
                    previous = caret;
                }
                return true;
            }
            left += glyph.Advance;
        }
        return false;
    }

    /// <summary>Creates a text of which the font has nothing.</summary>
    private static ShapedText CreateMissing(in ShapingRequest request)
    {
        var glyphCount = 0;
        foreach (var _ in request.Text.EnumerateRunes())
        {
            glyphCount++;
        }

        var glyphs = new ShapedGlyph[glyphCount];
        var advances = new long[request.Length];
        var flags = new CharacterFlags[request.Length];
        var place = 0;
        for (var i = 0; i < glyphCount; i++)
        {
            var advance = request.Instance.PartsPerEm / 2;
            advances[place] = advance;
            // A shorter piece may shape successfully, so neither side of a cut can reuse these glyphs.
            flags[place] = CharacterFlags.ClusterStart | CharacterFlags.MissingGlyph | CharacterFlags.UnsafeToCut;
            glyphs[request.IsRightToLeft ? glyphCount - 1 - i : i] = new ShapedGlyph(0, place, advance, 0, 0);
            Rune.DecodeFromUtf16(request.Text[place..], out _, out var length);
            place += length;
        }
        return new ShapedText(request.Instance, request.IsRightToLeft, glyphs, advances, flags);
    }

    private static hb_direction_t GetDirection(in ShapingRequest request) =>
        request.IsRightToLeft ? hb_direction_t.HB_DIRECTION_RTL : hb_direction_t.HB_DIRECTION_LTR;

    private hb_language_t GetLanguage(string language)
    {
        if (_language != language)
        {
            _nativeLanguage = CanBeLanguage(language) ? hb_language_from_string(language) : default;
            _language = language;
        }
        return _nativeLanguage;

        // HarfBuzz never forgets a tag. Reject impossible subtags before interning it.
        static bool CanBeLanguage(ReadOnlySpan<char> tag)
        {
            if (tag.IsEmpty || tag.ContainsAnyExcept(s_languageCharacters))
            {
                return false;
            }
            foreach (var part in tag.Split('-'))
            {
                if (tag[part].Length is 0 or > 8)
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// Tests whether a letter at the end of a text can join the one after it, which changes its glyph. For the scripts here, HarfBuzz does
    /// not look at the characters around, so that the same word is only once in the cache.
    /// </summary>
    internal static bool CanJoin(UnicodeScript script) => script is not (
        UnicodeScript.Common or UnicodeScript.Latin or UnicodeScript.Greek or UnicodeScript.Cyrillic or UnicodeScript.Armenian or UnicodeScript.Georgian
        or UnicodeScript.Hebrew or UnicodeScript.Ethiopic
        or UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Bopomofo or UnicodeScript.Hangul
        or UnicodeScript.Devanagari or UnicodeScript.Bengali or UnicodeScript.Gurmukhi or UnicodeScript.Gujarati or UnicodeScript.Oriya
        or UnicodeScript.Tamil or UnicodeScript.Telugu or UnicodeScript.Kannada or UnicodeScript.Malayalam or UnicodeScript.Sinhala
        or UnicodeScript.Thai or UnicodeScript.Lao or UnicodeScript.Khmer or UnicodeScript.Myanmar or UnicodeScript.Tibetan);

    private static int GetContextStart(ReadOnlySpan<char> text, int start)
    {
        for (var i = 0; i < ContextLength && start > 0; i++)
        {
            start -= start > 1 && char.IsSurrogatePair(text[start - 2], text[start - 1]) ? 2 : 1;
        }
        return start;
    }

    private static int GetContextEnd(ReadOnlySpan<char> text, int end)
    {
        for (var i = 0; i < ContextLength && end < text.Length; i++)
        {
            end += end + 1 < text.Length && char.IsSurrogatePair(text[end], text[end + 1]) ? 2 : 1;
        }
        return end;
    }

    private void DestroyBuffer()
    {
        if (_buffer != default)
        {
            hb_buffer_destroy(_buffer);
            _buffer = default;
        }
    }
}
