// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text;

/// <summary>Fonts that are found by the name of their family and by their style: those of the system, of a folder, or fonts that are already loaded.</summary>
/// <remarks>
/// A collection does not change, and several threads can use it.
/// </remarks>
public sealed class FontCollection
{
    /// <summary>What the shaper of <see cref="_fallbackFinder"/> remembers, in bytes: some hundreds of emoji and letters with marks.</summary>
    private const long FallbackCacheBudget = 256 * 1024;

    // Each one is read when somebody needs it.
    private readonly Lazy<FontSet>[] _sets;

    private readonly FallbackFonts _fallbackFonts = new();

    // For TryGetFallback, which has no shaper of the caller. One thread at a time can use it.
    private readonly Lock _fallbackLock = new();
    private FallbackFinder? _fallbackFinder;

    private FontCollection(params Lazy<FontSet>[] sets) => _sets = sets;

    /// <summary>Gets the collection without a font.</summary>
    public static FontCollection Empty { get; } = new();

    /// <summary>Gets the fonts that are installed on the computer, for all users and for the current one.</summary>
    /// <remarks>
    /// <para>
    /// This property reads nothing yet. The first call that needs the fonts reads the names of all of them, which can take some tenths of a second. It
    /// can be <see cref="GetFont(string, double)"/>, or the layout of a text with a character that its font does not have. To keep this away from the
    /// first frame, call <see cref="GetFamilyNames"/> on another thread when the application starts.
    /// </para>
    /// <para>
    /// A font that is installed later is not found until the application starts again. A system can have no fonts at all, as a container of Linux
    /// often does.
    /// </para>
    /// </remarks>
    public static FontCollection System { get; } = new(new Lazy<FontSet>(static () => FontSet.Load(SystemFonts.GetFiles())));

    /// <summary>Creates a collection of fonts that are loaded.</summary>
    /// <param name="faces">The fonts. Of two that are equally right, the first one is found. Faces without supported glyph data are skipped.</param>
    /// <returns>The collection.</returns>
    /// <exception cref="ArgumentNullException">A font is <see langword="null"/>.</exception>
    public static FontCollection FromFaces(params ReadOnlySpan<FontFace> faces)
    {
        var fonts = new FontEntry[faces.Length];
        var count = 0;
        for (var i = 0; i < faces.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(faces[i], nameof(faces));
            if (FontSet.CanUse(faces[i]))
            {
                fonts[count++] = new FontEntry(faces[i], path: null);
            }
        }
        return new FontCollection(new Lazy<FontSet>(new FontSet(fonts.AsSpan(0, count))));
    }

