// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Text;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;
using static XenoAtom.Interop.harfbuzz;
using CharacterFlags = XenoAtom.Drawing.Text.Shaping.ShapedGlyphs.CharacterFlags;

namespace XenoAtom.Drawing.Text;

/// <summary>Finds the glyphs of a text and their places, for programs that make lines of their own.</summary>
/// <remarks>
/// <para>
/// <see cref="TextLayoutBuilder"/> does everything that a paragraph needs. This is the step below it: a piece of text with one font, one direction and
/// one script. <see cref="TextAnalysis"/> says where a paragraph has to be cut into such pieces, and where its lines can end.
/// </para>
/// <para>
/// A shaper remembers the last texts. One that it knows is found without an allocation, also at another place and with another size of the font. One
/// thread at a time can use a shaper. The texts that it made stay valid when it is cleared or disposed.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using var shaper = new TextShaper();
/// var text = shaper.Shape("Hello, world", new TextRange(0, 12), font, default);
/// recorder.DrawGlyphs(text.CreateRun(new PointF64(20, 40)), Colors.Black);
/// </code>
/// </example>
public sealed unsafe class TextShaper : IDisposable
{
    /// <summary>The budget of the cache: some thousands of short texts.</summary>
    internal const long DefaultCacheBudget = 4 * 1024 * 1024;

    /// <summary>HarfBuzz 15 keeps at most 63 bytes of a language tag.</summary>
    private const int MaximumLanguageLength = 63;

    /// <summary>After a text of more characters, the buffer is given back instead of kept.</summary>
    private const int MaximumKeptLength = 1 << 16;

    /// <summary>
    /// A font that makes more glyphs of a character is a broken one. HarfBuzz only stops at 65,536 glyphs, which would take 1.5 MB for each letter of a page. The
    /// most that a usual font needs are the 18 letters of U+FDFA.
    /// </summary>
    internal const int MaximumGlyphsPerCharacter = 64;

    /// <summary>HarfBuzz numbers the syllables of a text from 1 to this number, and then again from 1.</summary>
    private const int MaximumSyllableNumber = 15;

    /// <summary>The circle that shows where the letter of a mark is missing.</summary>
    private const uint DottedCircle = 0x25CC;

