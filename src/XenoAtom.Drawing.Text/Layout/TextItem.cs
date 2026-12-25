// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Layout;

internal enum TextItemKind : byte
{
    /// <summary>Text with glyphs.</summary>
    Text,

    /// <summary>A character that goes to the next tab stop.</summary>
    Tab,

    /// <summary>A place for something that is not text.</summary>
    Box,

    /// <summary>A line break. It takes no space.</summary>
    LineBreak,
}

/// <summary>A part of a paragraph with one kind, font, direction and script. It can have several colors.</summary>
internal readonly struct TextItem
{
    public required int Start { get; init; }

    public required int End { get; init; }

    public required TextItemKind Kind { get; init; }

    /// <summary>Gets the level of UAX #9: odd from right to left.</summary>
    public required byte Level { get; init; }

    public UnicodeScript Script { get; init; }

    /// <summary>Gets the font, which is not the one of the style when that one does not have the text. Only a text has it.</summary>
    public Font? Font { get; init; }

    /// <summary>Gets the glyphs of the whole item. Only a text has them.</summary>
    public ShapedText? Shaped { get; init; }

    public string? Language { get; init; }

    /// <summary>Tests whether both sides of a place in the item keep their glyphs when a line ends there.</summary>
    public bool CanCutAt(int index) => Shaped is null || Shaped.CanCutAt(index - Start);
}

/// <summary>A paragraph: the text up to a paragraph separator, with it.</summary>
/// <param name="Start">The start in the text.</param>
/// <param name="End">The end in the text.</param>
/// <param name="Level">The level of UAX #9: 0 from left to right, 1 from right to left.</param>
internal readonly record struct TextParagraph(int Start, int End, byte Level);