    /// <summary>Creates a collection from the TrueType and OpenType files in a folder and up to eight levels of subfolders.</summary>
    /// <param name="path">The path of the folder.</param>
    /// <returns>The collection. Files that are no fonts are left out.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a path.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static FontCollection FromFolder(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new FontCollection(new Lazy<FontSet>(FontSet.Load(SystemFonts.GetFiles(Path.GetFullPath(path)))));
    }

    /// <summary>Puts collections together, such as the fonts of an application and the ones of the system.</summary>
    /// <param name="collections">The collections. A font is taken from the first one that has the family, or the character that is missing.</param>
    /// <returns>The collection.</returns>
    /// <exception cref="ArgumentNullException">A collection is <see langword="null"/>.</exception>
    public static FontCollection Combine(params ReadOnlySpan<FontCollection> collections)
    {
        var sets = new UnsafeList<Lazy<FontSet>>();
        foreach (var collection in collections)
        {
            ArgumentNullException.ThrowIfNull(collection, nameof(collections));
            foreach (var set in collection._sets)
            {
                sets.Add(set);
            }
        }
        return new FontCollection(sets.ToArray());
    }

    /// <summary>Gets the names of the families, sorted, in English if the font has an English name.</summary>
    /// <returns>A new array. Fonts that the system hides from users are not in it, but can be found.</returns>
    public string[] GetFamilyNames()
    {
        var names = new UnsafeList<string>();
        foreach (var set in _sets)
        {
            foreach (var name in set.Value.FamilyNames)
            {
                names.Add(name);
            }
        }

        var sorted = names.AsSpan();
        sorted.Sort(StringComparer.OrdinalIgnoreCase);
        var count = 0;
        foreach (var name in sorted)
        {
            if (count == 0 || !sorted[count - 1].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                sorted[count++] = name;
            }
        }
        return sorted[..count].ToArray();
    }

    /// <summary>Finds the regular font of a family.</summary>
    /// <param name="family">The name of the family, see <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <param name="font">The font, or <see langword="null"/> if there is no such family.</param>
    /// <returns><see langword="true"/> if the collection has the family.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public bool TryGetFont(string family, double size, [NotNullWhen(true)] out Font? font) => TryGetFont(family, size, default, out font);

    /// <summary>Finds the font of a family that comes next to a style.</summary>
    /// <param name="family">
    /// The name of the family, in any language that the font has. Upper and lower case are the same. The names <c>system-ui</c>,
    /// <c>sans-serif</c>, <c>serif</c>, <c>monospace</c> and <c>emoji</c> of CSS give a usual font of that kind.
    /// </param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">
    /// The style. As in CSS, the width counts first, then the slant with its angle, then the weight. The axes of a variable font are set to it. The
    /// font can have another style, if the family does not have it: <see cref="FontStyleRange.GetSynthesis"/> says what a browser changes then.
    /// </param>
    /// <param name="font">The font, or <see langword="null"/> if there is no such family.</param>
    /// <returns><see langword="true"/> if the collection has the family.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public bool TryGetFont(string family, double size, FontStyle style, [NotNullWhen(true)] out Font? font)
    {
        ArgumentNullException.ThrowIfNull(family);
        Font.ThrowIfNotASize(size);
        font = Find(family, size, style);
        if (font is null)
        {
            foreach (var other in KnownFamilies.GetGeneric(family))
            {
                font = Find(other, size, style);
                if (font is not null)
                {
                    break;
                }
            }
        }
        return font is not null;
    }

    /// <summary>Finds the regular font of the first family of a list that the collection has.</summary>
    /// <param name="families">The names of the families, see <see cref="TryGetFont(ReadOnlySpan{string}, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <param name="font">The font, or <see langword="null"/> if there is none of the families.</param>
    /// <returns><see langword="true"/> if the collection has one of the families.</returns>
    /// <exception cref="ArgumentNullException">A name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public bool TryGetFont(ReadOnlySpan<string> families, double size, [NotNullWhen(true)] out Font? font) => TryGetFont(families, size, default, out font);

    /// <summary>Finds a font of the first family of a list that the collection has, the one that comes next to a style.</summary>
    /// <param name="families">
    /// The names of the families, as in <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>. An earlier one goes before a later one, as in
    /// <c>font-family</c> of CSS, also if only a later one has the style.
    /// </param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">The style. The font can have another one, if the family does not have it.</param>
    /// <param name="font">The font, or <see langword="null"/> if there is none of the families.</param>
    /// <returns><see langword="true"/> if the collection has one of the families.</returns>
    /// <exception cref="ArgumentNullException">A name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public bool TryGetFont(ReadOnlySpan<string> families, double size, FontStyle style, [NotNullWhen(true)] out Font? font)
    {
        foreach (var family in families)
        {
            ArgumentNullException.ThrowIfNull(family, nameof(families));
        }
        Font.ThrowIfNotASize(size);
        foreach (var family in families)
        {
            if (TryGetFont(family, size, style, out font))
            {
                return true;
            }
        }
        font = null;
        return false;
    }

    /// <summary>Gets the regular font of a family that must be there.</summary>
    /// <param name="family">The name of the family, see <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    /// <exception cref="KeyNotFoundException">The collection does not have the family.</exception>
    public Font GetFont(string family, double size) => GetFont(family, size, default);

    /// <summary>Gets the font of a family that must be there, the one that comes next to a style.</summary>
    /// <remarks>
    /// Each computer has other fonts, and some have none. For a font that can be missing, give a list of families, or call
    /// <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.
    /// </remarks>
    /// <param name="family">The name of the family, see <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">The style. The font can have another one, if the family does not have it.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    /// <exception cref="KeyNotFoundException">The collection does not have the family.</exception>
    public Font GetFont(string family, double size, FontStyle style)
        => TryGetFont(family, size, style, out var font) ? font : throw new KeyNotFoundException($"The collection has no font of the family '{family}'.");

    /// <summary>Gets the regular font of the first family of a list that the collection has.</summary>
    /// <param name="families">The names of the families, see <see cref="TryGetFont(ReadOnlySpan{string}, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException">A name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    /// <exception cref="KeyNotFoundException">The collection has none of the families.</exception>
    public Font GetFont(ReadOnlySpan<string> families, double size) => GetFont(families, size, default);

    /// <summary>Gets a font of the first family of a list that the collection has, the one that comes next to a style.</summary>
    /// <remarks>
    /// End the list with a generic name such as <c>sans-serif</c>. Nearly each computer has a font for it, but a container of Linux can have none.
    /// </remarks>
    /// <param name="families">The names of the families, see <see cref="TryGetFont(ReadOnlySpan{string}, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">The style. The font can have another one, if the family does not have it.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException">A name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    /// <exception cref="KeyNotFoundException">The collection has none of the families.</exception>
    public Font GetFont(ReadOnlySpan<string> families, double size, FontStyle style)
        => TryGetFont(families, size, style, out var font)
            ? font
            : throw new KeyNotFoundException($"The collection has no font of the families '{string.Join("', '", families)}'.");

    /// <summary>Finds a font for a text that another font does not have.</summary>
    /// <param name="look">Whether the text is shown as emoji. For an emoji, a font with colors goes before one without.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="size"/> is negative or not finite, or <paramref name="look"/> is not a valid value.
    /// </exception>
    /// <inheritdoc cref="TryGetFallback(ReadOnlySpan{char}, double, FontStyle, string?, out Font?, out int)"/>
#pragma warning disable CS1573 // The other parameters are inherited.
    public bool TryGetFallback(
        ReadOnlySpan<char> text, double size, FontStyle style, string? language, EmojiLook look, [NotNullWhen(true)] out Font? font, out int length)
