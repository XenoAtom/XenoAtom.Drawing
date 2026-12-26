// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>
/// The order in which the fonts of a set are tried for a text that another font does not have. It depends on the script, the style and the look, and not on
/// the characters. So a text with thousands of different characters needs a few orders only, and each character is a question to the
/// <see cref="FontEntry.Coverage"/> of the fonts.
/// </summary>
internal sealed class FallbackOrder(FontSet set)
{
    /// <summary>How many orders are kept. Forgetting them costs time only: they come out the same again.</summary>
    private const int MaximumKnownCount = 256;

    /// <inheritdoc cref="MaximumKnownCount"/>
    private const int MaximumAllCount = 16;

    private readonly Lock _lock = new();
    private UnsafeDictionary<(string[] Families, FontStyle Style, bool IsEmoji), FontEntry[]> _known = new();
    private UnsafeDictionary<(FontStyle Style, bool IsEmoji), FontEntry[]> _all = new();
    private volatile FontCoverage? _coverage;

    /// <summary>Gets how often an order was made, for the tests.</summary>
    public int SearchCount { get; private set; }

    /// <summary>Gets the characters that at least one font of the set has.</summary>
    public FontCoverage Coverage => _coverage ?? CreateCoverage();

    /// <summary>Gets the fonts of the families that are known to be right.</summary>
    /// <param name="families">The families for the script, an array of <see cref="KnownFamilies"/>.</param>
    /// <param name="style">The style. Each family has one font, the one that comes next to it.</param>
    /// <param name="isEmoji">Whether the families for emoji come first.</param>
    public FontEntry[] GetKnown(string[] families, FontStyle style, bool isEmoji)
    {
        lock (_lock)
        {
            if (!_known.TryGetValue((families, style, isEmoji), out var fonts))
            {
                SearchCount++;
                var found = new UnsafeList<FontEntry>();
                AddFamilies(isEmoji ? KnownFamilies.Emoji : [], style, ref found);
                AddFamilies(families, style, ref found);
                AddFamilies(KnownFamilies.UserInterface, style, ref found);
                if (_known.Count == MaximumKnownCount)
                {
                    _known.Clear();
                }
                _known.Add((families, style, isEmoji), fonts = found.ToArray());
            }
            return fonts;
        }
    }

    /// <summary>Gets all fonts: first those with colors for an emoji, and those without for a text, and then those with the nearest style.</summary>
    public FontEntry[] GetAll(FontStyle style, bool isEmoji)
    {
        lock (_lock)
        {
            if (!_all.TryGetValue((style, isEmoji), out var fonts))
            {
                SearchCount++;
                var places = new (bool HasOtherLook, (int, double, int, double, double) Distance, int Place)[set.Fonts.Length];
                for (var i = 0; i < places.Length; i++)
                {
                    places[i] = (set.Fonts[i].HasColor != isEmoji, StyleMatcher.GetDistance(set.Fonts[i].StyleRange, style), i);
                }
                Array.Sort(places);
                fonts = Array.ConvertAll(places, place => set.Fonts[place.Place]);
                if (_all.Count == MaximumAllCount)
                {
                    _all.Clear();
                }
                _all.Add((style, isEmoji), fonts);
            }
            return fonts;
        }
    }

    private FontCoverage CreateCoverage()
    {
        lock (_lock)
        {
            return _coverage ??= FontCoverage.Create(set.Fonts, static (fonts, characters) =>
            {
                foreach (var font in fonts)
                {
                    font.Coverage.AddTo(characters);
                }
            });
        }
    }

    private void AddFamilies(ReadOnlySpan<string> families, FontStyle style, ref UnsafeList<FontEntry> fonts)
    {
        foreach (var family in families)
        {
            if (StyleMatcher.Find(set.GetFamily(family), style) is { } font && !fonts.Contains(font))
            {
                fonts.Add(font);
            }
        }
    }
}
