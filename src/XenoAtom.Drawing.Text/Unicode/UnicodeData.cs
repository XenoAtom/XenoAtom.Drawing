// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The properties of all characters. The other half of this class is written by the generator in <c>eng/unicode</c>.</summary>
internal static partial class UnicodeData
{
    /// <summary>Gets the properties of a code point, which can also be a surrogate or not assigned.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not between 0 and 0x10FFFF.</exception>
    public static CharacterProperties GetProperties(int codePoint)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)codePoint, 0x10FFFFu, nameof(codePoint));
        return Read(codePoint);
    }

    /// <summary>Gets the properties of a text: one value for each UTF-16 unit, where the second unit of a surrogate pair has the default value.</summary>
    /// <remarks>A surrogate without its partner has the properties that Unicode gives to surrogates.</remarks>
    public static void GetProperties(ReadOnlySpan<char> text, Span<CharacterProperties> properties)
    {
        properties = properties[..text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var unit = text[i];
            if (char.IsHighSurrogate(unit) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                properties[i] = Read(char.ConvertToUtf32(unit, text[i + 1]));
                properties[++i] = default;
            }
            else
            {
                properties[i] = Read(unit);
            }
        }
    }

    /// <summary>Gets what closes a bracket, or the bracket itself if it is one that closes. Two brackets are a pair if this is equal.</summary>
    /// <param name="bracket">A character whose <see cref="CharacterProperties.BracketOffset"/> is not 0.</param>
    /// <param name="properties">Its properties.</param>
    public static char GetClosingBracket(char bracket, CharacterProperties properties)
    {
        var closing = properties.IsOpeningBracket ? (char)(bracket + properties.BracketOffset) : bracket;
        return closing == '\u232A' ? '\u3009' : closing; // BD16: the only pairs that are canonically equivalent, and Unicode adds no more
    }

    /// <summary>Gets the scripts of a character: its <c>Script_Extensions</c>.</summary>
    public static ReadOnlySpan<UnicodeScript> GetScriptExtensions(int set) =>
        MemoryMarshal.Cast<byte, UnicodeScript>(ScriptSets[ScriptSetOffsets[set]..ScriptSetOffsets[set + 1]]);

    /// <summary>Gets the code of ISO 15924 of a script, with the first letter in the highest byte.</summary>
    public static uint GetScriptTag(UnicodeScript script) => ScriptTags[(int)script];

    /// <summary>Gets the number of scripts: the values of <see cref="UnicodeScript"/> are below it.</summary>
    public static int ScriptCount => ScriptTags.Length;

    private static CharacterProperties Read(int codePoint)
    {
        var group = Groups[GroupIndices[codePoint >> 9] * 32 + (codePoint >> 4 & 31)];
        return new CharacterProperties(Records[Blocks[group * 16 + (codePoint & 15)]]);
    }
}
