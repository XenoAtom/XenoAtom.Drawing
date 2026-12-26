// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text;

/// <summary>Fonts that are found by the name of their family and by their style: those of the system, of a folder, or fonts that are already loaded.</summary>
/// <remarks>
/// A collection does not change, and several threads can use it.
/// </remarks>
public sealed class FontCollection
{
    // Each one is read when somebody needs it.
    private readonly Lazy<FontSet>[] _sets;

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
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
    public bool TryGetFont(string family, double size, [NotNullWhen(true)] out Font? font) => TryGetFont(family, size, default, out font);

    /// <summary>Finds the font of a family that comes next to a style.</summary>
    /// <param name="family">
    /// The name of the family, in any language that the font has. Upper and lower case are the same. The names <c>system-ui</c>,
    /// <c>sans-serif</c>, <c>serif</c>, <c>monospace</c> and <c>emoji</c> of CSS give a usual font of that kind.
    /// </param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">
    /// The style. As in CSS, the width counts first, then the slant with its angle, then the weight. The axes of a variable font are set to it. No
    /// font is made bolder or slanted by force, so the font can have another style.
    /// </param>
    /// <param name="font">The font, or <see langword="null"/> if there is no such family.</param>
    /// <returns><see langword="true"/> if the collection has the family.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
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

    /// <summary>Gets the regular font of a family that must be there.</summary>
    /// <param name="family">The name of the family, see <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
    /// <exception cref="KeyNotFoundException">The collection does not have the family.</exception>
    public Font GetFont(string family, double size) => GetFont(family, size, default);

    /// <summary>Gets the font of a family that must be there, the one that comes next to a style.</summary>
    /// <remarks>
    /// Each computer has other fonts, and some have none. For a font that can be missing, call
    /// <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.
    /// </remarks>
    /// <param name="family">The name of the family, see <see cref="TryGetFont(string, double, FontStyle, out Font?)"/>.</param>
    /// <param name="size">The size of the font.</param>
    /// <param name="style">The style. The font can have another one, if the family does not have it.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
    /// <exception cref="KeyNotFoundException">The collection does not have the family.</exception>
    public Font GetFont(string family, double size, FontStyle style)
        => TryGetFont(family, size, style, out var font) ? font : throw new KeyNotFoundException($"The collection has no font of the family '{family}'.");

    /// <summary>Finds a font for a text that another font does not have, with <see cref="FallbackFinder"/>.</summary>
    internal Font? FindFallback(ReadOnlySpan<char> text, Font font, string? language, TextShaper shaper)
    {
        var sets = new FontSet[_sets.Length];
        for (var i = 0; i < sets.Length; i++)
        {
            sets[i] = _sets[i].Value;
        }
        return FallbackFinder.Find(sets, text, font, language, shaper);
    }

    private Font? Find(string family, double size, FontStyle style)
    {
        foreach (var set in _sets)
        {
            if (StyleMatcher.Find(set.Value.GetFamily(family), style) is { } entry && entry.GetFace() is { } face)
            {
                return new Font(face, size, new FontOptions { Variations = entry.GetVariations(face, style) });
            }
        }
        return null;
    }
}
