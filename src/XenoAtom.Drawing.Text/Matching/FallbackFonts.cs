// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>What a font that helps out should be like.</summary>
/// <param name="Asking">The font that does not have the text, or <see langword="null"/>. If its face is the best one, it is the result itself.</param>
/// <param name="Size">The size.</param>
/// <param name="Style">The style.</param>
/// <param name="Options">The options of the text. Another face takes only what does not belong to the first one: see <see cref="FontOptions.ForOtherFace"/>.</param>
internal readonly record struct FontRequest(Font? Asking, double Size, FontStyle Style, FontOptions Options)
{
    /// <summary>Asks for a font that is like another one.</summary>
    public FontRequest(Font font)
        : this(font, font.Size, font.Style, font.Options)
    {
    }
}

/// <summary>
/// Remembers the fonts that were made of the faces of a collection. Which face a text needs does not depend on the size, so this is a question of its
/// own: a text that zooms gets a new font in each frame, but nothing is searched.
/// </summary>
internal sealed class FallbackFonts
{
    /// <summary>How many fonts are kept. Forgetting them costs time only: they come out equal again.</summary>
    private const int MaximumCount = 256;

    private readonly Lock _lock = new();
    private UnsafeDictionary<(FontEntry Entry, double Size, FontStyle Style, FontOptions Options), Font> _fonts = new();

    /// <summary>Gets a font of a face.</summary>
    /// <returns>The font, or <see langword="null"/> when its file is not there any more.</returns>
    public Font? Get(FontEntry entry, in FontRequest request)
    {
        Font? font;
        var key = (entry, request.Size, request.Style, request.Options);
        lock (_lock)
        {
            if (!_fonts.TryGetValue(key, out font))
            {
                if (entry.GetFace() is not { } face)
                {
                    return null;
                }
                font = new Font(face, request.Size, request.Options.ForOtherFace(face, request.Style));
                if (_fonts.Count == MaximumCount)
                {
                    _fonts.Clear();
                }
                _fonts.Add(key, font);
            }
        }

        // The face of the text itself can be the best one for the parts of an emoji. Its font has the palette and the axes that the caller chose.
        return request.Asking is { } asking && ReferenceEquals(asking.Face, font.Face) ? asking : font;
    }
}