    private static readonly SearchValues<char> s_languageCharacters =
        SearchValues.Create("-0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    private readonly long _cacheBudget;
    private readonly ShapedGlyphsPool? _pool;
    private ShapingCache _cache;
    private hb_buffer_t _buffer;
    private bool _isDisposed;
    private string _language = "";
    private hb_language_t _nativeLanguage;

    // The features for parts of the text that is shaped, with places that count from its start
    private TextFeature[] _partFeatures = [];

    /// <summary>Creates a shaper that remembers texts of about 4 MB, which is some thousands of words.</summary>
    public TextShaper()
        : this(DefaultCacheBudget)
    {
    }

    /// <summary>Creates a shaper.</summary>
    /// <param name="cacheBudget">About how many bytes the texts may take that the shaper remembers. With 0, it remembers nothing.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cacheBudget"/> is negative.</exception>
    public TextShaper(long cacheBudget)
        : this(cacheBudget, pool: null)
    {
    }

    /// <summary>Creates a shaper that uses the memory of its texts again, if there is a pool. Its owner never gives one of them away then.</summary>
    internal TextShaper(long cacheBudget, ShapedGlyphsPool? pool)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cacheBudget);
        _cacheBudget = cacheBudget;
        _pool = pool;
        _cache = new ShapingCache(cacheBudget, pool);
    }

    /// <summary>Frees the memory of the native library.</summary>
    ~TextShaper() => DestroyBuffer();

    internal ShapingCache Cache => _cache;

    internal void ThrowIfDisposed(object owner) => ObjectDisposedException.ThrowIf(_isDisposed, owner);

    /// <summary>Forgets all texts. Those that somebody has stay valid.</summary>
    public void Clear() => _cache = new ShapingCache(_cacheBudget, _pool);

    /// <summary>Frees the memory of the native library, and forgets all texts. Those that somebody has stay valid.</summary>
    public void Dispose()
    {
        _isDisposed = true;
        Clear();
        DestroyBuffer();
        GC.SuppressFinalize(this);
    }

    /// <summary>Finds the glyphs of a piece of a paragraph.</summary>
    /// <param name="paragraph">The whole paragraph, because letters outside of the piece can join the ones in it.</param>
    /// <param name="range">The piece. It starts and ends between two characters: <see cref="TextBoundaries.Character"/>.</param>
    /// <param name="font">The font.</param>
    /// <param name="options">The direction, the script and the language.</param>
    /// <returns>The glyphs. What the font does not have is shown as missing, see <see cref="ShapedText.TryFindMissing"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="range"/> is not inside of the paragraph, or <paramref name="options"/> has a value that is not valid.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper is disposed.</exception>
    public ShapedText Shape(ReadOnlySpan<char> paragraph, TextRange range, Font font, in ShapingOptions options) => Shape(paragraph, range, font, options, []);

    /// <summary>Finds the glyphs of a piece of a paragraph, with features for parts of it.</summary>
    /// <remarks>
    /// The letters of the piece join the ones beside it. Nothing else goes over its ends: no ligature, no pair of letters that a font moves closer, and
    /// not the few forms that depend on more than the joining, such as those of the Syriac alaph. So do not cut a word without a need.
    /// </remarks>
    /// <param name="paragraph">The whole paragraph, because letters outside of the piece can join the ones in it.</param>
    /// <param name="range">The piece. It starts and ends between two characters: <see cref="TextBoundaries.Character"/>.</param>
    /// <param name="font">The font.</param>
    /// <param name="options">The direction, the script and the language.</param>
    /// <param name="features">Features for parts of the text. If two are for the same character, the last one counts.</param>
    /// <returns>The glyphs. What the font does not have is shown as missing, see <see cref="ShapedText.TryFindMissing"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="range"/> is not inside of the paragraph, or <paramref name="options"/> has a value that is not valid.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper is disposed.</exception>
    public ShapedText Shape(ReadOnlySpan<char> paragraph, TextRange range, Font font, in ShapingOptions options, ReadOnlySpan<TextFeature> features)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (range.Start < 0 || range.Start > range.End || range.End > paragraph.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, $"The piece must be inside of the paragraph, which has the length {paragraph.Length}.");
        }
        var text = paragraph[range.Start..range.End];
        var isRightToLeft = options.Direction switch
        {
            TextDirection.Automatic => !options.IsVertical && TextAnalysis.GetDirection(text) == TextDirection.RightToLeft,
            TextDirection.LeftToRight => false,
            TextDirection.RightToLeft => true,
            _ => throw new ArgumentOutOfRangeException(nameof(options), "The direction is not a valid value."),
        };
        var script = options.Script ?? FindScript(text);
        if ((uint)script >= (uint)UnicodeData.ScriptCount)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The script is not a valid value.");
        }
        var glyphs = ShapeGlyphs(paragraph, range.Start, range.Length, font, isRightToLeft, options.IsVertical, script, options.Language, features);
        return new ShapedText(glyphs, font, range.Start, range);
    }

    /// <summary>Gets a part of a text as it looks when a line starts and ends there.</summary>
    /// <remarks>
    /// <para>
    /// If the text can be cut at both places, the part has the same glyphs, and this takes no time. If not, the part is shaped again: a ligature becomes
    /// two letters, for example. Then its length can be another one than <see cref="ShapedText.GetAdvance"/> said, so measure the line again.
    /// </para>
    /// <para>
    /// The letters around still count. When a line ends inside of an Arabic word, the letters keep their joined forms, as CSS wants it.
    /// </para>
    /// </remarks>
    /// <param name="text">The text. A part of a part is right too.</param>
    /// <param name="part">The part, inside of the <see cref="ShapedText.Range"/> of the text. It starts and ends between two characters.</param>
    /// <returns>The part, with the font, the features and the language of the text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="part"/> is not inside of the text.</exception>
    /// <exception cref="ObjectDisposedException">The shaper is disposed.</exception>
    public ShapedText Cut(in ShapedText text, TextRange part)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        text.CheckPart(part);
        if (text.CanCutAt(part.Start) && text.CanCutAt(part.End))
        {
            return text.Slice(part);
        }
        var source = text.Source!;
        var start = part.Start - text.Origin;
        var features = ClipFeatures(source.PartFeatures, start, part.Length);
        return new ShapedText(GetGlyphs(source.CreateRequest(start, part.Length, features)), text.Font, part.Start, part);
    }

    /// <summary>Finds the glyphs of a piece of a paragraph, without its place in it.</summary>
    internal ShapedGlyphs ShapeGlyphs(ReadOnlySpan<char> paragraph, int start, int length, Font font, bool isRightToLeft, UnicodeScript script, string? language) =>
        ShapeGlyphs(paragraph, start, length, font, isRightToLeft, isVertical: false, script, language, []);

    private ShapedGlyphs ShapeGlyphs(
        ReadOnlySpan<char> paragraph, int start, int length, Font font, bool isRightToLeft, bool isVertical, UnicodeScript script, string? language,
        ReadOnlySpan<TextFeature> features)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)start, (uint)paragraph.Length, nameof(start));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)length, (uint)(paragraph.Length - start), nameof(length));
        return GetGlyphs(ShapingRequest.Create(
            paragraph,
            start,
            length,
            before: 0,
            after: 0,
            start == 0 && length > 0 && CanBeMark(paragraph),
            font.Instance,
            font.FeatureArray,
            ClipFeatures(features, start, length),
            isRightToLeft,
            isVertical,
            script,
            language is { Length: <= MaximumLanguageLength } ? language : ""));
    }

    /// <summary>Tests whether a text can start with a mark. A letter is none, so a word at the start of a paragraph is the same one as in the middle.</summary>
    private static bool CanBeMark(ReadOnlySpan<char> text)
    {
        if (text[0] < '\u0300')
        {
            return false; // No character before this one is a mark.
        }
        Rune.DecodeFromUtf16(text, out var first, out _);
        return !UnicodeData.GetProperties(first.Value).IsLetter;
    }

    // The result depends on the request alone, and HarfBuzz gets nothing else. So what is found in the cache is right.
    private ShapedGlyphs GetGlyphs(in ShapingRequest request)
    {
        if (!_cache.TryGet(request, out var result))
        {
            result = Shape(request);
            _cache.Add(request, result);
        }
        return result;
    }

    /// <summary>Gets the features for a piece of a text, with places that count from its start. The result is valid until the next call.</summary>
    private ReadOnlySpan<TextFeature> ClipFeatures(ReadOnlySpan<TextFeature> features, int start, int length)
    {
        if (_partFeatures.Length < features.Length)
        {
            _partFeatures = new TextFeature[Math.Max(features.Length, 2 * _partFeatures.Length)];
        }
        return ClipFeatures(features, start, length, _partFeatures);
    }

    private static ReadOnlySpan<TextFeature> ClipFeatures(ReadOnlySpan<TextFeature> features, int start, int length, TextFeature[] result)
    {
        var count = 0;
        foreach (ref readonly var feature in features)
        {
            var range = new TextRange(Math.Clamp(feature.Range.Start, start, start + length) - start, Math.Clamp(feature.Range.End, start, start + length) - start);
            if (range.Length > 0)
            {
                result[count++] = new TextFeature(feature.Feature, range);
            }
        }
        return result.AsSpan(0, count);
    }

    /// <summary>Finds the first script in a text that is not only for signs and marks.</summary>
    internal static UnicodeScript FindScript(ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var script = UnicodeData.GetProperties(rune.Value).Script;
            if (script is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown))
            {
                return script;
            }
        }
        return UnicodeScript.Common;
    }

    private ShapedGlyphs Shape(in ShapingRequest request)
    {
        if (request.Length == 0)
        {
            var empty = Rent(0, 0);
            empty.Start(0, 0, out _, out _, out _);
            return empty.Complete(request);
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
        var isReversed = request.IsVertical ? request.IsRightToLeft : scriptDirection != direction && scriptDirection != hb_direction_t.HB_DIRECTION_INVALID;
        AddText(request, isReversed);
        if (hb_buffer_get_length(buffer) == 0 || hb_buffer_allocation_successful(buffer) == 0)
        {
            DestroyBuffer();
            throw new OutOfMemoryException("There is not enough memory to shape the text.");
        }

        hb_buffer_set_direction(buffer, direction);
        hb_buffer_set_script(buffer, script);
        hb_buffer_set_language(buffer, GetLanguage(request.Language));

        // The last value of a feature counts, so the ones for parts come after the ones for the whole text.
        var featureCount = request.Features.Length + request.PartFeatures.Length;
        using var featureBuffer = featureCount <= 32 ? default : new PooledBuffer<hb_feature_t>(featureCount);
        var features = featureCount <= 32 ? stackalloc hb_feature_t[featureCount] : featureBuffer.Span;
        for (var i = 0; i < request.Features.Length; i++)
        {
            var feature = request.Features[i];
            features[i] = new hb_feature_t { tag = feature.Tag.Value, value = (uint)feature.Value, start = HB_FEATURE_GLOBAL_START, end = HB_FEATURE_GLOBAL_END };
        }
        for (var i = 0; i < request.PartFeatures.Length; i++)
        {
            var (feature, range) = request.PartFeatures[i];
            features[request.Features.Length + i] = new hb_feature_t { tag = feature.Tag.Value, value = (uint)feature.Value, start = (uint)range.Start, end = (uint)range.End };
        }
        var instance = request.Instance.Unbolded;
        hb_shape(instance.Handle, buffer, features);

        // A broken font can make more and more glyphs of a few characters. HarfBuzz stops it, and what is in the buffer has no meaning then.
        var result = hb_buffer_allocation_successful(buffer) != 0 ? ReadBuffer(request, isReversed) : CreateMissing(request);
        if (Math.Max(request.Length, (int)hb_buffer_get_length(buffer)) > MaximumKeptLength || hb_buffer_allocation_successful(buffer) == 0)
        {
            DestroyBuffer();
        }
        GC.KeepAlive(this);
        GC.KeepAlive(instance);
        return request.IsVertical ? TurnGlyphs(request, result) : result;
    }

    /// <summary>
    /// Turns the glyphs of the characters that cannot stand upright, such as a bracket or a long vowel mark, if the font has no other glyph for vertical text.
    /// </summary>
    private ShapedGlyphs TurnGlyphs(in ShapingRequest request, ShapedGlyphs upright)
    {
        ShapedGlyph[]? glyphs = null;
        long[] advances = [];
        bool[] turned = [];
        FontFeature[]? features = null;
        TextFeature[] partFeatures = [];
        TextFeature[] clippedFeatures = [];
        for (int start = 0, end; start < request.Length; start = end)
        {
            end = upright.GetClusterEnd(start);
            if (!HasTurnedCharacter(request.Text[start..end]))
            {
                continue;
            }

            // The font has a glyph for vertical text if the one for horizontal text is another one. So a feature that asks for the first one does not count here.
            if (features is null)
            {
                features = Array.FindAll(request.Features, static feature => !IsForVerticalText(feature));
                partFeatures = Array.FindAll(request.PartFeatures.ToArray(), static feature => !IsForVerticalText(feature.Feature));
                clippedFeatures = new TextFeature[partFeatures.Length];
            }
            var sideways = GetGlyphs(ShapingRequest.Create(
                request.Text, start, end - start, before: 0, after: 0, isParagraphStart: false, request.Instance, features,
                ClipFeatures(partFeatures, start, end - start, clippedFeatures), request.IsRightToLeft, isVertical: false, request.Script, request.Language));
            var (first, count) = upright.FindGlyphs(start, end);
            if (sideways.HasMissingGlyphs || !HasSameGlyphs(sideways.Glyphs, upright.Glyphs.Slice(first, count)))
            {
                continue;
            }

            if (glyphs is null)
            {
                glyphs = upright.Glyphs.ToArray();
                advances = upright.Advances.ToArray();
                turned = new bool[glyphs.Length];
            }

            // As text that lies on its side: the top of the glyph is on the right, and the middle between the ascent and the descent is in the middle of the line.
            ref readonly var metrics = ref request.Instance.UnitMetrics;
            var baseline = (int)Math.Round((metrics.Descent - metrics.Ascent) / 2 * request.Instance.PartsPerEm);
            for (var i = 0; i < count; i++)
            {
                ref readonly var glyph = ref sideways.Glyphs[i];
                glyphs[first + i] = new ShapedGlyph(glyph.Id, start, glyph.Advance, baseline - glyph.OffsetY, glyph.OffsetX);
                turned[first + i] = true;
            }
            sideways.Advances.CopyTo(advances.AsSpan(start));
        }
        return glyphs is null ? upright : upright.WithTurnedGlyphs(request, glyphs, advances, turned);

        static bool IsForVerticalText(FontFeature feature) => feature.Tag.ToString() is "vert" or "vrt2" or "vrtr" or "vkna";

        static bool HasTurnedCharacter(ReadOnlySpan<char> text)
        {
            foreach (var rune in text.EnumerateRunes())
            {
                if (UnicodeData.GetProperties(rune.Value).VerticalOrientation == VerticalOrientation.Tr)
                {
                    return true;
                }
            }
            return false;
        }

        static bool HasSameGlyphs(ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<ShapedGlyph> others)
        {
            if (glyphs.Length != others.Length)
            {
                return false;
            }
            for (var i = 0; i < glyphs.Length; i++)
            {
                if (glyphs[i].Id != others[i].Id)
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>Gives the text to HarfBuzz, with the characters that it joins.</summary>
    /// <param name="request">The request.</param>
    /// <param name="isReversed">
    /// Whether the text has not the direction of its script, or goes up. HarfBuzz turns such a text around before it joins the letters, but not what
    /// stands around it, so that has to change sides here.
    /// </param>
    private void AddText(in ShapingRequest request, bool isReversed)
    {
        var (before, after) = isReversed ? (request.After, request.Before) : (request.Before, request.After);
        Span<char> units = stackalloc char[2];

        // HarfBuzz keeps the characters before the first call and after the last one. The clusters count from the start of the text.
        if (before != 0)
        {
            var length = new Rune(before).EncodeToUtf16(units);
            hb_buffer_add_utf16(_buffer, units[..length], (uint)length, 0);
            if (isReversed && request.IsParagraphStart && IsMark(request.Text) && hb_font_get_nominal_glyph(request.Instance.Handle, DottedCircle, out _) != 0)
            {
                // A mark at the start of a paragraph has no letter, so HarfBuzz puts a dotted circle before it. But it does not do so if something stands
                // before the text, and here that is what stands after it.
                hb_buffer_add(_buffer, DottedCircle, 0);
            }
        }
        hb_buffer_add_utf16(_buffer, request.Text, 0, request.Length);
        if (after != 0)
        {
            hb_buffer_add_utf16(_buffer, units[..new Rune(after).EncodeToUtf16(units)], 0, 0);
        }
    }

    /// <summary>Tests whether the first character is a mark for HarfBuzz.</summary>
    private static bool IsMark(ReadOnlySpan<char> text)
    {
        Rune.DecodeFromUtf16(text, out var first, out _);
        return hb_unicode_general_category(hb_unicode_funcs_get_default(), (uint)first.Value) is
            HB_UNICODE_GENERAL_CATEGORY_NON_SPACING_MARK or HB_UNICODE_GENERAL_CATEGORY_SPACING_MARK or HB_UNICODE_GENERAL_CATEGORY_ENCLOSING_MARK;
    }

    private ShapedGlyphs Rent(int length, int glyphCount) => _pool?.Rent(length, glyphCount) ?? new ShapedGlyphs(length, glyphCount);

    private ShapedGlyphs ReadBuffer(in ShapingRequest request, bool isReversed)
    {
        var infos = hb_buffer_get_glyph_infos(_buffer);
        var positions = hb_buffer_get_glyph_positions(_buffer);
        var result = Rent(request.Length, infos.Length);
        result.Start(request.Length, infos.Length, out var glyphs, out var advances, out var flags);
        var glyphCount = (uint)request.Instance.Face.GlyphCount;
        var clusterCount = 0;
        var hasMissing = false;
        var (lastCluster, count, mostGlyphs) = (-1, 0, 0);
        for (var i = 0; i < glyphs.Length; i++)
        {
            ref readonly var info = ref infos[i];
            ref readonly var position = ref positions[i];
            var cluster = (int)info.cluster;
            count = cluster == lastCluster ? count + 1 : 1;
            lastCluster = cluster;
            mostGlyphs = Math.Max(mostGlyphs, count);

            // A damaged font can give the number of a glyph that it does not have.
            var id = info.codepoint < glyphCount ? info.codepoint : 0;
            var advance = request.IsVertical ? -position.y_advance : position.x_advance;
            glyphs[i] = new ShapedGlyph(id, cluster, advance, position.x_offset, -position.y_offset);
            advances[cluster] += advance;

            ref var flag = ref flags[cluster];
            clusterCount += flag == CharacterFlags.None ? 1 : 0;
            flag |= CharacterFlags.ClusterStart;
            if ((hb_glyph_info_get_glyph_flags(info) & hb_glyph_flags_t.HB_GLYPH_FLAG_UNSAFE_TO_BREAK) != 0)
            {
                flag |= CharacterFlags.UnsafeToCut;
            }
            if (id == 0)
            {
                flag |= CharacterFlags.Missing;
                hasMissing = true;
            }
        }

        if (mostGlyphs > MaximumGlyphsPerCharacter && HasTooManyGlyphs(request.Text, glyphs, flags))
        {
            _pool?.Add(result);
            return CreateMissing(request);
        }
        if (HasWrongFlags(request, isReversed, glyphs))
        {
            MarkUnsafe(flags);
        }
        if (hasMissing || clusterCount < request.Length)
        {
            ReadCharacters(request, glyphs, advances, flags, hasMissing);
        }
        return result.Complete(request);
    }

    /// <summary>
    /// Tests for a cluster with more than <see cref="MaximumGlyphsPerCharacter"/>. The number for the whole text does not count, because a part of the text must
    /// have the same answer.
    /// </summary>
    private static bool HasTooManyGlyphs(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<CharacterFlags> flags)
    {
        for (int first = 0, next; first < glyphs.Length; first = next)
        {
            var start = glyphs[first].Cluster;
            for (next = first + 1; next < glyphs.Length && glyphs[next].Cluster == start; next++)
            {
            }
            var end = start + 1;
            while (end < flags.Length && (flags[end] & CharacterFlags.ClusterStart) == 0)
            {
                end++;
            }
            var limit = 0L;
            foreach (var _ in text[start..end].EnumerateRunes())
            {
                limit += MaximumGlyphsPerCharacter;
            }
            if (next - first > limit)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Tests for a text where HarfBuzz 15 can say that a place is safe to cut although it is not. Cutting it shapes both sides again then, which is
    /// always right. HarfBuzz 15.1.0 still needs all three cases. A newer one that passes the tests without this removes it.
    /// </summary>
    private static bool HasWrongFlags(in ShapingRequest request, bool isReversed, ReadOnlySpan<ShapedGlyph> glyphs)
    {
        // It turns a text around that is against the direction of its script. But it does not do so for a text with digits or flags and without letters, so a
        // part can have another order than the whole. And turned around, a mark can form a syllable with what comes before it in the text. A number is safe.
        var text = request.Text;
        if (isReversed && !HasOnlyDigits(text))
        {
            return true;
        }

        // Of two broken syllables with the same number, the second one does not get its dotted circle. On its own, it has one.
        if (request.Length > MaximumSyllableNumber && CanBreakSyllables(request.Script)
            && hb_font_get_nominal_glyph(request.Instance.Handle, DottedCircle, out var dottedCircle) != 0)
        {
            foreach (ref readonly var glyph in glyphs)
            {
                if (glyph.Id == dottedCircle)
                {
                    return true;
                }
            }
        }

        // A font of emoji deletes the selector after half a flag, and with it goes the mark that the other half depends on the first one.
        for (var start = 0; text[start..].IndexOfAnyInRange('\uFE00', '\uFE0F') is >= 0 and var offset; start += offset + 1)
        {
            var place = start + offset;
            if (place > 1 && text[place - 2] == '\uD83C' && text[place - 1] is >= '\uDDE6' and <= '\uDDFF')
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasOnlyDigits(ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (!Rune.IsDigit(rune))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Tests whether HarfBuzz checks the syllables of a script, and puts a dotted circle into those that are broken.</summary>
    private static bool CanBreakSyllables(UnicodeScript script) => script is not (
        UnicodeScript.Common or UnicodeScript.Latin or UnicodeScript.Greek or UnicodeScript.Cyrillic or UnicodeScript.Armenian or UnicodeScript.Georgian
        or UnicodeScript.Hebrew or UnicodeScript.Ethiopic or UnicodeScript.Arabic or UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana
        or UnicodeScript.Bopomofo or UnicodeScript.Hangul or UnicodeScript.Thai or UnicodeScript.Lao);

    private static void MarkUnsafe(Span<CharacterFlags> flags)
    {
        foreach (ref var flag in flags)
        {
            flag |= CharacterFlags.UnsafeToCut;
        }
    }

    /// <summary>Finds what depends on the characters of the text: the parts of the ligatures, and what must have another font.</summary>
    private static void ReadCharacters(in ShapingRequest request, ReadOnlySpan<ShapedGlyph> glyphs, Span<long> advances, Span<CharacterFlags> flags, bool hasMissing)
    {
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(request.Length);
        using var boundariesBuffer = new PooledBuffer<TextBoundaries>(request.Length + 1);
        var properties = propertiesBuffer.Span;
        var boundaries = boundariesBuffer.Span;
        boundaries.Clear();
        UnicodeData.GetProperties(request.Text, properties);
        ClusterBreaker.Find(properties, boundaries);
        SplitLigatures(request, glyphs, boundaries, advances);
        if (hasMissing)
        {
            SpreadMissing(request, properties, boundaries, flags);
        }
    }

    /// <summary>
    /// Moves the flag for missing glyphs from the clusters to all units of what must have one font. A part of that can have all of its glyphs, so a cut
    /// shapes it again.
    /// </summary>
    private static void SpreadMissing(
        in ShapingRequest request, ReadOnlySpan<CharacterProperties> properties, ReadOnlySpan<TextBoundaries> boundaries, Span<CharacterFlags> flags)
    {
        var isClusterMissing = false;
        for (var start = 0; start < flags.Length;)
        {
            var end = FallbackUnit.GetEnd(properties, boundaries, start, flags.Length);
            var isMissing = false;
            foreach (var flag in flags[start..end])
            {
                if ((flag & CharacterFlags.ClusterStart) != 0)
                {
                    isClusterMissing = (flag & CharacterFlags.Missing) != 0;
                }
                isMissing |= isClusterMissing;
            }

            var kind = !isMissing ? CharacterFlags.None
                : FallbackUnit.FindPrivateUse(request.Text[start..end]) >= 0 ? CharacterFlags.Missing | CharacterFlags.MissingPrivateUse
                : CharacterFlags.Missing;
            foreach (ref var flag in flags[start..end])
            {
                flag = (flag & ~CharacterFlags.Missing) | kind;
            }
            if (isMissing)
            {
                MarkUnsafe(flags[(start + 1)..end]);
            }
            start = end;
        }
    }

    /// <summary>Gives each character of a ligature its part of the advance.</summary>
    private static void SplitLigatures(in ShapingRequest request, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextBoundaries> boundaries, Span<long> advances)
    {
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
                characterCount += (boundaries[place] & TextBoundaries.Character) != 0 ? 1 : 0;
            }
            if (characterCount > 1)
            {
                SplitLigature(request, glyphs[i..next], boundaries[cluster..end], characterCount, advances.Slice(cluster, end - cluster));
            }

            previousCluster = cluster;
            i = next;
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
            if (place == 0 || (boundaries[place] & TextBoundaries.Character) != 0)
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
                if (request.IsVertical)
                {
                    // The font has heights from its lowest caret to its highest one, and the line goes down.
                    origin = left + glyph.OffsetY;
                    carets.Reverse();
                    foreach (ref var caret in carets)
                    {
                        caret = -caret;
                    }
                }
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
    private ShapedGlyphs CreateMissing(in ShapingRequest request)
    {
        var glyphCount = 0;
        foreach (var _ in request.Text.EnumerateRunes())
        {
            glyphCount++;
        }

        var result = Rent(request.Length, glyphCount);
        result.Start(request.Length, glyphCount, out var glyphs, out var advances, out var flags);
        var place = 0;
        for (var i = 0; i < glyphCount; i++)
        {
            var advance = request.Instance.PartsPerEm / 2;
            advances[place] = advance;
            flags[place] = CharacterFlags.ClusterStart;
            glyphs[request.IsRightToLeft ? glyphCount - 1 - i : i] =
                request.IsVertical ? new ShapedGlyph(0, place, advance, -advance / 2, advance) : new ShapedGlyph(0, place, advance, 0, 0);
            Rune.DecodeFromUtf16(request.Text[place..], out _, out var length);
            place += length;
        }

        // A shorter piece may be shaped successfully, so neither side of a cut can have these glyphs.
        foreach (ref var flag in flags)
        {
            flag |= CharacterFlags.UnsafeToCut | CharacterFlags.Missing;
        }
        return result.Complete(request);
    }

    private static hb_direction_t GetDirection(in ShapingRequest request) =>
        request.IsVertical ? (request.IsRightToLeft ? hb_direction_t.HB_DIRECTION_BTT : hb_direction_t.HB_DIRECTION_TTB)
            : request.IsRightToLeft ? hb_direction_t.HB_DIRECTION_RTL : hb_direction_t.HB_DIRECTION_LTR;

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

    private void DestroyBuffer()
    {
        if (_buffer != default)
        {
            hb_buffer_destroy(_buffer);
            _buffer = default;
        }
    }
}
