// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Layout;

namespace XenoAtom.Drawing.Text;

/// <summary>
/// A text as lines, with the place of everything in it. <see cref="Create(ReadOnlySpan{char}, TextStyle)"/> makes it of a text with one style, and a
/// <see cref="TextLayoutBuilder"/> of one with several.
/// </summary>
/// <remarks>
/// <para>The layout starts at 0, 0. X goes to the right and Y down, in the unit of the size of the fonts.</para>
/// <para>A layout does not change, and several threads can use it. A <see cref="ReusableTextLayout"/> gets another text in the same memory.</para>
/// </remarks>
public sealed class TextLayout
{
    private readonly TextBoundaries[] _boundaries;

    // The space of each unit of the text, 0 for what is not shown. Places of carets are sums of it.
    private readonly double[] _advances;

    internal TextLayout(string text, TextBoundaries[] boundaries, double[] advances)
    {
        Text = text;
        _boundaries = boundaries;
        _advances = advances;
    }

    /// <summary>Gets the whole text, also what is not shown. An inline box is the character <c>U+FFFC</c>.</summary>
    public string Text { get; }

    /// <summary>Gets the width of the widest line, without the spaces at the end of lines.</summary>
    public double Width { get; internal init; }

    /// <summary>Gets the height of all lines.</summary>
    public double Height { get; internal init; }

    /// <summary>Gets whether a part of the text is not shown, because of <see cref="TextLayoutOptions.MaxLines"/> or an ellipsis.</summary>
    public bool IsTruncated { get; internal init; }

    /// <summary>Gets whether the boundaries have the words of a <see cref="TextLayoutOptions.Segmenter"/>.</summary>
    internal bool HasWords { get; init; }

    /// <summary>Gets the lines, from top to bottom. There is always at least one.</summary>
    public ReadOnlySpan<TextLine> Lines => LineArray;

    /// <summary>Gets what to draw: the runs of all lines, line by line and from left to right.</summary>
    public ReadOnlySpan<TextRun> Runs => RunArray;

    /// <summary>Gets the inline boxes that are shown.</summary>
    public ReadOnlySpan<InlineBox> InlineBoxes => InlineBoxArray;

    /// <summary>Gets the lines below and through the text.</summary>
    public ReadOnlySpan<TextDecorationLine> Decorations => DecorationArray;

    internal TextLine[] LineArray { get; init; } = [];

    internal InlineBox[] InlineBoxArray { get; init; } = [];

    internal TextDecorationLine[] DecorationArray { get; init; } = [];

    internal TextRun[] RunArray { get; init; } = [];

    private LayoutQueries Queries => new(Text, _boundaries, _advances, LineArray, RunArray, HasWords);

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

    /// <summary>Draws the text with its lines below and through it.</summary>
    /// <param name="target">What it is drawn to, such as the <c>PictureRecorder</c> of <c>XenoAtom.Drawing</c>.</param>
    /// <param name="position">The place of the top left corner of the layout.</param>
    /// <remarks>Inline boxes are not drawn: <see cref="InlineBoxes"/> says where they are.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void Draw(ITextTarget target, PointF64 position) => Draw(target, Matrix3x2F64.CreateTranslation(position.X, position.Y));

