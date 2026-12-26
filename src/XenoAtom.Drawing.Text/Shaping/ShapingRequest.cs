// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Everything that changes the result of shaping, and nothing else: the key of <see cref="ShapingCache"/>.</summary>
internal readonly ref struct ShapingRequest
{
    public required ReadOnlySpan<char> Text { get; init; }

    /// <summary>
    /// The character before the text that its first letter joins, or 0. The ones over which letters join are left out, because HarfBuzz looks at five
    /// characters only, and a letter can have more marks.
    /// </summary>
    public required int Before { get; init; }

    /// <summary>The character after the text that its last letter joins, or 0.</summary>
    public required int After { get; init; }

    /// <summary>Whether a mark at the start has no letter before it because the paragraph starts there.</summary>
    public required bool IsParagraphStart { get; init; }

    public required FontInstance Instance { get; init; }

    /// <summary>The features for the whole text.</summary>
    public required FontFeature[] Features { get; init; }

    /// <summary>The features for parts of the text, which win over the others. Their places count from its start and are inside of it.</summary>
    public required ReadOnlySpan<TextFeature> PartFeatures { get; init; }

    public required bool IsRightToLeft { get; init; }

    /// <summary>Whether the glyphs stand below each other. From right to left is from bottom to top then.</summary>
    public required bool IsVertical { get; init; }

    public required UnicodeScript Script { get; init; }

    /// <summary>The language, as a tag of BCP 47. It is empty when it is not known.</summary>
    public required string Language { get; init; }

    public int Length => Text.Length;

    /// <summary>Creates a request without what does not matter.</summary>
    /// <param name="paragraph">The text and what stands around it.</param>
    /// <param name="start">The start of the text in <paramref name="paragraph"/>.</param>
    /// <param name="length">The length of the text.</param>
    /// <param name="before">The character that a letter at the start of <paramref name="paragraph"/> joins, or 0.</param>
    /// <param name="after">The character that a letter at its end joins, or 0.</param>
    /// <param name="isParagraphStart">Whether the paragraph starts with the text, and with a character that can be a mark.</param>
    /// <param name="instance">The font.</param>
    /// <param name="features">The features for the whole text.</param>
    /// <param name="partFeatures">The features for its parts.</param>
    /// <param name="isRightToLeft">Whether the text goes from right to left.</param>
    /// <param name="isVertical">Whether the glyphs stand below each other.</param>
    /// <param name="script">The script.</param>
    /// <param name="language">The language, or an empty text.</param>
    public static ShapingRequest Create(
        ReadOnlySpan<char> paragraph, int start, int length, int before, int after, bool isParagraphStart, FontInstance instance, FontFeature[] features,
        ReadOnlySpan<TextFeature> partFeatures, bool isRightToLeft, bool isVertical, UnicodeScript script, string language)
    {
        var text = paragraph.Slice(start, length);
        var canJoin = TextShaper.CanJoin(script);
        return new ShapingRequest
        {
            Text = text,

            // What cannot join needs no neighbor. This also keeps the time short for many pieces of a long row of marks: only a piece with a letter
            // searches in the row.
            Before = canJoin && FindFirst(text, 0) != 0 ? FindLast(paragraph[..start], before) : 0,
            After = canJoin && FindLast(text, 0) != 0 ? FindFirst(paragraph[(start + length)..], after) : 0,
            IsParagraphStart = isParagraphStart && length > 0,
            Instance = instance,
            Features = features,
            PartFeatures = partFeatures,
            IsRightToLeft = isRightToLeft,
            IsVertical = isVertical,
            Script = script,
            Language = language,
        };
    }

    public override int GetHashCode()
    {
        // The hash of a text is random for each process, so nobody can make many texts with the same one.
        var hash = HashCode.Combine(
            string.GetHashCode(Text), Before, After, Instance, Script, (IsRightToLeft ? 1 : 0) | (IsParagraphStart ? 2 : 0) | (IsVertical ? 4 : 0), Language);
        foreach (var feature in Features)
        {
            hash = HashCode.Combine(hash, feature);
        }
        foreach (ref readonly var feature in PartFeatures)
        {
            hash = HashCode.Combine(hash, feature);
        }
        return hash;
    }

    /// <summary>Finds the first character that is not transparent for joining.</summary>
    /// <param name="text">The text.</param>
    /// <param name="other">The result if there is none.</param>
    /// <returns>The character, or 0 if it does not join.</returns>
    private static int FindFirst(ReadOnlySpan<char> text, int other)
    {
        while (!text.IsEmpty)
        {
            Rune.DecodeFromUtf16(text, out var rune, out var length);
            if (UnicodeData.GetProperties(rune.Value).Joining is not JoiningKind.Transparent and var joining)
            {
                return joining == JoiningKind.Joins ? rune.Value : 0;
            }
            text = text[length..];
        }
        return other;
    }

    /// <summary>Finds the last character that is not transparent for joining.</summary>
    /// <inheritdoc cref="FindFirst"/>
    private static int FindLast(ReadOnlySpan<char> text, int other)
    {
        while (!text.IsEmpty)
        {
            Rune.DecodeLastFromUtf16(text, out var rune, out var length);
            if (UnicodeData.GetProperties(rune.Value).Joining is not JoiningKind.Transparent and var joining)
            {
                return joining == JoiningKind.Joins ? rune.Value : 0;
            }
            text = text[..^length];
        }
        return other;
    }
}
