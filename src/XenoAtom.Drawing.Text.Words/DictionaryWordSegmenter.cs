// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Text.Words;

/// <summary>Finds the words of Thai, Lao, Khmer and Burmese texts with lists of words. These languages have no spaces between words.</summary>
/// <remarks>
/// <para>
/// The text is divided so that as few letters as possible are in no word of the list, and then into as few words as possible. Names and new words are often in
/// no list: up to 12 letters beside each other count as one word then. More of them are a language that the list does not know, and a line can end between any
/// two of its characters.
/// </para>
/// <para>
/// The list of a script is unpacked when a text first needs it, once for the whole process, and stays in memory. That takes a few milliseconds and between 0.15
/// and 0.53 MB. Finding words allocates nothing.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = new TextLayoutOptions { MaxWidth = 320, Segmenter = DictionaryWordSegmenter.Shared };
/// </code>
/// </example>
public sealed class DictionaryWordSegmenter : IWordSegmenter
{
    private const int MaximumLengthOnStack = 255;

    // More than all words of a text
    private const long CostOfUnknown = 1L << 32;

    private const int MaximumLengthOfUnknownWord = 12;

    private static readonly Lazy<WordList> s_thai = new(static () => new WordList("Thai", WordEdge.FirstThaiLetter));
    private static readonly Lazy<WordList> s_lao = new(static () => new WordList("Lao", WordEdge.FirstLaoLetter));
    private static readonly Lazy<WordList> s_khmer = new(static () => new WordList("Khmer", WordEdge.FirstKhmerLetter));
    private static readonly Lazy<WordList> s_burmese = new(static () => new WordList("Burmese", WordEdge.FirstBurmeseLetter));

    private DictionaryWordSegmenter()
    {
    }

    /// <summary>Gets the segmenter. There is only one, because it has no options.</summary>
    public static DictionaryWordSegmenter Shared { get; } = new();

