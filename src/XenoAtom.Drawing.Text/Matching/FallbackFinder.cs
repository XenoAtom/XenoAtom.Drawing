// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>
/// Finds a font for a text that another font does not have. The answer depends on the arguments only, not on earlier questions. One thread at a time can use
/// a finder. It keeps the fonts for the last kinds of text, because a text asks the same for each of its words.
/// </summary>
/// <param name="sets">The fonts to choose from. An earlier set goes before a later one.</param>
/// <param name="fonts">The fonts that the collection has made.</param>
/// <param name="shaper">A shaper, which has the last word: a font can have all characters of a sequence and still not the sequence.</param>
internal sealed class FallbackFinder(Lazy<FontSet>[] sets, FallbackFonts fonts, TextShaper shaper)
{
    /// <summary>How many fonts of a set are shaped with, after all of the known families. More would take long for a text that no font can show.</summary>
    private const int MaximumAttempts = 8;

    /// <summary>How many kinds of text are kept: some scripts in some styles.</summary>
    private const int MaximumListCount = 8;

    private readonly FallbackList?[] _lists = new FallbackList?[MaximumListCount];
    private int _nextList;

    /// <summary>What a font must have.</summary>
    private readonly ref struct Question
    {
        public required ReadOnlySpan<char> Text { get; init; }

        public required string? Language { get; init; }

        /// <summary>The characters that the font must have.</summary>
        public required ReadOnlySpan<int> Characters { get; init; }

        public required UnicodeScript Script { get; init; }

        public required bool IsEmoji { get; init; }

        /// <summary>The number of characters that a reader sees.</summary>
        public required int VisibleCount { get; init; }

        /// <summary>Whether the text is one character that a font shows with the glyph it has for it. If not, the text must be shaped.</summary>
        public required bool IsCharacter { get; init; }

        /// <summary>Whether a font can also have the parts of a character, such as a letter and its accent.</summary>
        public bool CanHaveParts { get; init; }

        /// <summary>Tests whether a font can have the text.</summary>
        public bool IsIn(FontCoverage coverage)
        {
            if (!CanHaveParts)
            {
                return coverage.ContainsAll(Characters);
            }
            foreach (var character in Characters)
            {
                if (!HasParts(coverage, character))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>Finds a font for the start of a text, and how much of the text it has.</summary>
    /// <remarks>
    /// The font is the best one for the first unit. It goes on as long as it has the next unit too. Each unit is asked alone, so the font of a character
    /// depends neither on what comes after it nor on the direction of the text.
    /// </remarks>
    /// <param name="text">The text, which is not empty.</param>
    /// <param name="request">What the font should be like.</param>
    /// <param name="length">Receives the length of the text that the font has, or that no font has. It is at least one unit.</param>
    /// <returns>A font, or <see langword="null"/> if none has the start of the text.</returns>
    public Font? FindRun(scoped in FallbackText text, in FontRequest request, out int length)
    {
        length = text.GetUnitEnd(0);
        var first = text.Slice(0, length);
        var isEmoji = first.IsEmoji;
        var font = Find(first, isEmoji, request);
        while (length < text.Length)
        {
            var next = text.Slice(length, text.GetUnitEnd(length));
            var isNextEmoji = next.IsEmoji;

            // A font with all the parts of an emoji need not have the picture, so each emoji can have another font.
            var isSame = font is null ? Find(next, isNextEmoji, request) is null
                : isEmoji ? isNextEmoji && Find(next, isEmoji: true, request) == font
                : !isNextEmoji && HasText(font, next, request);
            if (!isSame)
            {
                break;
            }
            length += next.Length;
        }
        return font;
    }

    /// <summary>Finds a font that has a whole text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="request">What the font should be like.</param>
    /// <param name="language">The language as a tag of BCP 47, or <see langword="null"/>.</param>
    /// <returns>A font, or <see langword="null"/> if none has the text.</returns>
    public Font? Find(ReadOnlySpan<char> text, in FontRequest request, string? language)
    {
        if (text.IsEmpty)
        {
            return null;
        }
        using var propertiesBuffer = text.Length <= 64 ? default : new PooledBuffer<CharacterProperties>(text.Length);
        using var boundariesBuffer = text.Length <= 64 ? default : new PooledBuffer<TextBoundaries>(text.Length + 1);
        var properties = text.Length <= 64 ? stackalloc CharacterProperties[text.Length] : propertiesBuffer.Span;
        var boundaries = text.Length <= 64 ? stackalloc TextBoundaries[text.Length + 1] : boundariesBuffer.Span;
        boundaries.Clear();
        UnicodeData.GetProperties(text, properties);
        ClusterBreaker.Find(properties, boundaries);
        var fallbackText = new FallbackText { Text = text, Properties = properties, Boundaries = boundaries, Language = language };
        return Find(fallbackText, fallbackText.IsEmoji, request);
    }

    /// <summary>Finds a font that has a whole text, which is not empty.</summary>
    /// <remarks>
    /// A font before the best one of a letter does not have this letter. So if all letters of a word have the same best font, it is also that of the word,
    /// and nothing has to be shaped. The picture of an emoji is more than its characters.
    /// </remarks>
    private Font? Find(scoped in FallbackText text, bool isEmoji, in FontRequest request)
    {
        if (!(isEmoji ? IsCharacter(text) : HasOnlyCharacters(text)))
        {
            return Search(text, isEmoji, request);
        }
        var list = GetList(text.Properties[0].Script, text.Language, isEmoji, request);
        Font? font = null;
        for (int start = 0, end; start < text.Length; start = end)
        {
            end = start + 1 < text.Length && text.Properties[start + 1].IsTrailingUnit ? start + 2 : start + 1;
            var character = GetCharacter(text, start);
            if (!list.TryGetFont(character, out var next))
            {
                next = Search(text.Slice(start, end), isEmoji, request);
                list.SetFont(character, next);
            }
            if (start > 0 && next != font)
            {
                return Search(text, isEmoji, request);
            }
            font = next;
        }
        return font;
    }

    /// <summary>Finds the font for a text without the answers of its list.</summary>
    private Font? Search(scoped in FallbackText text, bool isEmoji, in FontRequest request)
    {
        if (FallbackUnit.FindPrivateUse(text.Text) >= 0)
        {
            return null;
        }

        using var charactersBuffer = text.Length <= 64 ? default : new PooledBuffer<int>(text.Length);
        var characters = text.Length <= 64 ? stackalloc int[text.Length] : charactersBuffer.Span;
        var script = UnicodeScript.Common;
        var characterCount = 0;
        var visibleCount = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var property = text.Properties[i];
            if (property.IsTrailingUnit)
            {
                continue;
            }

            visibleCount += i == 0 || (text.Boundaries[i] & TextBoundaries.Character) != 0 ? 1 : 0;
            if (script is UnicodeScript.Common or UnicodeScript.Inherited)
            {
                script = property.Script;
            }
            if (!CanBeMissing(property))
            {
                characters[characterCount++] = GetCharacter(text, i);
            }
        }
        if (characterCount == 0)
        {
            // A mark on its own still needs a font, unlike a joiner or a variation selector.
            var mark = GetCharacter(text, 0);
            if (text.Properties[0].GraphemeBreak != GraphemeBreakClass.Extend || text.Properties[0].BidiClass != BidiClass.NSM
                || mark is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF or >= 0x180B and <= 0x180D or 0x180F)
            {
                return null;
            }
            characters[characterCount++] = mark;
        }

        characters = characters[..characterCount];
        var question = new Question
        {
            Text = text.Text, Language = text.Language, Characters = characters, Script = script, IsEmoji = isEmoji, VisibleCount = visibleCount,
            IsCharacter = IsCharacter(text),
        };
        var list = GetList(script, text.Language, isEmoji, request);
        var font = Find(question, list);
        if (font is null && CanDecompose(characters))
        {
            // No font has the characters. One that has their parts shows them too.
            font = Find(new Question
            {
                Text = text.Text, Language = text.Language, Characters = characters, Script = script, IsEmoji = isEmoji, VisibleCount = visibleCount,
                IsCharacter = false, CanHaveParts = true,
            }, list);
        }
        return font;
    }

    private static bool CanDecompose(ReadOnlySpan<int> characters)
    {
        foreach (var character in characters)
        {
            if (TryDecompose(character, out _, out _))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Tests whether a font has a character or its parts, step by step as the shaper takes it apart: a letter with one accent can be a part.</summary>
    private static bool HasParts(FontCoverage coverage, int character) =>
        coverage.Contains(character)
        || TryDecompose(character, out var first, out var second) && (second == 0 || coverage.Contains(second)) && HasParts(coverage, first);

    /// <summary>Takes a character apart into two. The second one is 0 for a character that only stands for another one.</summary>
    private static bool TryDecompose(int character, out int first, out int second)
    {
        var isDecomposed = hb_unicode_decompose(hb_unicode_funcs_get_default(), (uint)character, out var a, out var b) != 0;
        (first, second) = ((int)a, (int)b);
        return isDecomposed;
    }

    /// <summary>Tests whether a font has one more unit of a text, which is not an emoji.</summary>
    private bool HasText(Font font, scoped in FallbackText text, in FontRequest request)
    {
        var isCharacter = IsCharacter(text);
        if (isCharacter && Find(text, isEmoji: false, request) == font)
        {
            return true; // It is the best font for this one too, as mostly.
        }
        if (FallbackUnit.FindPrivateUse(text.Text) >= 0)
        {
            return false;
        }
        return isCharacter
            ? font.Face.HasCharacter(GetCharacter(text, 0))
            : !shaper.ShapeGlyphs(text.Text, 0, text.Length, font, isRightToLeft: false, TextShaper.FindScript(text.Text), text.Language).HasMissingGlyphs;
    }

    /// <summary>Tests whether a text is one code point that has a glyph of its own.</summary>
    private static bool IsCharacter(scoped in FallbackText text) =>
        (text.Length == 1 || text.Length == 2 && text.Properties[1].IsTrailingUnit) && HasOwnGlyph(text.Properties[0]);

    /// <summary>Tests whether each code point of a text has a glyph of its own, and all of them the same script.</summary>
    private static bool HasOnlyCharacters(scoped in FallbackText text)
    {
        foreach (var property in text.Properties)
        {
            if (!property.IsTrailingUnit && (!HasOwnGlyph(property) || property.Script != text.Properties[0].Script))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Tests for a character that a font shows with the glyph that it has for it. The shaper takes others apart or puts them together, such as marks,
    /// the vowel am of Thai and Lao, and the parts of Korean syllables. So only it knows whether the font has all glyphs.
    /// </summary>
    private static bool HasOwnGlyph(CharacterProperties character) => character.GraphemeBreak is
        GraphemeBreakClass.Other or GraphemeBreakClass.LV or GraphemeBreakClass.LVT;

    /// <summary>
    /// Tests for a character that a font need not have: a mark can become a part of the letter before it, and joiners and selectors have no glyph.
    /// </summary>
    private static bool CanBeMissing(CharacterProperties character) => character.GraphemeBreak is
        GraphemeBreakClass.Extend or GraphemeBreakClass.ZWJ or GraphemeBreakClass.Control or GraphemeBreakClass.CR or GraphemeBreakClass.LF;

    private Font? Find(in Question question, FallbackList list)
    {
        Font? incomplete = null;
        for (var set = 0; set < sets.Length; set++)
        {
            if (Find(question, list, set, ref incomplete) is { } font)
            {
                return font;
            }
        }
        return incomplete;
    }

    private Font? Find(in Question question, FallbackList list, int set, ref Font? incomplete)
    {
        var attempts = 0;
        foreach (var entry in list.GetKnown(set))
        {
            if (Try(entry, question, list, ref incomplete, ref attempts) is { } font)
            {
                return font;
            }
        }
        if (!question.IsIn(sets[set].Value.FallbackOrder.Coverage))
        {
            return null;
        }

        attempts = 0;
        foreach (var entry in list.GetAll(set))
        {
            if (Try(entry, question, list, ref incomplete, ref attempts) is { } font)
            {
                return font;
            }
            if (attempts == MaximumAttempts)
            {
                break;
            }
        }
        return null;
    }

    /// <summary>Tests whether a font has the text.</summary>
    /// <returns>The font, if it shows the text as it should be. If it only shows the parts of a sequence, it can become <paramref name="incomplete"/>.</returns>
    private Font? Try(FontEntry entry, in Question question, FallbackList list, ref Font? incomplete, ref int attempts)
    {
        var characters = question.Characters;
        if (!question.IsIn(entry.Coverage) || list.GetFont(entry) is not { } font)
        {
            return null;
        }

        // A damaged font can list a character with a glyph that it does not have.
        var hasSeparateParts = false;
        if (question.IsCharacter)
        {
            if (!font.Face.HasCharacter(characters[0]))
            {
                return null;
            }
            attempts++;
        }
        else
        {
            attempts++;
            var shaped = shaper.ShapeGlyphs(question.Text, 0, question.Text.Length, font, isRightToLeft: false, question.Script, question.Language);
            if (shaped.HasMissingGlyphs)
            {
                return null;
            }
            hasSeparateParts = EmojiRules.HasSeparateParts(shaped.Glyphs, question.VisibleCount);
        }
        if (question.IsEmoji && (!entry.HasColor || hasSeparateParts))
        {
            incomplete ??= font;
            return null;
        }
        return font;
    }

    private FallbackList GetList(UnicodeScript script, string? language, bool isEmoji, in FontRequest request)
    {
        foreach (var list in _lists)
        {
            if (list is not null && list.IsFor(script, language, isEmoji, request))
            {
                return list;
            }
        }
        var other = _lists[_nextList] ??= new FallbackList(sets, fonts);
        other.Start(script, language, isEmoji, request);
        _nextList = (_nextList + 1) % MaximumListCount;
        return other;
    }

    private static int GetCharacter(scoped in FallbackText text, int index)
    {
        var unit = text.Text[index];
        return !char.IsSurrogate(unit) ? unit
            : index + 1 < text.Length && text.Properties[index + 1].IsTrailingUnit ? char.ConvertToUtf32(unit, text.Text[index + 1])
            : 0xFFFD; // The shaper shows this character for half of a pair.
    }
}
