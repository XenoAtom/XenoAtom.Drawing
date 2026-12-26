// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>What a collection remembers of a font. The font of a file is loaded again when somebody wants it.</summary>
internal sealed class FontEntry
{
    private static readonly FontCoverage s_noCoverage = FontCoverage.Create(0, static (_, _) => { });

    private readonly string? _path;
    private readonly int _index;
    private readonly FontFace? _face;
    private readonly WeakReference<FontFace> _loadedFace;
    private FontCoverage? _coverage;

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
        HasColor = face.HasColorGlyphs;
        Style = face.Style;
        StyleRange = face.StyleRange;
    }

    /// <summary>Gets the name of the family that a user sees.</summary>
    public string FamilyName { get; }

    /// <summary>Gets all names of the family: in each language, and the names for old applications, such as <c>Segoe UI Semibold</c>.</summary>
    public string[] FamilyNames { get; }

    public FontStyle Style { get; }

    /// <summary>Gets the styles that the font can have.</summary>
    public FontStyleRange StyleRange { get; }

    public bool HasColor { get; }

    /// <summary>Gets the characters that the font has. It has none when its file is not there any more.</summary>
    public FontCoverage Coverage => _coverage ??= GetFace()?.ReadCoverage() ?? s_noCoverage;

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
}
