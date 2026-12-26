// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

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
    private readonly ShapedText _shaped;

    /// <summary>Creates a text.</summary>
    public TextItem(in ShapedText shaped, byte level, UnicodeScript script)
    {
        (Start, End) = shaped.Range;
        Kind = TextItemKind.Text;
        Level = level;
        Script = script;
        _shaped = shaped;
    }

    /// <summary>Creates something without glyphs.</summary>
    public TextItem(int start, int end, TextItemKind kind, byte level)
    {
        Start = start;
        End = end;
        Kind = kind;
        Level = level;
    }

    public int Start { get; }

    public int End { get; }

    public TextItemKind Kind { get; }

    /// <summary>Gets the level of UAX #9: odd from right to left.</summary>
    public byte Level { get; }

    public UnicodeScript Script { get; }

    /// <summary>
    /// Gets the glyphs of the whole item. Their font is not the one of the style when that one does not have the text. Only a text has them.
    /// </summary>
    [UnscopedRef]
    public ref readonly ShapedText Shaped => ref _shaped;

    /// <summary>Tests whether both sides of a place in the item keep their glyphs when a line ends there.</summary>
    public bool CanCutAt(int index) => index == Start || index == End || Kind != TextItemKind.Text || _shaped.Source!.CanCutAt(index - _shaped.Origin);
}

/// <summary>A paragraph: the text up to a paragraph separator, with it.</summary>
/// <param name="Start">The start in the text.</param>
/// <param name="End">The end in the text.</param>
/// <param name="Level">The level of UAX #9: 0 from left to right, 1 from right to left.</param>
internal readonly record struct TextParagraph(int Start, int End, byte Level);
