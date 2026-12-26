// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Finds a font for a text that another font does not have. The answer depends on the arguments only, not on earlier questions.</summary>
internal readonly ref struct FallbackFinder
{
    /// <summary>How many fonts of a set are shaped with, after all of the known families. More would take long for a text that no font can show.</summary>
    private const int MaximumAttempts = 8;

    private readonly ReadOnlySpan<char> _text;
    private readonly ReadOnlySpan<int> _characters; // Those that the font must have.
    private readonly Font _font;
    private readonly FontStyle _style;
    private readonly UnicodeScript _script;
    private readonly bool _isEmoji;
    private readonly int _clusterCount;
    private readonly string? _language;
    private readonly TextShaper _shaper;

    private FallbackFinder(
        ReadOnlySpan<char> text, ReadOnlySpan<int> characters, Font font, UnicodeScript script, bool isEmoji, int clusterCount, string? language, TextShaper shaper)
    {
        _text = text;
        _characters = characters;
        _font = font;
        _style = font.Style;
        _script = script;
        _isEmoji = isEmoji;
        _clusterCount = clusterCount;
        _language = language;
        _shaper = shaper;
    }

    /// <summary>Finds a font.</summary>
    /// <param name="sets">The fonts to choose from. An earlier set goes before a later one.</param>
    /// <param name="text">One or more clusters of one script. A font is only taken if it has all of them.</param>
    /// <param name="font">The font that does not have the text. Its size, style and features stay.</param>
    /// <param name="language">The language as a tag of BCP 47, or <see langword="null"/>.</param>
    /// <param name="shaper">A shaper, which has the last word: a font can have all characters of a sequence and still not the sequence.</param>
    /// <returns>A font, or <see langword="null"/> if none has the text.</returns>
    public static Font? Find(ReadOnlySpan<FontSet> sets, ReadOnlySpan<char> text, Font font, string? language, TextShaper shaper)
    {
        if (ContainsPrivateUse(text))
        {
            return null;
        }
        var properties = text.Length <= 64 ? stackalloc CharacterProperties[text.Length] : new CharacterProperties[text.Length];
        var boundaries = text.Length <= 64 ? stackalloc TextBoundaries[text.Length + 1] : new TextBoundaries[text.Length + 1];
        var characters = text.Length <= 64 ? stackalloc int[text.Length] : new int[text.Length];
        boundaries.Clear();
        UnicodeData.GetProperties(text, properties);
        ClusterBreaker.Find(properties, boundaries);

        var script = UnicodeScript.Common;
        var characterCount = 0;
        var clusterCount = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var property = properties[i];
            if (property.IsTrailingUnit)
            {
                continue;
            }

            clusterCount += (boundaries[i] & TextBoundaries.Cluster) != 0 ? 1 : 0;
            if (script is UnicodeScript.Common or UnicodeScript.Inherited)
            {
                script = property.Script;
            }

            // A mark can become a part of the letter before it, and joiners and selectors have no glyph. The shaper knows more about them.
            if (property.GraphemeBreak is not (GraphemeBreakClass.Extend or GraphemeBreakClass.ZWJ or GraphemeBreakClass.Control or GraphemeBreakClass.CR or GraphemeBreakClass.LF))
            {
                var character =
                    i + 1 < text.Length && properties[i + 1].IsTrailingUnit ? char.ConvertToUtf32(text[i], text[i + 1])
                    : char.IsSurrogate(text[i]) ? 0xFFFD // The shaper shows this character for half of a pair.
                    : text[i];
                characters[characterCount++] = character;
            }
        }
        if (characterCount == 0)
        {
            // A mark on its own still needs a font, unlike a joiner or a variation selector.
            if (text.IsEmpty || properties[0].GraphemeBreak != GraphemeBreakClass.Extend || properties[0].BidiClass != BidiClass.NSM)
            {
                return null;
            }
            var mark = text.Length > 1 && properties[1].IsTrailingUnit ? char.ConvertToUtf32(text[0], text[1]) : text[0];
            if (mark is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF or >= 0x180B and <= 0x180D or 0x180F)
            {
                return null;
            }
            characters[characterCount++] = mark;
        }

        var finder = new FallbackFinder(
            text, characters[..characterCount], font, script, EmojiLook.IsEmoji(text, properties), clusterCount, language, shaper);
        Font? incomplete = null;
        foreach (var set in sets)
        {
            if (finder.Find(set, ref incomplete) is { } found)
            {
                return found;
            }
        }
        return incomplete;
    }

    // Each font has another picture for a private character. Only the font that somebody chose is right.
    internal static bool ContainsPrivateUse(ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is >= 0xE000 and <= 0xF8FF or >= 0xF0000 and <= 0xFFFFD or >= 0x100000 and <= 0x10FFFD)
            {
                return true;
            }
        }
        return false;
    }

    private Font? Find(FontSet set, ref Font? incomplete)
    {
        if (_isEmoji && FindFamily(set, KnownFamilies.Emoji, ref incomplete) is { } emoji)
        {
            return emoji;
        }
        return FindFamily(set, KnownFamilies.GetScript(_script, _language), ref incomplete)
            ?? FindFamily(set, KnownFamilies.UserInterface, ref incomplete)
            ?? FindAny(set, ref incomplete);
    }

    private Font? FindFamily(FontSet set, ReadOnlySpan<string> families, ref Font? incomplete)
    {
        foreach (var family in families)
        {
            if (StyleMatcher.Find(set.GetFamily(family), _style) is { } entry && MayHaveText(entry) && Try(entry, ref incomplete) is { } font)
            {
                return font;
            }
        }
        return null;
    }

    /// <summary>Looks at all fonts, those with the nearest style first.</summary>
    private Font? FindAny(FontSet set, ref Font? incomplete)
    {
        var candidates = new UnsafeList<(int Place, FontEntry Entry)>();
        for (var i = 0; i < set.Fonts.Length; i++)
        {
            if (MayHaveText(set.Fonts[i]))
            {
                candidates.Add((i, set.Fonts[i]));
            }
        }

        var (style, isEmoji) = (_style, _isEmoji);
        candidates.AsSpan().Sort((left, right) =>
        {
            var order = (left.Entry.HasColor != isEmoji).CompareTo(right.Entry.HasColor != isEmoji);
            order = order != 0 ? order : StyleMatcher.GetDistance(left.Entry, style).CompareTo(StyleMatcher.GetDistance(right.Entry, style));
            return order != 0 ? order : left.Place.CompareTo(right.Place);
        });

        var attempts = 0;
        foreach (var (_, entry) in candidates.AsSpan())
        {
            if (Try(entry, ref incomplete, ref attempts) is { } font)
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

    private bool MayHaveText(FontEntry entry)
    {
        foreach (var character in _characters)
        {
            if (!entry.MayHaveCharacter(character))
            {
                return false;
            }
        }
        return true;
    }

    private Font? Try(FontEntry entry, ref Font? incomplete)
    {
        var attempts = 0;
        return Try(entry, ref incomplete, ref attempts);
    }

    /// <summary>Shapes the text with a font.</summary>
    /// <returns>The font, if it shows the text as it should be. If it only shows the parts of a sequence, it can become <paramref name="incomplete"/>.</returns>
    private Font? Try(FontEntry entry, ref Font? incomplete, ref int attempts)
    {
        if (entry.GetFace() is not { } face)
        {
            return null;
        }
        foreach (var character in _characters)
        {
            if (!face.HasCharacter(character))
            {
                return null;
            }
        }

        attempts++;
        // The face of the text itself can be the best one for the parts of an emoji. Its font has the palette and the axes that the caller chose.
        var font = ReferenceEquals(face, _font.Face)
            ? _font
            : new Font(face, _font.Size, _font.Options with { Variations = entry.GetVariations(face, _style), Palette = 0 });
        var shaped = _shaper.Shape(_text, 0, _text.Length, font, isRightToLeft: false, _script, _language);
        if (shaped.HasMissingGlyphs)
        {
            return null;
        }
        if (_isEmoji && (!entry.HasColor || EmojiLook.HasSeparateParts(shaped, _clusterCount)))
        {
            incomplete ??= font;
            return null;
        }
        return font;
    }
}
