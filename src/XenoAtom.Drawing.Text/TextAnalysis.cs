// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text;

/// <summary>What the rules of Unicode say about a text: directions, scripts, and where characters, words, sentences and lines end.</summary>
/// <remarks>
/// <para>This is for programs that make lines of their own, with <see cref="TextShaper"/>. <see cref="TextLayoutBuilder"/> does all of it for the others.</para>
/// <para>The results go to memory of the caller, with one value for each UTF-16 unit. Nothing is allocated after the first text of a length, and several
/// threads can use all methods at the same time. The time grows with the length of the text only, whatever is in it.</para>
/// </remarks>
public static class TextAnalysis
{
    /// <summary>After a longer text, the buffers are given back instead of kept.</summary>
    private const int MaximumKeptLength = 1 << 16;

    /// <summary>The marks around a character: all with the category <c>Me</c> of Unicode.</summary>
    private static readonly SearchValues<char> s_enclosingMarks = SearchValues.Create("\u0488\u0489\u1ABE\u20DD\u20DE\u20DF\u20E0\u20E2\u20E3\u20E4\uA670\uA671\uA672");

    [ThreadStatic]
    private static BidiResolver? s_bidiResolver;

    /// <summary>Gets the direction of the first letter of a paragraph, without the text in directional isolates.</summary>
    /// <param name="paragraph">The paragraph. What follows a paragraph separator is ignored.</param>
    /// <returns>The direction, or <see cref="TextDirection.Automatic"/> if there is no letter that has one.</returns>
    public static TextDirection GetDirection(ReadOnlySpan<char> paragraph)
    {
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(paragraph.Length);
        var properties = propertiesBuffer.Span;
        UnicodeData.GetProperties(paragraph, properties);
        return BidiResolver.GetDirection(properties);
    }

    /// <summary>Gets the direction of a level of <see cref="GetLevels"/>: from right to left if it is odd.</summary>
    /// <param name="level">The level.</param>
    public static TextDirection GetDirection(byte level) => (level & 1) != 0 ? TextDirection.RightToLeft : TextDirection.LeftToRight;

    /// <summary>Finds the direction of each character, with the rules of UAX #9.</summary>
    /// <param name="text">The text, which can have several paragraphs. Each one is on its own.</param>
    /// <param name="direction">The direction of the paragraphs. With <see cref="TextDirection.Automatic"/>, each one has that of its first letter.</param>
    /// <param name="levels">
    /// Receives the level of each unit: even from left to right, odd from right to left. A higher level is text inside of text with the other direction.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="levels"/> is shorter than the text.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is not a valid value.</exception>
    public static void GetLevels(ReadOnlySpan<char> text, TextDirection direction, Span<byte> levels)
    {
        CheckLength(text.Length, levels.Length, nameof(levels));
        byte? level = direction switch
        {
            TextDirection.Automatic => null,
            TextDirection.LeftToRight => 0,
            TextDirection.RightToLeft => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };

        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(text.Length);
        var properties = propertiesBuffer.Span;
        UnicodeData.GetProperties(text, properties);
        var resolver = s_bidiResolver ??= new BidiResolver();
        for (var start = 0; start < text.Length;)
        {
            var end = BidiResolver.FindParagraphEnd(properties, start);
            resolver.Resolve(text[start..end], properties[start..end], level, levels[start..end]);
            start = end;
        }
        if (text.Length > MaximumKeptLength)
        {
            s_bidiResolver = null;
        }
    }

