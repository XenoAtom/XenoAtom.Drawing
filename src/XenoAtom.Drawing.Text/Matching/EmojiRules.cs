// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Decides between the look of a text and the one of an emoji, with the rules of UTS #51.</summary>
internal static class EmojiRules
{
    private const char TextSelector = '\uFE0E';
    private const char EmojiSelector = '\uFE0F';

    /// <summary>Tests whether a cluster should be a colored picture. For several clusters, the first one decides.</summary>
    /// <param name="text">The text, which is not empty.</param>
    /// <param name="first">The properties of its first code point.</param>
    public static bool IsEmoji(ReadOnlySpan<char> text, CharacterProperties first)
    {
        var next = text.Length > 1 && char.IsSurrogatePair(text[0], text[1]) ? 2 : 1;
        return next == text.Length ? first.IsEmojiPresentation
            : text[next] == EmojiSelector ? first.IsEmoji
            : first.IsEmojiPresentation && text[next] != TextSelector || first.IsEmojiModifierBase && IsEmojiModifier(text[next..]);
    }

    /// <summary>A family, a flag or a hand with a color of skin has one advancing glyph, not one per part.</summary>
    public static bool HasSeparateParts(ReadOnlySpan<ShapedGlyph> glyphs, int clusterCount)
    {
        foreach (ref readonly var glyph in glyphs)
        {
            if (glyph.Advance != 0 && --clusterCount < 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Tests for a color of skin. It makes an emoji of the character before it, which can be one that looks like a text otherwise.</summary>
    private static bool IsEmojiModifier(ReadOnlySpan<char> text) => text.Length > 1 && text[0] == '\uD83C' && text[1] is >= '\uDFFB' and <= '\uDFFF';
}
