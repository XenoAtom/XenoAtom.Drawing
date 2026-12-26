// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>All that the rules of UAX #9, #14, #24 and #29, the shaper and the choice of a font ask about a character, in 8 bytes.</summary>
/// <remarks>
/// A text has one value for each UTF-16 unit. The second unit of a surrogate pair has the default value, see <see cref="IsTrailingUnit"/>. The
/// generator in <c>eng/unicode</c> compiles this file too, so the bits have one definition.
/// </remarks>
internal readonly struct CharacterProperties
{
    private const int BracketOffsetBias = 4;

    private readonly ulong _bits;

    public CharacterProperties(ulong bits) => _bits = bits;

    public CharacterProperties(
        BidiClass bidiClass,
        int bracketOffset,
        bool isOpeningBracket,
        LineBreakClass lineBreak,
        bool isEastAsian,
        GraphemeBreakClass graphemeBreak,
        IndicConjunctBreak indicConjunctBreak,
        bool isExtendedPictographic,
        WordBreakClass wordBreak,
        bool isEmojiPresentation,
        UnicodeScript script,
        int scriptExtensions,
        SentenceBreakClass sentenceBreak,
        LineBreakGroup lineBreakGroup,
        bool isLetter,
        VerticalOrientation verticalOrientation,
        JoiningKind joining,
        bool isEmoji,
        bool isEmojiModifierBase,
        bool canHang)
    {
        _bits = 1
            | (ulong)bidiClass << 1
            | (ulong)(bracketOffset + BracketOffsetBias) << 6
            | (isOpeningBracket ? 1UL : 0) << 9
            | (ulong)lineBreak << 10
            | (isEastAsian ? 1UL : 0) << 16
            | (ulong)graphemeBreak << 17
            | (ulong)indicConjunctBreak << 21
            | (isExtendedPictographic ? 1UL : 0) << 23
            | (ulong)wordBreak << 24
            | (isEmojiPresentation ? 1UL : 0) << 29
            | (ulong)script << 32
            | (ulong)scriptExtensions << 40
            | (ulong)sentenceBreak << 48
            | (ulong)lineBreakGroup << 52
            | (isLetter ? 1UL : 0) << 55
            | (ulong)verticalOrientation << 56
            | (ulong)joining << 58
            | (isEmoji ? 1UL : 0) << 60
            | (isEmojiModifierBase ? 1UL : 0) << 61
            | (canHang ? 0 : 1UL) << 62; // The other way round, so that the second unit of a pair can hang too.
    }

    public ulong Bits => _bits;

    /// <summary>Gets whether this is the second unit of a surrogate pair. All other properties are then those of the first unit only.</summary>
    public bool IsTrailingUnit => _bits == 0;

    public BidiClass BidiClass => (BidiClass)((uint)_bits >> 1 & 0x1F);

    /// <summary>Gets the way from a bracket to its partner, or 0 if the character is no bracket (<c>Bidi_Paired_Bracket</c>).</summary>
    public int BracketOffset => (int)((uint)_bits >> 6 & 7) - BracketOffsetBias;

    /// <summary>Gets whether this is a bracket that opens. If it is not and <see cref="BracketOffset"/> is not 0, it closes.</summary>
    public bool IsOpeningBracket => ((uint)_bits & 1 << 9) != 0;

    public LineBreakClass LineBreak => (LineBreakClass)((uint)_bits >> 10 & 0x3F);

    /// <summary>Gets whether <c>East_Asian_Width</c> is <c>F</c>, <c>W</c> or <c>H</c>: the set <c>$EastAsian</c> of UAX #14.</summary>
    public bool IsEastAsian => ((uint)_bits & 1 << 16) != 0;

    public GraphemeBreakClass GraphemeBreak => (GraphemeBreakClass)((uint)_bits >> 17 & 0xF);

    /// <summary>
    /// Gets whether only the rule GB999 of UAX #29 is about this character: <see cref="GraphemeBreak"/>, <see cref="IndicConjunctBreak"/> and
    /// <see cref="IsExtendedPictographic"/> have their default values, and it is not a trailing unit.
    /// </summary>
    public bool IsPlainCluster => ((uint)_bits & (0x7F << 17 | 1)) == 1;

    public IndicConjunctBreak IndicConjunctBreak => (IndicConjunctBreak)((uint)_bits >> 21 & 3);

    public bool IsExtendedPictographic => ((uint)_bits & 1 << 23) != 0;

    public WordBreakClass WordBreak => (WordBreakClass)((uint)_bits >> 24 & 0x1F);

    /// <summary>Gets whether the character looks like an emoji when no variation selector follows it (<c>Emoji_Presentation</c>).</summary>
    public bool IsEmojiPresentation => ((uint)_bits & 1 << 29) != 0;

    /// <summary>Gets the property <c>Script</c>.</summary>
    public UnicodeScript Script => (UnicodeScript)(byte)(_bits >> 32);

    /// <summary>Gets the number of the set <c>Script_Extensions</c>, see <see cref="ScriptSet"/>, or 0 if it has only <see cref="Script"/>.</summary>
    public int ScriptExtensions => (byte)(_bits >> 40);

    public SentenceBreakClass SentenceBreak => (SentenceBreakClass)((uint)(_bits >> 48) & 0xF);

    public LineBreakGroup LineBreakGroup => (LineBreakGroup)((uint)(_bits >> 52) & 7);

    /// <summary>Gets whether the general category is one of the letters (<c>L</c>).</summary>
    public bool IsLetter => (_bits & 1UL << 55) != 0;

    public VerticalOrientation VerticalOrientation => (VerticalOrientation)((uint)(_bits >> 56) & 3);

    public JoiningKind Joining => (JoiningKind)((uint)(_bits >> 58) & 3);

    /// <summary>Gets whether the character can be an emoji: alone, or with a variation selector after it (<c>Emoji</c>).</summary>
    public bool IsEmoji => (_bits & 1UL << 60) != 0;

    /// <summary>Gets whether a color of skin after the character changes it (<c>Emoji_Modifier_Base</c>).</summary>
    public bool IsEmojiModifierBase => (_bits & 1UL << 61) != 0;

    /// <summary>
    /// Gets whether the character needs no room at the end of a line: a space that is not a no-break space, a line break, or a character that nobody sees,
    /// such as those that set a direction. A soft hyphen is none of them, because it is a hyphen at the end of a line. The second unit of a pair needs no
    /// room either, so the first one decides.
    /// </summary>
    public bool CanHang => (_bits & 1UL << 62) == 0;

    /// <summary>Gets the same properties with another class for the end of a line.</summary>
    public CharacterProperties WithLineBreak(LineBreakClass value) => new(_bits & ~(0x3FUL << 10) | (ulong)value << 10);
}