#pragma warning restore CS1573
    {
        Font.ThrowIfNotASize(size);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)look, (uint)EmojiLook.Emoji, nameof(look));
        (font, length) = (null, 0);
        if (text.IsEmpty)
        {
            return false;
        }

        // The answer is often much shorter than the text. So it is searched in a part first, which grows as long as the answer reaches its end.
        for (var partLength = Math.Min(text.Length, 64); ; partLength = (int)Math.Min(text.Length, 2L * partLength))
        {
            using var propertiesBuffer = new PooledBuffer<CharacterProperties>(partLength);
            using var boundariesBuffer = new PooledBuffer<TextBoundaries>(partLength + 1);
            var part = text[..partLength];
            var properties = propertiesBuffer.Span;
            var boundaries = boundariesBuffer.Span;
            boundaries.Clear();
            UnicodeData.GetProperties(part, properties);
            ClusterBreaker.Find(properties, boundaries);
            var fallbackText = new FallbackText { Text = part, Properties = properties, Boundaries = boundaries, Language = language, Look = look };
            lock (_fallbackLock)
            {
                _fallbackFinder ??= CreateFallbackFinder(new TextShaper(FallbackCacheBudget));
                font = _fallbackFinder.FindRun(fallbackText, new FontRequest(null, size, style, default), out length);
            }

            // The last character of a part can go on after it.
            var last = partLength - 1;
            while (last > 0 && (boundaries[last] & TextBoundaries.Character) == 0)
            {
                last--;
            }
            if (partLength == text.Length || length < last)
            {
                return font is not null;
            }
        }
    }

    /// <summary>Finds a font for a text that another font does not have.</summary>
    /// <remarks>
    /// <para>
    /// The text is usually a part that <see cref="ShapedText.TryFindMissing"/> gave. If it needs several fonts, call this method again with the rest of it:
    /// </para>
    /// <code>
    /// using var shaper = new TextShaper();
    /// var pieces = new List&lt;ShapedText>();
    /// var text = "Hello 日本語";
    /// var shaped = shaper.Shape(text, new TextRange(0, text.Length), font, default);
    /// if (shaped.TryFindMissing(0, out var missing))
    /// {
    ///     for (int place = missing.Start, length; place &lt; missing.End; place += length)
    ///     {
    ///         var rest = text.AsSpan(place, missing.End - place);
    ///         FontCollection.System.TryGetFallback(rest, font.Size, font.Style, "ja", out var other, out length);
    ///         pieces.Add(shaper.Shape(text, new TextRange(place, place + length), other ?? font, default));
    ///     }
    /// }
    /// </code>
    /// <para>
    /// The font is the best one for the first character, or the first word where letters join: first the families that a system has for the script and
    /// the language, then those of its user interface, then the font with the nearest style. The answer does not depend on earlier questions, on the size or
    /// on what comes after the text. Private characters get no font, because each font has another picture for them.
    /// </para>
    /// <para>
    /// A font without colors can have an emoji too, so it is not missing then. <see cref="TextAnalysis.IsEmoji"/> says which characters should have
    /// colors.
    /// </para>
    /// <para>
    /// The collection remembers what it found. Several threads can call this method, also at the same time. The first call reads the fonts, see
    /// <see cref="System"/>.
    /// </para>
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">The style. As in <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>, the font can have another one.</param>
    /// <param name="language">
    /// The language as a BCP 47 tag, or <see langword="null"/>. The same Chinese characters look different in Chinese, Japanese and Korean.
    /// </param>
    /// <param name="font">The font, or <see langword="null"/> if no font has the start of the text.</param>
    /// <param name="length">
    /// How much of the text the font has, from its start. If there is no font, this is what no font has. It is at least one whole character, also with a
    /// damaged font, and 0 only for an empty text. So a loop over the text always ends.
    /// </param>
    /// <returns><see langword="true"/> if there is a font.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public bool TryGetFallback(ReadOnlySpan<char> text, double size, FontStyle style, string? language, [NotNullWhen(true)] out Font? font, out int length) =>
        TryGetFallback(text, size, style, language, EmojiLook.Automatic, out font, out length);

    /// <summary>Gets how often an order of the fonts was made, for the tests.</summary>
    internal int FallbackSearchCount
    {
        get
        {
            var count = 0;
            foreach (var set in _sets)
            {
                count += set.Value.FallbackOrder.SearchCount;
            }
            return count;
        }
    }

    /// <summary>Creates what finds a font for a text that another font does not have. One thread at a time can use it.</summary>
    /// <param name="shaper">The shaper that it uses.</param>
    internal FallbackFinder CreateFallbackFinder(TextShaper shaper) => new(_sets, _fallbackFonts, shaper);

    private Font? Find(string family, double size, FontStyle style)
    {
        foreach (var set in _sets)
        {
            if (StyleMatcher.Find(set.Value.GetFamily(family), style) is { } entry && entry.GetFace() is { } face)
            {
                return new Font(face, size, new FontOptions { Variations = face.GetVariations(style) });
            }
        }
        return null;
    }
}
