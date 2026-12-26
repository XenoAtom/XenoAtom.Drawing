// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using static XenoAtom.Drawing.Text.Unicode.LineBreakClass;

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Finds where a line may or must end with <see cref="LineBreakOptions"/>: the rules of UAX #14, with what CSS Text changes.</summary>
/// <remarks>
/// <para>Most options say that a character counts as an ideograph. So <see cref="LineBreaker"/> gets another class for it, and all its rules apply. What
/// is about two characters beside each other comes after that.</para>
/// <para>CSS Text says that small kana cannot start a line with <c>normal</c>, but its own tests and all browsers have it the other way.</para>
/// </remarks>
internal static class TailoredLineBreaker
{
    /// <summary>The options of a part of a text, as the rules ask for them.</summary>
    private readonly struct Rules(in LineBreakOptions options)
    {
        private readonly LineBreakStrictness _strictness = options.Strictness;
        private readonly WordBreakMode _wordBreak = options.WordBreak;

        public readonly bool IsEastAsian = options.Strictness is LineBreakStrictness.Loose or LineBreakStrictness.Normal && IsChineseOrJapanese(options.Language);

        public bool IsDefault => _strictness == LineBreakStrictness.Default && _wordBreak == WordBreakMode.Normal;

        public bool IsAnywhere => _strictness == LineBreakStrictness.Anywhere;

        public bool IsLoose => _strictness == LineBreakStrictness.Loose;

        public bool IsLooseOrNormal => _strictness is LineBreakStrictness.Loose or LineBreakStrictness.Normal;

        public bool IsLikeBrowsers => _strictness is LineBreakStrictness.Loose or LineBreakStrictness.Normal or LineBreakStrictness.Strict;

        public bool BreaksWords => _wordBreak == WordBreakMode.BreakAll;

        public bool KeepsWords => _wordBreak == WordBreakMode.KeepAll;
    }

    /// <summary>Goes from part to part. Between two parts, the options are the default.</summary>
    private ref struct Parts(ReadOnlySpan<LineBreakPart> parts)
    {
        private readonly ReadOnlySpan<LineBreakPart> _parts = parts;
        private int _next;
        private int _end; // Where the current options end

        /// <summary>Gets the index of the current part, or -1 between two of them.</summary>
        public int Index { get; private set; } = -1;

        public Rules Rules { get; private set; }

        /// <summary>Goes to a place that is not before the last one.</summary>
        public void MoveTo(int index)
        {
            if (index < _end)
            {
                return;
            }
            while (_next < _parts.Length && _parts[_next].Range.End <= index)
            {
                _next++;
            }
            var isInside = _next < _parts.Length && _parts[_next].Range.Start <= index;
            Index = isInside ? _next : -1;
            Rules = isInside ? new Rules(_parts[_next].Options) : default;
            _end = isInside ? _parts[_next].Range.End : _next < _parts.Length ? _parts[_next].Range.Start : int.MaxValue;
        }
    }

    /// <summary>Adds <see cref="TextBoundaries.Line"/> and <see cref="TextBoundaries.MandatoryLine"/>, and changes <see cref="TextBoundaries.Word"/> where
    /// a segmenter knows the words.</summary>
    /// <param name="text">The text.</param>
    /// <param name="properties">Its properties.</param>
    /// <param name="parts">The options of its parts, in the order of the text.</param>
    /// <param name="kinds">Which boundaries are wanted.</param>
    /// <param name="boundaries">One value more than the text has units. The characters are already in it, and the words if they are wanted.</param>
    public static void Find(
        ReadOnlySpan<char> text, ReadOnlySpan<CharacterProperties> properties, ReadOnlySpan<LineBreakPart> parts, TextBoundaries kinds, Span<TextBoundaries> boundaries)
    {
        var hasLines = (kinds & TextBoundaries.Line) != 0;
        var hasRules = false;
        var hasSegmenter = false;
        foreach (ref readonly var part in parts)
        {
            hasRules |= !new Rules(part.Options).IsDefault;
            hasSegmenter |= part.Options.Segmenter is not null;
        }

        if (!hasLines || !hasRules)
        {
            if (hasLines)
            {
                LineBreaker.Find(properties, boundaries, breakBetweenClusters: true);
            }
            if (hasSegmenter)
            {
                FindWords(text, properties, parts, kinds, boundaries);
            }
            return;
        }

        var buffer = ArrayPool<CharacterProperties>.Shared.Rent(properties.Length);
        try
        {
            var changed = buffer.AsSpan(0, properties.Length);
            properties.CopyTo(changed);
            foreach (ref readonly var part in parts)
            {
                ChangeClasses(changed[part.Range.Start..part.Range.End], new Rules(part.Options));
            }
            LineBreaker.Find(changed, boundaries, breakBetweenClusters: true);
            if (hasSegmenter)
            {
                FindWords(text, properties, parts, kinds, boundaries);
            }
            ApplyRules(changed, parts, boundaries);
        }
        finally
        {
            ArrayPool<CharacterProperties>.Shared.Return(buffer);
        }
    }

