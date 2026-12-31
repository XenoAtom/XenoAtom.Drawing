// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>
/// A text as lines, with the place of everything in it. <see cref="Create(ReadOnlySpan{char}, TextStyle)"/> makes it of a text with one style, and a
/// <see cref="TextLayoutBuilder"/> of one with several.
/// </summary>
/// <remarks>
/// <para>The layout starts at 0, 0. X goes to the right and Y down, in the unit of the size of the fonts.</para>
/// <para>A layout does not change, and several threads can use it. A <see cref="ReusableTextLayout"/> gets another text in the same memory.</para>
/// </remarks>
public sealed class TextLayout : TextLayoutBase
{
    internal TextLayout(string text, TextBoundaries[] boundaries, double[] advances)
    {
        _textString = text;
        _textLength = text.Length;
        _boundaries = boundaries;
        _advances = advances;
    }

    /// <summary>Gets the whole text, also what is not shown. An inline box is the character <c>U+FFFC</c>.</summary>
    public new string Text => _textString!;

    /// <summary>Gets what to draw: the runs of all lines, line by line and from left to right.</summary>
    public ReadOnlySpan<TextRun> Runs => _runs;

    /// <summary>Gets whether the boundaries have the words of a <see cref="TextLayoutOptions.Segmenter"/>.</summary>
    internal bool HasWords
    {
        get => _hasWords;
        init => _hasWords = value;
    }

    internal TextLine[] LineArray
    {
        get => _lines;
        init
        {
            _lines = value;
            _lineCount = value.Length;
        }
    }

    internal InlineBox[] InlineBoxArray
    {
        get => _boxes;
        init
        {
            _boxes = value;
            _boxCount = value.Length;
        }
    }

    internal TextDecorationLine[] DecorationArray
    {
        get => _decorations;
        init
        {
            _decorations = value;
            _decorationCount = value.Length;
        }
    }

    internal TextRun[] RunArray
    {
        get => _runs;
        init
        {
            _runs = value;
            _runCount = value.Length;
        }
    }

    /// <summary>Makes a layout of a text with one style. Its lines end only where the text has a line break.</summary>
    /// <inheritdoc cref="Create(ReadOnlySpan{char}, TextStyle, TextLayoutOptions)" path="/remarks" />
    /// <param name="text">The text. It can be empty.</param>
    /// <param name="style">Its style.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static TextLayout Create(ReadOnlySpan<char> text, TextStyle style) => Create(text, style, TextLayoutOptions.Default);

    /// <summary>Makes a layout of a text with one style.</summary>
    /// <remarks>
    /// This is for a single text. For many, keep a <see cref="TextLayoutBuilder"/>: it has its memory already, and remembers the last texts. Characters
    /// that the font does not have come from <see cref="FontCollection.System"/>. A builder can have other fonts for them.
    /// </remarks>
    /// <param name="text">The text. It can be empty.</param>
    /// <param name="style">Its style.</param>
    /// <param name="options">The width of the lines and all that belongs to it.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public static TextLayout Create(ReadOnlySpan<char> text, TextStyle style, TextLayoutOptions options)
    {
        using var builder = new TextLayoutBuilder(FontCollection.System, TextShaper.DefaultCacheBudget, glyphsPool: null);
        return builder.Append(text, style).Build(options);
    }

    /// <inheritdoc />
    public override void Draw(ITextTarget target, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (ref readonly var run in _runs.AsSpan())
        {
            if (run.Glyphs is { } glyphs)
            {
                target.DrawGlyphs(glyphs, run.Style.Color, transform);
            }
        }
        foreach (ref readonly var line in _decorations.AsSpan())
        {
            target.FillRect(line.Bounds, line.Color, transform);
        }
    }

    /// <inheritdoc />
    public override void Draw(ITextTarget target, in Matrix3x2F64 transform, Color color)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (ref readonly var run in _runs.AsSpan())
        {
            if (run.Glyphs is { } glyphs)
            {
                target.DrawGlyphs(glyphs, color, transform);
            }
        }
        foreach (ref readonly var line in _decorations.AsSpan())
        {
            target.FillRect(line.Bounds, color, transform);
        }
    }

    /// <inheritdoc />
    public override void AddOutline(PathBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (ref readonly var run in _runs.AsSpan())
        {
            if (run.Glyphs is { } glyphs)
            {
                builder.AddGlyphs(glyphs);
            }
        }
        foreach (ref readonly var line in _decorations.AsSpan())
        {
            builder.AddRect(line.Bounds);
        }
    }
}