    /// <inheritdoc />
    /// <remarks>The language does not matter.</remarks>
    /// <exception cref="ArgumentException"><paramref name="isWordStart"/> is shorter than <paramref name="text"/>.</exception>
    public bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart)
    {
        if (isWordStart.Length < text.Length)
        {
            throw new ArgumentException("There must be one value for each UTF-16 unit of the text.", nameof(isWordStart));
        }
        var list = script switch
        {
            UnicodeScript.Thai => s_thai,
            UnicodeScript.Lao => s_lao,
            UnicodeScript.Khmer => s_khmer,
            UnicodeScript.Myanmar => s_burmese,
            _ => null,
        };
        if (list is null)
        {
            return false;
        }
        isWordStart[..text.Length].Clear();
        if (text.Length <= MaximumLengthOnStack)
        {
            FindShortText(text, list.Value, isWordStart);
        }
        else
        {
            using var steps = new PooledBuffer<Step>(text.Length + 1);
            FindWords(text, list.Value, steps.Span, isWordStart);
        }
        return true;
    }

    [SkipLocalsInit]
    private static void FindShortText(ReadOnlySpan<char> text, WordList list, Span<bool> isWordStart)
    {
        Span<Step> steps = stackalloc Step[MaximumLengthOnStack + 1];
        FindWords(text, list, steps, isWordStart);
    }

    /// <param name="text">The whole text, because its end can decide about words far before it.</param>
    /// <param name="list">The words.</param>
    /// <param name="steps">Memory for one more value than the text has letters.</param>
    /// <param name="isWordStart">Receives where words start.</param>
    private static void FindWords(ReadOnlySpan<char> text, WordList list, Span<Step> steps, Span<bool> isWordStart)
    {
        FindSteps(text, list, steps);
        var (unknownStart, unknownCount) = (0, 0);
        for (var index = 0; index < text.Length;)
        {
            var step = steps[index];
            if (!step.IsWord && !IsSignOfWordBefore(text[index]))
            {
                unknownStart = unknownCount == 0 ? index : unknownStart;
                unknownCount++;
            }
            else
            {
                EndUnknown(text, unknownStart, index, unknownCount, isWordStart);
                unknownCount = 0;
                isWordStart[index] = step.IsWord;
            }
            index += step.Length;
        }
        EndUnknown(text, unknownStart, text.Length, unknownCount, isWordStart);
    }

    /// <summary>Decides about the letters between two known words.</summary>
    private static void EndUnknown(ReadOnlySpan<char> text, int start, int end, int count, Span<bool> isWordStart)
    {
        // A single one belongs to the word before it: no word has only one letter that nobody knows.
        if (count > 1)
        {
            isWordStart[start] = true;
        }
        if (count > MaximumLengthOfUnknownWord)
        {
            for (var i = start + 1; i < end; i++)
            {
                isWordStart[i] = CanStartWord(text, i);
            }
        }
    }

    /// <summary>Finds the best word at each place, from the end to the start: the way from there to the end is known then.</summary>
    private static void FindSteps(ReadOnlySpan<char> text, WordList list, Span<Step> steps)
    {
        steps[text.Length] = new Step(0, 0, false);
        for (var start = text.Length - 1; start >= 0; start--)
        {
            if (start > 0 && !CanStartWord(text, start))
            {
                steps[start] = new Step(Step.NoStart, 0, false);
                continue;
            }

            var next = start + 1;
            while (steps[next].Cost == Step.NoStart)
            {
                next++;
            }
            var best = new Step(steps[next].Cost + CostOfUnknown, next - start, false);
            var place = 0;
            for (var end = start + 1; end <= text.Length && list.TryMove(ref place, text, end - 1, out var isWord); end++)
            {
                // Of two equal ways, the one with the longer first word is right more often.
                var cost = steps[end].Cost;
                if (isWord && cost != Step.NoStart && cost + 1 <= best.Cost)
                {
                    best = new Step(cost + 1, end - start, true);
                }
            }
            steps[start] = best;
        }
    }

    /// <summary>Tests whether a word can start at a letter that is not the first one. Marks and many letters belong to the one before them.</summary>
    private static bool CanStartWord(ReadOnlySpan<char> text, int index)
    {
        var letter = text[index];
        if (CharUnicodeInfo.GetUnicodeCategory(letter) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Format)
        {
            return false;
        }
        var before = text[index - 1];
        var after = index + 1 < text.Length ? text[index + 1] : '\0';
        if (letter is >= WordEdge.FirstThaiLetter and <= '\u0EFF')
        {
            // A Lao letter is 0x80 behind the Thai one of the same kind.
            const int ThaiMask = ~0x80;
            return (letter & ThaiMask) is not (0x0E30 or 0x0E32 or 0x0E33 or 0x0E45) // Vowels behind their consonant
                && (before & ThaiMask) is not (>= 0x0E40 and <= 0x0E44) // Vowels before their consonant
                && (after & ThaiMask) is not 0x0E4C; // The mark of a silent letter
        }
        return before is not ('\u17D2' or '\u1039') // The next letter stands below this one, in Khmer and in Burmese
            && after is not ('\u1039' or '\u103A') // This letter ends a Burmese syllable
            && !(after == '\u1037' && index + 2 < text.Length && text[index + 2] == '\u103A');
    }

    /// <summary>Tests for a sign that says something about the word before it: that it is there twice, or is shortened.</summary>
    private static bool IsSignOfWordBefore(char letter) => letter is '\u0E2F' or '\u0E46' or '\u0EAF' or '\u0EC6' or '\u17D7';

    /// <summary>The best word at a place of a text.</summary>
    private readonly struct Step(long cost, int length, bool isWord)
    {
        /// <summary>The <see cref="Cost"/> of a place where no word can start.</summary>
        public const int NoStart = -1;

        /// <summary>The cost of the way from here to the end.</summary>
        public readonly long Cost = cost;

        /// <summary>The length of the word, or of a single letter if there is none.</summary>
        public readonly int Length = length;

        public readonly bool IsWord = isWord;
    }
}
