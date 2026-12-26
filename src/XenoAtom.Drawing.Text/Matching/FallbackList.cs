// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>
/// The fonts that a <see cref="FallbackFinder"/> tries for one kind of text, set by set, and its answers for the last characters. The fonts come from
/// the <see cref="FallbackOrder"/> of each set and from <see cref="FallbackFonts"/>, which all threads share. One thread at a time can use a list, so it
/// needs no lock and no hash. A finder uses its lists again for other kinds of text, so many kinds allocate nothing.
/// </summary>
internal sealed class FallbackList
{
    /// <summary>How many fonts are kept. Most texts need one or two.</summary>
    private const int MaximumFontCount = 16;

    /// <summary>How many characters are kept, a power of two.</summary>
    private const int CharacterCount = 64;

    private readonly Lazy<FontSet>[] _sets;
    private readonly FallbackFonts _fonts;
    private readonly FontEntry[]?[] _known;
    private readonly FontEntry[]?[] _all;
    private UnicodeScript _script;
    private string? _language;
    private bool _isEmoji;
    private FontRequest _request;
    private string[] _families = [];
    private UnsafeList<(FontEntry Entry, Font Font)> _found = new();

    // The answers for the last characters. Each one has its place by its lowest bits.
    private readonly (int Character, Font? Font)[] _characters = new (int, Font?)[CharacterCount];

    /// <summary>Creates a list. <see cref="Start"/> says for which kind of text.</summary>
    public FallbackList(Lazy<FontSet>[] sets, FallbackFonts fonts)
    {
        _sets = sets;
        _fonts = fonts;
        _known = new FontEntry[]?[sets.Length];
        _all = new FontEntry[]?[sets.Length];
    }

    /// <summary>Forgets everything, and starts with another kind of text.</summary>
    public void Start(UnicodeScript script, string? language, bool isEmoji, in FontRequest request)
    {
        (_script, _language, _isEmoji, _request) = (script, language, isEmoji, request);
        _families = KnownFamilies.GetScript(script, language);
        Array.Clear(_known);
        Array.Clear(_all);
        Array.Fill(_characters, (-1, null));
        _found.Clear();
    }

    /// <summary>Tests whether these are the fonts for a kind of text.</summary>
    public bool IsFor(UnicodeScript script, string? language, bool isEmoji, in FontRequest request) =>
        _script == script
        && _isEmoji == isEmoji
        && _language == language
        && (_request.Asking is { } asking ? asking.Equals(request.Asking) : _request == request);

    /// <summary>Gets the answer for a character, if it was one of the last ones. A text has the same characters again and again.</summary>
    /// <param name="character">The character.</param>
    /// <param name="font">Receives the font, or <see langword="null"/> if no font has the character.</param>
    /// <returns>Whether the answer is known.</returns>
    public bool TryGetFont(int character, out Font? font)
    {
        ref readonly var known = ref _characters[character & (CharacterCount - 1)];
        font = known.Font;
        return known.Character == character;
    }

    /// <summary>Remembers the answer for a character.</summary>
    public void SetFont(int character, Font? font) => _characters[character & (CharacterCount - 1)] = (character, font);

    /// <inheritdoc cref="FallbackOrder.GetKnown"/>
    /// <param name="set">The index of the set.</param>
    public FontEntry[] GetKnown(int set) => _known[set] ??= _sets[set].Value.FallbackOrder.GetKnown(_families, _request.Style, _isEmoji);

    /// <inheritdoc cref="FallbackOrder.GetAll"/>
    /// <param name="set">The index of the set.</param>
    public FontEntry[] GetAll(int set) => _all[set] ??= _sets[set].Value.FallbackOrder.GetAll(_request.Style, _isEmoji);

    /// <inheritdoc cref="FallbackFonts.Get"/>
    public Font? GetFont(FontEntry entry)
    {
        foreach (ref readonly var found in _found.AsSpan())
        {
            if (ReferenceEquals(found.Entry, entry))
            {
                return found.Font;
            }
        }
        if (_fonts.Get(entry, _request) is not { } font)
        {
            return null;
        }
        if (_found.Count == MaximumFontCount)
        {
            _found.Clear();
        }
        _found.Add((entry, font));
        return font;
    }
}
