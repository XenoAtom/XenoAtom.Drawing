// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>A text that needs another font, with what is known of its characters.</summary>
internal readonly ref struct FallbackText
{
    public required ReadOnlySpan<char> Text { get; init; }

    /// <summary>The properties of the text, which has the same length.</summary>
    public required ReadOnlySpan<CharacterProperties> Properties { get; init; }

    /// <summary>Where the characters of the text start: one value more than the text has units.</summary>
    public required ReadOnlySpan<TextBoundaries> Boundaries { get; init; }

    /// <summary>The language as a tag of BCP 47, or <see langword="null"/>.</summary>
    public required string? Language { get; init; }

    public EmojiLook Look { get; init; }

    public int Length => Text.Length;

    /// <summary>Tests whether the text should be a colored picture. Its first character decides.</summary>
    public bool IsEmoji => Look == EmojiLook.Automatic ? EmojiRules.IsEmoji(Text, Properties[0]) : Look == EmojiLook.Emoji;

    public FallbackText Slice(int start, int end) => new()
    {
        Text = Text[start..end], Properties = Properties[start..end], Boundaries = Boundaries[start..(end + 1)], Language = Language, Look = Look,
    };

    /// <summary>Finds the end of the unit that starts at a place: see <see cref="FallbackUnit"/>.</summary>
    public int GetUnitEnd(int start) => FallbackUnit.GetEnd(Properties, Boundaries, start, Length);
}