    /// <summary>
    /// Gives the spaces at the end of a line, and those before a tab, the direction of the paragraph: the rule L1 of UAX #9. Without it, the space after
    /// a Hebrew word at the end of an English line stands on the left side of the word. The invisible characters for directions, such as U+2069, count as
    /// spaces here. A line without all of them at its end does not need this.
    /// </summary>
    /// <param name="line">The text of the line.</param>
    /// <param name="direction">The direction of the paragraph, which is not <see cref="TextDirection.Automatic"/>.</param>
    /// <param name="levels">The levels of the line, from <see cref="GetLevels"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="levels"/> is shorter than the line.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is <see cref="TextDirection.Automatic"/> or not a valid value.</exception>
    public static void ApplyLineRules(ReadOnlySpan<char> line, TextDirection direction, Span<byte> levels)
    {
        CheckLength(line.Length, levels.Length, nameof(levels));
        if (direction is not (TextDirection.LeftToRight or TextDirection.RightToLeft))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), "The direction of the paragraph must be known.");
        }
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(line.Length);
        var properties = propertiesBuffer.Span;
        UnicodeData.GetProperties(line, properties);
        BidiResolver.ApplyLineRules(properties, (byte)(direction == TextDirection.RightToLeft ? 1 : 0), levels);
    }

    /// <summary>Finds the order of the pieces of a line from left to right: the rule L2 of UAX #9.</summary>
    /// <remarks>
    /// The spaces at the end of a line must have the direction of the paragraph (rule L1): leave them out, or call <see cref="ApplyLineRules"/> before.
    /// </remarks>
    /// <param name="levels">The level of each piece, or of each character.</param>
    /// <param name="order">Receives the index of the piece at each place, from left to right.</param>
    /// <exception cref="ArgumentException"><paramref name="order"/> is shorter than <paramref name="levels"/>.</exception>
    public static void GetVisualOrder(ReadOnlySpan<byte> levels, Span<int> order)
    {
        CheckLength(levels.Length, order.Length, nameof(order));
        BidiResolver.GetVisualOrder(levels, order);
    }

    /// <summary>Finds the script of each piece of a text, for <see cref="ShapingOptions.Script"/>.</summary>
    /// <remarks>
    /// These are the scripts of whole runs, as UAX #24 advises, and not the property of each character: spaces, digits and marks have the script of the
    /// text around them, a character of several scripts has the one that fits, and a bracket that closes has the script of the one that opened. So a text
    /// is cut only where the value changes.
    /// </remarks>
    /// <param name="text">The text, which can have several paragraphs. Each one is on its own.</param>
    /// <param name="scripts">
    /// Receives the script of each unit. It is <see cref="UnicodeScript.Common"/> only in a paragraph without any letter.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="scripts"/> is shorter than the text.</exception>
    public static void GetScripts(ReadOnlySpan<char> text, Span<UnicodeScript> scripts)
    {
        CheckLength(text.Length, scripts.Length, nameof(scripts));
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(text.Length);
        var properties = propertiesBuffer.Span;
        UnicodeData.GetProperties(text, properties);
        using var boundariesBuffer = new PooledBuffer<TextBoundaries>(text.Length + 1);
        var boundaries = boundariesBuffer.Span;
        boundaries.Clear();
        ClusterBreaker.Find(properties, boundaries);
        for (var start = 0; start < text.Length;)
        {
            var end = BidiResolver.FindParagraphEnd(properties, start);
            ScriptItemizer.Find(text[start..end], properties[start..end], boundaries[start..(end + 1)], scripts[start..end]);
            start = end;
        }
    }

    /// <summary>Finds where characters, words, sentences and lines end, with the rules of Unicode (UAX #14 and #29).</summary>
    /// <param name="text">The text.</param>
    /// <param name="kinds">What to find. Characters are always found, and mandatory line ends together with the others.</param>
    /// <param name="boundaries">
    /// Receives what is at each place: one value more than the text has units, for the place before each unit and for the end. A place inside of a
    /// character has none.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="boundaries"/> is too short.</exception>
    public static void GetBoundaries(ReadOnlySpan<char> text, TextBoundaries kinds, Span<TextBoundaries> boundaries) =>
        GetBoundaries(text, kinds, ReadOnlySpan<LineBreakPart>.Empty, boundaries);

    /// <summary>Finds where characters, words, sentences and lines end, with options.</summary>
    /// <param name="options">The options for the whole text.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> has a value that is not valid.</exception>
    /// <inheritdoc cref="GetBoundaries(ReadOnlySpan{char}, TextBoundaries, Span{TextBoundaries})"/>
#pragma warning disable CS1573 // The other parameters are inherited.
    public static void GetBoundaries(ReadOnlySpan<char> text, TextBoundaries kinds, in LineBreakOptions options, Span<TextBoundaries> boundaries)
    {
        var part = new LineBreakPart(new TextRange(0, text.Length), options);
        GetBoundaries(text, kinds, new ReadOnlySpan<LineBreakPart>(in part), boundaries);
    }

    /// <summary>Finds where characters, words, sentences and lines end, with options for parts of the text.</summary>
    /// <param name="parts">The parts in the order of the text. What is in none of them has the default options.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="boundaries"/> is too short, or <paramref name="parts"/> are not in the order of the text, overlap, are outside of it, or end before
    /// they start.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">An option of <paramref name="parts"/> has a value that is not valid.</exception>
    /// <inheritdoc cref="GetBoundaries(ReadOnlySpan{char}, TextBoundaries, Span{TextBoundaries})"/>
    public static void GetBoundaries(ReadOnlySpan<char> text, TextBoundaries kinds, ReadOnlySpan<LineBreakPart> parts, Span<TextBoundaries> boundaries)
