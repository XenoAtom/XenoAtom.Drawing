// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Interop;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Fonts with the names of their families. It is immutable.</summary>
internal sealed class FontSet
{
    private UnsafeDictionary<string, FontEntry[]> _families = new();

    /// <param name="fonts">The fonts. Of two equal ones, the first one is taken.</param>
    public FontSet(ReadOnlySpan<FontEntry> fonts)
    {
        Fonts = fonts.ToArray();
        FallbackOrder = new FallbackOrder(this);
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

    /// <summary>Gets the order of the fonts for a text that another font does not have.</summary>
    public FallbackOrder FallbackOrder { get; }

    /// <summary>Gets the names of the families that a user sees.</summary>
    public string[] FamilyNames { get; }

    /// <summary>Loads the fonts of files. A file that is no font, or whose glyphs cannot be drawn, is left out.</summary>
    public static FontSet Load(ReadOnlySpan<string> files)
    {
        var fonts = new UnsafeList<FontEntry>(files.Length);
        foreach (var file in files)
        {
            AddFonts(file, ref fonts);
        }
        return new FontSet(fonts.AsSpan());
    }

    // All fonts of a file share its memory, because opening it takes longer than reading what an entry needs.
    private static void AddFonts(string file, ref UnsafeList<FontEntry> fonts)
    {
        hb_blob_t data;
        try
        {
            data = FontData.Create(file, FontLoadOptions.Default);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return; // The file is empty, disappeared, or must not be read
        }

        try
        {
            var count = 1;
            for (var i = 0; i < count; i++)
            {
                try
                {
                    var face = FontFace.Load(hb_blob_reference(data), i, out count);
                    if (CanUse(face))
                    {
                        fonts.Add(new FontEntry(face, file));
                    }
                }
                catch (InvalidDataException)
                {
                    // Another face in the same file may still work.
                }
            }
        }
        finally
        {
            hb_blob_destroy(data);
        }
    }

    /// <summary>Gets the fonts of a family.</summary>
    /// <returns>The fonts. It is empty when there is no such family.</returns>
    public ReadOnlySpan<FontEntry> GetFamily(string name) => _families.TryGetValue(GetKey(name), out var fonts) ? fonts : [];

    // The font of last resort has a picture for each block of Unicode, so it would hide that a character is missing.
    internal static bool CanUse(FontFace face) => face.HasDrawableGlyphs && face.PostScriptName != "LastResort";

    private static string GetKey(string name) => name.ToUpperInvariant();
}
