// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>What a <see cref="TextShaper"/> needs to know of a text beside its font. The default finds the direction and the script in the text.</summary>
/// <remarks>
/// The default is right for a text with one direction and one script. A paragraph can have several: <see cref="TextAnalysis.GetLevels"/> and
/// <see cref="TextAnalysis.GetScripts"/> say where they change, and each piece is shaped with its own.
/// </remarks>
public readonly record struct ShapingOptions
{
    /// <summary>Gets the direction. With <see cref="TextDirection.Auto"/>, it is the one of the first letter of the shaped text.</summary>
    public TextDirection Direction { get; init; }

    /// <summary>
    /// Gets the script, or <see langword="null"/> for the first one in the shaped text. It decides how letters join and where marks go, so a wrong one
    /// gives wrong glyphs.
    /// </summary>
    public UnicodeScript? Script { get; init; }

    /// <summary>
    /// Gets the language as a BCP 47 tag, such as <c>sr</c>, or <see langword="null"/>. Some fonts have other letters for a language. What is not a tag
    /// or longer than 63 characters is ignored.
    /// </summary>
    public string? Language { get; init; }
}
