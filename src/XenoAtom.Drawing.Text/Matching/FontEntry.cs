// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>What a collection remembers of a font. The font of a file is loaded again when somebody wants it.</summary>
internal sealed class FontEntry
{
    private static readonly OpenTypeTag s_weight = new("wght");
    private static readonly OpenTypeTag s_width = new("wdth");
    private static readonly OpenTypeTag s_slant = new("slnt");
    private static readonly OpenTypeTag s_italic = new("ital");

    private readonly string? _path;
    private readonly int _index;
    private readonly FontFace? _face;
    private readonly WeakReference<FontFace> _loadedFace;
    private ulong[]? _pages;

    /// <param name="face">The font.</param>
    /// <param name="path">The file to load it from again, or <see langword="null"/> to keep the font.</param>
    public FontEntry(FontFace face, string? path)
    {
        _path = path;
        _index = face.FaceIndex;
        _face = path is null ? face : null;
        _loadedFace = new WeakReference<FontFace>(face);

        FamilyName = face.FamilyName;
        FamilyNames = face.ReadFamilyNames();
        HasColor = face.HasColor;
        Style = face.Style;
        var weight = (double)Style.Weight;
        (MinimumWeight, MaximumWeight, MinimumWidth, MaximumWidth) = (weight, weight, Style.Width, Style.Width);
        HasItalic = Style.Slant == FontSlant.Italic;
        (HasAngles, MinimumAngle, MaximumAngle) = (!HasItalic, Style.ObliqueDegrees, Style.ObliqueDegrees);
        foreach (var axis in face.Axes)
        {
            if (axis.Tag == s_weight)
            {
                (MinimumWeight, MaximumWeight) = (axis.Minimum, axis.Maximum);
            }
            else if (axis.Tag == s_width)
            {
                (MinimumWidth, MaximumWidth) = (axis.Minimum, axis.Maximum);
            }
            else if (axis.Tag == s_italic)
            {
                HasItalic |= axis.Maximum >= 1;
                HasAngles |= axis.Minimum <= 0;
            }
            else if (axis.Tag == s_slant)
            {
                (HasAngles, MinimumAngle, MaximumAngle) = (true, -axis.Maximum, -axis.Minimum); // The axis counts the other way round.
            }
        }
    }

    /// <summary>Gets the name of the family that a user sees.</summary>
    public string FamilyName { get; }

    /// <summary>Gets all names of the family: in each language, and the names for old applications, such as <c>Segoe UI Semibold</c>.</summary>
    public string[] FamilyNames { get; }

    public FontStyle Style { get; }

    public bool HasColor { get; }

    public double MinimumWeight { get; }

    public double MaximumWeight { get; }

    public double MinimumWidth { get; }

    public double MaximumWidth { get; }

    /// <summary>Gets whether the font has italic letters. A variable font can have others too.</summary>
    public bool HasItalic { get; }

    /// <summary>Gets whether the font has letters that are not italic. The angles by which they can lean are from <see cref="MinimumAngle"/> to <see cref="MaximumAngle"/>.</summary>
    public bool HasAngles { get; }

    /// <summary>Gets the lowest angle in degrees, 0 for upright letters. Letters with an angle below 0 lean to the left.</summary>
    public double MinimumAngle { get; }

    /// <summary>Gets the highest angle in degrees, 0 for upright letters. Letters with an angle above 0 lean to the right.</summary>
    public double MaximumAngle { get; }

    /// <summary>Tests whether the font may have a character. It is <see langword="false"/> only when the font has none of the 256 characters around it.</summary>
    public bool MayHaveCharacter(int codePoint)
    {
        _pages ??= GetFace()?.ReadPages() ?? [];
        var page = codePoint >> 8;
        return page >> 6 < _pages.Length && (_pages[page >> 6] >> page & 1) != 0;
    }

    /// <summary>Gets the font.</summary>
    /// <returns>The font, or <see langword="null"/> when its file is not there any more.</returns>
    public FontFace? GetFace()
    {
        if (_face is not null)
        {
            return _face;
        }

        lock (_loadedFace)
        {
            if (!_loadedFace.TryGetTarget(out var face))
            {
                try
                {
                    face = FontFace.Load(_path!, _index);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentOutOfRangeException)
                {
                    return null;
                }
                _loadedFace.SetTarget(face);
            }
            return face;
        }
    }

    /// <summary>Gets the places on the axes that come next to a style.</summary>
    public FontVariation[] GetVariations(FontFace face, FontStyle style)
    {
        var slant = StyleMatcher.FindSlant(this, style);
        var variations = new FontVariation[face.Axes.Length];
        var count = 0;
        foreach (var axis in face.Axes)
        {
            double? value =
                axis.Tag == s_weight ? (double)style.Weight
                : axis.Tag == s_width ? style.Width
                : axis.Tag == s_italic ? (slant.IsItalic ? 1 : 0)
                : axis.Tag == s_slant ? 0 - slant.Angle
                : null;
            if (value is { } place)
            {
                variations[count++] = new FontVariation(axis.Tag, Math.Clamp(place, axis.Minimum, axis.Maximum));
            }
        }
        return variations[..count];
    }
}