    /// <summary>Tests whether the writing system of a language is Chinese or Japanese, as the appendix F of CSS Text says it.</summary>
    internal static bool IsChineseOrJapanese(ReadOnlySpan<char> language)
    {
        var end = language.IndexOf('-');
        if (end < 0)
        {
            return IsAny(language, "zh", "ja", "yue");
        }

        // A script can only come after the language, or after up to three subtags of three letters.
        foreach (var part in language[(end + 1)..].Split('-'))
        {
            var tag = language[(end + 1)..][part];
            if (tag.Length == 4 && char.IsAsciiLetter(tag[0]))
            {
                return IsAny(tag, "Hans", "Hant", "Hani", "Hanb", "Bopo") || IsAny(tag, "Jpan", "Hrkt", "Hira", "Kana");
            }
            if (tag.Length != 3 || !char.IsAsciiLetter(tag[0]))
            {
                break;
            }
        }
        return IsAny(language[..end], "zh", "ja", "yue");

        static bool IsAny(ReadOnlySpan<char> tag, params ReadOnlySpan<string> values)
        {
            foreach (var value in values)
            {
                if (tag.Equals(value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Makes ideographs of the characters that the options treat like them.</summary>
    private static void ChangeClasses(Span<CharacterProperties> text, Rules rules)
    {
        if (!rules.IsLooseOrNormal && !rules.BreaksWords)
        {
            return;
        }
        foreach (ref var character in text)
        {
            var isIdeograph = character.LineBreakGroup switch
            {
                LineBreakGroup.SmallKana => rules.IsLooseOrNormal,
                LineBreakGroup.EastAsianHyphen => rules.IsEastAsian,
                LineBreakGroup.IterationMark => rules.IsLoose,
                LineBreakGroup.CenteredPunctuation => rules.IsEastAsian && rules.IsLoose,
                _ => false,
            };
            isIdeograph |= rules.BreaksWords && (IsAlphabetic(character) || character.LineBreak == NU || character.LineBreak == NS && character.IsLetter);
            if (isIdeograph && !character.IsTrailingUnit)
            {
                character = character.WithLineBreak(ID);
            }
        }
    }

    /// <summary>Applies what the options say about two characters beside each other.</summary>
    private static void ApplyRules(ReadOnlySpan<CharacterProperties> text, ReadOnlySpan<LineBreakPart> parts, Span<TextBoundaries> boundaries)
    {
        var current = new Parts(parts);

        // The characters before the place, without the marks on them. The default value stands for none, and it is also a trailing unit.
        var before = default(CharacterProperties);
        var beforeBefore = default(CharacterProperties);
        var beforeRules = default(Rules);
        var endsWithJoiner = false;
        for (var i = 0; i < text.Length; i++)
        {
            var after = text[i];
            if (after.IsTrailingUnit)
            {
                continue;
            }

            current.MoveTo(i);
            var rules = current.Rules;
            ref var boundary = ref boundaries[i];
            var isInsideCharacter = (boundary & TextBoundaries.Character) == 0;
            if (i > 0 && (rules.IsAnywhere || beforeRules.IsAnywhere))
            {
                if (isInsideCharacter)
                {
                    boundary &= ~TextBoundaries.Line;
                }
                else if (after.LineBreak is not (BK or CR or LF or NL)) // LB6
                {
                    boundary |= TextBoundaries.Line;
                }
            }
            else if (isInsideCharacter && (rules.BreaksWords || beforeRules.BreaksWords))
            {
                boundary &= ~TextBoundaries.Line; // An ideograph has no parts, but what takes its place here can have some.
            }

            if (after.LineBreak is CM or ZWJ && !before.IsTrailingUnit && before.LineBreak is not (SP or ZW or BK or CR or LF or NL))
            {
                endsWithJoiner = after.LineBreak == ZWJ;
                continue; // LB9
            }

            if (!isInsideCharacter && !before.IsTrailingUnit && !rules.IsAnywhere && !beforeRules.IsAnywhere)
            {
                if (rules.KeepsWords && beforeRules.KeepsWords && IsInWord(before) && IsInWord(after) && !(NeedsDictionary(before) && NeedsDictionary(after))
                    || rules.IsLikeBrowsers && before.LineBreakGroup == LineBreakGroup.KeepsLetter && after.IsLetter && IsInWordWithSpaces(after))
                {
                    boundary &= ~TextBoundaries.Line;
                }
                else if (!endsWithJoiner && CanBreakBetween(before, after, beforeRules, rules)
                    || rules.IsLikeBrowsers && before.LineBreak == HY && after.LineBreak == NU && !endsWithJoiner
                        && (beforeBefore.LineBreak == NU || beforeBefore.IsLetter && beforeBefore.LineBreak != HL))
                {
                    boundary |= TextBoundaries.Line;
                }
            }

            beforeBefore = before;
            before = after;
            beforeRules = rules;
            endsWithJoiner = false;
        }
    }

    /// <summary>Tests whether a line can end at a place where the rules of Unicode do not allow it, with <see cref="LineBreakStrictness.Loose"/>.</summary>
    private static bool CanBreakBetween(CharacterProperties before, CharacterProperties after, Rules beforeRules, Rules rules)
    {
        var isIdeograph = before.LineBreak is ID or EB or EM;
        if (rules.IsLoose
            && (after.LineBreakGroup == LineBreakGroup.Hyphen && before.LineBreak == ID
                || after.LineBreak == IN && (isIdeograph || before.LineBreak == IN)
                || rules.IsEastAsian && after.LineBreakGroup == LineBreakGroup.WideAffix && after.LineBreak == PO
                    && (isIdeograph || IsHangul(before) || IsAlphabetic(before) || before.LineBreak is NU or CL or CP)))
        {
            return true;
        }
        return beforeRules.IsLoose && beforeRules.IsEastAsian && before.LineBreakGroup == LineBreakGroup.WideAffix && before.LineBreak == PR
            && (after.LineBreak is ID or EB or EM or NU or OP || IsHangul(after) || IsAlphabetic(after));
    }

    /// <summary>Tests for the classes that the rules of UAX #14 take for AL or HL.</summary>
    private static bool IsAlphabetic(CharacterProperties character) => character.LineBreak is AL or ALPictographic or HL or SA or SAPrevowel or DottedCircle;

    private static bool IsHangul(CharacterProperties character) => character.LineBreak is H2 or H3 or JL or JV or JT;

    private static bool NeedsDictionary(CharacterProperties character) => character.LineBreak is SA or SAPrevowel;

    /// <summary>Tests whether a character is a part of a word in a script with spaces, or in one that needs a dictionary.</summary>
    private static bool IsInWordWithSpaces(CharacterProperties character) => character.LineBreak is AL or HL or SA or SAPrevowel;

    /// <summary>Tests whether <see cref="WordBreakMode.KeepAll"/> keeps a character together with others.</summary>
    private static bool IsInWord(CharacterProperties character) => character.IsLetter || character.LineBreak is AL or ALPictographic or DottedCircle or NU or ID;

    /// <summary>Asks the segmenters for the words of the scripts without spaces, after the line breaks and the characters are there.</summary>
    public static void FindWords(
        ReadOnlySpan<char> text, ReadOnlySpan<CharacterProperties> properties, ReadOnlySpan<LineBreakPart> parts, TextBoundaries kinds, Span<TextBoundaries> boundaries)
    {
        var current = new Parts(parts);
        for (var start = 0; start < text.Length;)
        {
            current.MoveTo(start);
            if (!NeedsDictionary(properties[start]) || current.Index < 0 || parts[current.Index].Options.Segmenter is not { } segmenter)
            {
                start++;
                continue;
            }

            // Words go on over the border of two parts, if those say the same about words.
            var language = parts[current.Index].Options.Language;
            var breaksWords = current.Rules.BreaksWords;
            var script = properties[start].Script;
            var end = start + 1;
            for (; end < text.Length; end++)
            {
                var character = properties[end];
                current.MoveTo(end);
                if (!character.IsTrailingUnit
                    && (!(NeedsDictionary(character) && character.Script == script || character.LineBreak == CM)
                        || current.Index < 0 || !ReferenceEquals(parts[current.Index].Options.Segmenter, segmenter)
                        || parts[current.Index].Options.Language != language || current.Rules.BreaksWords != breaksWords))
                {
                    break;
                }
            }
            var changed = kinds & (breaksWords ? TextBoundaries.Word : TextBoundaries.Word | TextBoundaries.Line);
            FindWords(text[start..end], script, language, segmenter, changed, boundaries.Slice(start, end - start));
            start = end;
        }
    }

    private static void FindWords(
        ReadOnlySpan<char> text, UnicodeScript script, string? language, IWordSegmenter segmenter, TextBoundaries kinds, Span<TextBoundaries> boundaries)
    {
        var buffer = ArrayPool<bool>.Shared.Rent(text.Length);
        try
        {
            var isWordStart = buffer.AsSpan(0, text.Length);
            isWordStart.Clear();
            if (segmenter.TryFindWords(text, script, language, isWordStart))
            {
                for (var i = 1; i < text.Length; i++)
                {
                    var isStart = isWordStart[i] && (boundaries[i] & TextBoundaries.Character) != 0;
                    boundaries[i] = isStart ? boundaries[i] | kinds : boundaries[i] & ~kinds;
                }
            }
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(buffer);
        }
    }
}
