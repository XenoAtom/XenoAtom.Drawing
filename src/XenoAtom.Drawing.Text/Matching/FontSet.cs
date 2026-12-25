// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Fonts with the names of their families. It is immutable.</summary>
internal sealed class FontSet
{
    private UnsafeDictionary<string, FontEntry[]> _families = new();

    /// <param name="fonts">The fonts. Of two equal ones, the first one is taken.</param>
    public FontSet(ReadOnlySpan<FontEntry> fonts)
    {
        Fonts = fonts.ToArray();
        var names = new UnsafeList<string>();
        foreach (var font in fonts)
        {
            foreach (var name in font.FamilyNames)
            {
                ref var family = ref _families.GetValueRefOrAddDefault(GetKey(name), out _)!;
                family = family is null ? [font] : [.. family, font];
            }

            // A name with a dot at its start is hidden: the fonts of the user interface of macOS.
            if (font.FamilyName.Length > 0 && font.FamilyName[0] != '.' && !names.Contains(font.FamilyName))
            {
                names.Add(font.FamilyName);
            }
        }
        FamilyNames = names.ToArray();
    }

    public FontEntry[] Fonts { get; }

    /// <summary>Gets the names of the families that a user sees.</summary>
    public string[] FamilyNames { get; }

    /// <summary>Loads the fonts of files. A file that is no font, or whose glyphs cannot be drawn, is left out.</summary>
    public static FontSet Load(ReadOnlySpan<string> files)
    {
        var fonts = new UnsafeList<FontEntry>(files.Length);
        foreach (var file in files)
        {
            var count = 1;
            for (var i = 0; i < count; i++)
            {
                try
                {
                    var face = FontFace.Load(file, i, out count);
                    if (CanUse(face))
                    {
                        fonts.Add(new FontEntry(face, file));
                    }
                }
                catch (InvalidDataException)
                {
                    // Another face in the same file may still work.
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
                {
                    break; // The file disappeared or changed.
                }
            }
        }
        return new FontSet(fonts.AsSpan());
    }

    /// <summary>Gets the fonts of a family.</summary>
    /// <returns>The fonts. It is empty when there is no such family.</returns>
    public ReadOnlySpan<FontEntry> GetFamily(string name) => _families.TryGetValue(GetKey(name), out var fonts) ? fonts : [];

    // The font of last resort has a picture for each block of Unicode, so it would hide that a character is missing.
    internal static bool CanUse(FontFace face) => face.HasDrawableGlyphs && face.PostScriptName != "LastResort";

    private static string GetKey(string name) => name.ToUpperInvariant();
}