#pragma warning restore CS1573
    {
        if (boundaries.Length <= text.Length)
        {
            throw new ArgumentException("There must be one value more than the text has UTF-16 units.", nameof(boundaries));
        }
        var last = 0;
        foreach (ref readonly var part in parts)
        {
            if (part.Range.Start < last || part.Range.End < part.Range.Start || part.Range.End > text.Length)
            {
                throw new ArgumentException("The parts must be inside of the text, in its order and without overlaps, and none can end before it starts.", nameof(parts));
            }
            last = part.Range.End;
            if ((uint)part.Options.Strictness > (uint)LineBreakStrictness.Anywhere || (uint)part.Options.WordBreak > (uint)WordBreakMode.KeepAll)
            {
                throw new ArgumentOutOfRangeException(nameof(parts), "An option has a value that is not valid.");
            }
        }

        boundaries = boundaries[..(text.Length + 1)];
        boundaries.Clear();
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(text.Length);
        var properties = propertiesBuffer.Span;
        UnicodeData.GetProperties(text, properties);
        ClusterBreaker.Find(properties, boundaries);
        if ((kinds & TextBoundaries.Word) != 0)
        {
            WordBreaker.Find(properties, boundaries);
        }
        if ((kinds & TextBoundaries.Sentence) != 0)
        {
            SentenceBreaker.Find(properties, boundaries);
        }
        if ((kinds & (TextBoundaries.Line | TextBoundaries.MandatoryLine)) != 0)
        {
            kinds |= TextBoundaries.Line;
        }
        TailoredLineBreaker.Find(text, properties, parts, kinds, boundaries);
        RemoveInsideCharacters(boundaries);
    }

    /// <summary>Finds which characters stand upright in a vertical line, and which are turned with the line, with the rules of UAX #50.</summary>
    /// <remarks>
    /// This is what CSS calls <c>text-orientation: mixed</c>. Upright text is shaped with <see cref="ShapingOptions.IsVertical"/>. The other text is shaped as in a
    /// horizontal line, and drawn with a matrix that turns it by 90°. Brackets and the long vowel mark of Katakana count as upright: the shaper takes their
    /// glyph for vertical text, or turns the one that the font has.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="isUpright">Receives the answer for each unit. All units of a character have the same one.</param>
    /// <exception cref="ArgumentException"><paramref name="isUpright"/> is shorter than the text.</exception>
    public static void GetUprights(ReadOnlySpan<char> text, Span<bool> isUpright)
    {
        CheckLength(text.Length, isUpright.Length, nameof(isUpright));
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(text.Length);
        var properties = propertiesBuffer.Span;
        UnicodeData.GetProperties(text, properties);
        using var boundariesBuffer = new PooledBuffer<TextBoundaries>(text.Length + 1);
        var boundaries = boundariesBuffer.Span;
        boundaries.Clear();
        ClusterBreaker.Find(properties, boundaries);
        for (var start = 0; start < text.Length;)
        {
            var end = start + 1;
            while ((boundaries[end] & TextBoundaries.Character) == 0)
            {
                end++;
            }

            // The first character decides. But something in a circle, a square or a key is a sign, whatever it is.
            var value = properties[start].VerticalOrientation != VerticalOrientation.R || text[start..end].ContainsAny(s_enclosingMarks);
            isUpright[start..end].Fill(value);
            start = end;
        }
    }

    /// <summary>
    /// Tests whether a character looks like a colored picture and not like a text, with the rules of UTS #51. It needs a font with colors then, see
    /// <see cref="FontCollection.TryGetFallback(ReadOnlySpan{char}, double, FontStyle, string?, out Font?, out int)"/>.
    /// </summary>
    /// <param name="character">A character with all its parts, such as the color of the skin and variation selectors. The first one of a longer text decides.</param>
    public static bool IsEmoji(ReadOnlySpan<char> character)
    {
        if (character.IsEmpty)
        {
            return false;
        }
        var codePoint = character.Length > 1 && char.IsSurrogatePair(character[0], character[1])
            ? char.ConvertToUtf32(character[0], character[1])
            : character[0];
        return EmojiRules.IsEmoji(character, UnicodeData.GetProperties(codePoint));
    }

    /// <summary>
    /// Takes away what the rules find inside of a character. UAX #14 lets a line end between a space and a mark on it, which is inside of what a reader
    /// takes for one character.
    /// </summary>
    internal static void RemoveInsideCharacters(Span<TextBoundaries> boundaries)
    {
        foreach (ref var boundary in boundaries)
        {
            if ((boundary & TextBoundaries.Character) == 0)
            {
                boundary = TextBoundaries.None;
            }
        }
    }

    private static void CheckLength(int length, int resultLength, string name)
    {
        if (resultLength < length)
        {
            throw new ArgumentException("There must be one value for each UTF-16 unit or piece.", name);
        }
    }
}