    /// <summary>Draws the text with its lines below and through it.</summary>
    /// <param name="target">What it is drawn to, such as the <c>PictureRecorder</c> of <c>XenoAtom.Drawing</c>.</param>
    /// <param name="transform">The matrix from the space of the layout to the one of the target.</param>
    /// <remarks>Inline boxes are not drawn: <see cref="InlineBoxes"/> says where they are.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void Draw(ITextTarget target, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (ref readonly var run in Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                target.DrawGlyphs(glyphs, run.Style.Color, transform);
            }
        }
        foreach (ref readonly var line in Decorations)
        {
            target.FillRect(line.Bounds, line.Color, transform);
        }
    }

    /// <summary>Draws the text with its lines below and through it, all in one color instead of those of the styles.</summary>
    /// <inheritdoc cref="Draw(ITextTarget, in Matrix3x2F64, Color)" path="/remarks" />
    /// <param name="target">What it is drawn to, such as the <c>PictureRecorder</c> of <c>XenoAtom.Drawing</c>.</param>
    /// <param name="position">The place of the top left corner of the layout.</param>
    /// <param name="color">The color. Emoji and other glyphs that have colors of their own keep them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void Draw(ITextTarget target, PointF64 position, Color color) => Draw(target, Matrix3x2F64.CreateTranslation(position.X, position.Y), color);

    /// <summary>Draws the text with its lines below and through it, all in one color instead of those of the styles.</summary>
    /// <remarks>
    /// This is for a text whose color changes while its lines stay, such as the label of a button under the mouse: the layout can be drawn again as it
    /// is. Inline boxes are not drawn: <see cref="InlineBoxes"/> says where they are.
    /// </remarks>
    /// <param name="target">What it is drawn to, such as the <c>PictureRecorder</c> of <c>XenoAtom.Drawing</c>.</param>
    /// <param name="transform">The matrix from the space of the layout to the one of the target.</param>
    /// <param name="color">The color. Emoji and other glyphs that have colors of their own keep them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void Draw(ITextTarget target, in Matrix3x2F64 transform, Color color)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (ref readonly var run in Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                target.DrawGlyphs(glyphs, color, transform);
            }
        }
        foreach (ref readonly var line in Decorations)
        {
            target.FillRect(line.Bounds, color, transform);
        }
    }

    /// <summary>Adds the outlines of all glyphs and the lines below and through the text to a path, such as for a stroke or a clip.</summary>
    /// <remarks>
    /// Fill the path with <see cref="FillRule.NonZero"/>. The points are in the space of the layout. A glyph without an outline, such as an emoji that is
    /// only a bitmap, adds nothing, and inline boxes are not in it.
    /// </remarks>
    /// <param name="builder">Gets the outlines. What is in it already stays.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public void AddOutline(PathBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (ref readonly var run in Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                builder.AddGlyphs(glyphs);
            }
        }
        foreach (ref readonly var line in Decorations)
        {
            builder.AddRect(line.Bounds);
        }
    }

    /// <summary>Finds what is at a point.</summary>
    /// <param name="point">The point. Outside of the text, the nearest line and the nearest character in it are taken.</param>
    /// <returns>The place for a caret, and the character.</returns>
    public TextHit HitTest(PointF64 point) => Queries.HitTest(point);

    /// <summary>Gets the place of a caret.</summary>
    /// <param name="position">The place in the text. Inside of what a reader takes for one character, it is the start of that character.</param>
    /// <returns>
    /// A rectangle with the height of the line and without a width, so there is nothing to fill. <see cref="GetCaret(TextPosition, double)"/> gives one
    /// to draw.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not in the text or at its end.</exception>
    public RectF64 GetCaret(TextPosition position) => GetCaret(position, 0);

    /// <summary>Gets a caret to draw, as a rectangle to fill.</summary>
    /// <param name="position">The place in the text. Inside of what a reader takes for one character, it is the start of that character.</param>
    /// <param name="width">The width of the caret.</param>
    /// <returns>A rectangle with the height of the line, whose left side is at the place.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The index is not in the text or at its end, or <paramref name="width"/> is negative or not finite.
    /// </exception>
    public RectF64 GetCaret(TextPosition position, double width) => Queries.GetCaret(position, width);

    /// <summary>Gets the line that has a place in the text.</summary>
    /// <param name="position">The place in the text.</param>
    /// <returns>The index in <see cref="Lines"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not in the text or at its end.</exception>
    public int GetLineIndex(TextPosition position) => Queries.GetLineIndex(position);

    /// <summary>Gets the next place to the left on the screen, as the left arrow key moves a caret.</summary>
    /// <remarks>
    /// <para>
    /// A step goes over one visible character, and the caret stays beside it. Where the text changes its direction, the index can jump, and in a text
    /// from right to left it grows. <see cref="GetCharacter"/> gives the step in the order of the text.
    /// </para>
    /// <para>
    /// At the side of a line, the step goes on to another one: from the end of a line to the start of the next, and from the start to the end of the line
    /// before. The left side is the start, unless <see cref="TextLine.IsRightToLeft"/> is <see langword="true"/>. Where a text wraps, the end of a line
    /// and the start of the next can be the same place in the text. Then the step takes the start of the next line.
    /// </para>
    /// </remarks>
    /// <param name="position">The place in the text. Inside of what a reader takes for one character, it is the start of that character.</param>
    /// <returns>The next place, or <paramref name="position"/> without a change if there is none in the layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not in the text or at its end.</exception>
    public TextPosition GetPositionLeftOf(TextPosition position) => Queries.GetPositionLeftOf(position);

    /// <summary>Gets the next place to the right on the screen, as the right arrow key moves a caret.</summary>
    /// <inheritdoc cref="GetPositionLeftOf(TextPosition)" path="/remarks" />
    /// <param name="position">The place in the text. Inside of what a reader takes for one character, it is the start of that character.</param>
    /// <returns>The next place, or <paramref name="position"/> without a change if there is none in the layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not in the text or at its end.</exception>
    public TextPosition GetPositionRightOf(TextPosition position) => Queries.GetPositionRightOf(position);

    /// <summary>Gets the area of a selected text. An empty range selects nothing, even inside a character.</summary>
    /// <param name="range">The text. Its end can be before its start. A character that is in it in part counts as a whole.</param>
    /// <returns>
    /// Rectangles with the height of their lines, from top to bottom and from left to right. A line can have several ones, when it has text of
    /// both directions. Line breaks have no area.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the text.</exception>
    public RectF64[] GetSelection(TextRange range)
    {
        Span<RectF64> few = stackalloc RectF64[16];
        var count = GetSelection(range, few);
        if (count <= few.Length)
        {
            return few[..count].ToArray();
        }
        var all = new RectF64[count];
        GetSelection(range, all);
        return all;
    }

    /// <summary>Gets the area of a selected text without an allocation. An empty range selects nothing, even inside a character.</summary>
    /// <param name="range">The text. Its end can be before its start. A character that is in it in part counts as a whole.</param>
    /// <param name="destination">
    /// Where the rectangles are written, which are those of <see cref="GetSelection(TextRange)"/>. If it is too short, it gets the first ones.
    /// </param>
    /// <returns>
    /// The number of rectangles of the area. It is larger than the length of <paramref name="destination"/> when that is too short: call the method
    /// again with a longer one.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the text.</exception>
    public int GetSelection(TextRange range, Span<RectF64> destination) => Queries.GetSelection(range, destination);

    /// <summary>Gets what a reader takes for one character: a letter with its accents, or an emoji of several parts.</summary>
    /// <param name="index">A place in the text.</param>
    /// <returns>The text of the character. It is empty at the end of the text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not in the text or at its end.</exception>
    public TextRange GetCharacter(int index) => Queries.GetCharacter(index);

    /// <summary>Gets the word at a place, as a double click selects it.</summary>
    /// <param name="index">A place in the text.</param>
    /// <returns>The text of the word, or of what stands between two words. It is empty at the end of the text.</returns>
    /// <remarks>
    /// The rules are those of Unicode. In languages without spaces, such as Chinese, Japanese and Thai, a word is a single character or a run of letters, because
    /// finding the words needs a dictionary. <see cref="TextLayoutOptions.Segmenter"/> can have one.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not in the text or at its end.</exception>
    public TextRange GetWord(int index) => Queries.GetWord(index);
}
