// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Layout;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text;

/// <summary>
/// A text as lines, with the place of everything in it. <see cref="Create(ReadOnlySpan{char}, TextStyle)"/> makes it of a text with one style, and a
/// <see cref="TextLayoutBuilder"/> of one with several.
/// </summary>
/// <remarks>
/// <para>The layout starts at 0, 0. X goes to the right and Y down, in the unit of the size of the fonts.</para>
/// <para>A layout does not change, and several threads can use it.</para>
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
        using var builder = new TextLayoutBuilder();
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
    public TextHit HitTest(PointF64 point)
    {
        var lineIndex = FindLineAt(point.Y);
        ref readonly var line = ref LineArray[lineIndex];
        var found = -1;
        for (var i = line.FirstRun; i < line.FirstRun + line.RunCount; i++)
        {
            if (!RunArray[i].IsAdded)
            {
                found = i;
                if (point.X < RunArray[i].Left + RunArray[i].Width)
                {
                    break;
                }
            }
        }
        if (found < 0)
        {
            return new TextHit(new TextPosition(line.Range.Start), new TextRange(line.Range.Start, line.Range.Start), false);
        }

        ref readonly var run = ref RunArray[found];
        var start = run.Range.Start;
        var offset = 0.0;
        while (true)
        {
            var end = Math.Min(GetClusterEnd(start), run.Range.End);
            var width = Sum(start, end);
            var left = run.IsRightToLeft ? run.Left + run.Width - offset - width : run.Left + offset;
            if (end == run.Range.End || (run.IsRightToLeft ? point.X >= left : point.X < left + width))
            {
                var isFirstHalf = point.X < left + width / 2 != run.IsRightToLeft;
                var position = isFirstHalf ? new TextPosition(start) : Normalize(new TextPosition(end) { IsAfterPrevious = true });
                var isInside = point.X >= left && point.X < left + width && point.Y >= line.Top && point.Y < line.Top + line.Height;
                return new TextHit(position, new TextRange(start, end), isInside);
            }
            offset += width;
            start = end;
        }
    }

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
    public RectF64 GetCaret(TextPosition position, double width)
    {
        ThrowIfOutside(position.Index, nameof(position));
        if (!(width >= 0 && double.IsFinite(width)))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width must be finite and not negative.");
        }
        var (line, x) = Locate(position);
        return RectF64.FromSize(x, LineArray[line].Top, width, LineArray[line].Height);
    }

    /// <summary>Gets the line that has a place in the text.</summary>
    /// <param name="position">The place in the text.</param>
    /// <returns>The index in <see cref="Lines"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not in the text or at its end.</exception>
    public int GetLineIndex(TextPosition position)
    {
        ThrowIfOutside(position.Index, nameof(position));
        return Locate(position).Line;
    }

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
    public TextPosition GetPositionLeftOf(TextPosition position) => Step(position, toRight: false);

    /// <summary>Gets the next place to the right on the screen, as the right arrow key moves a caret.</summary>
    /// <inheritdoc cref="GetPositionLeftOf(TextPosition)" path="/remarks" />
    /// <param name="position">The place in the text. Inside of what a reader takes for one character, it is the start of that character.</param>
    /// <returns>The next place, or <paramref name="position"/> without a change if there is none in the layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not in the text or at its end.</exception>
    public TextPosition GetPositionRightOf(TextPosition position) => Step(position, toRight: true);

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
    public int GetSelection(TextRange range, Span<RectF64> destination)
    {
        ThrowIfOutside(range.Start, nameof(range));
        ThrowIfOutside(range.End, nameof(range));
        if (range.Start == range.End)
        {
            return 0;
        }
        range = range.Normalize();
        var start = GetClusterStart(range.Start);
        var end = GetClusterStart(range.End) == range.End ? range.End : GetClusterEnd(range.End);

        var count = 0;
        var last = default(RectF64);
        for (var i = FindLine(start); i < LineArray.Length && LineArray[i].Range.Start < end; i++)
        {
            ref readonly var line = ref LineArray[i];
            var rounding = GetRounding(line);
            var isOpen = false; // Whether the last rectangle can grow.
            foreach (ref readonly var run in RunArray.AsSpan(line.FirstRun, line.RunCount))
            {
                var runStart = Math.Max(start, run.Range.Start);
                var runEnd = Math.Min(end, run.Range.End);
                if (runStart >= runEnd)
                {
                    isOpen = false;
                    continue;
                }

                var before = Sum(run.Range.Start, runStart);
                var width = Sum(runStart, runEnd);
                var left = run.IsRightToLeft ? run.Left + run.Width - before - width : run.Left + before;
                if (isOpen && Math.Abs(last.Right - left) <= rounding)
                {
                    last = new RectF64(last.Left, last.Top, left + width, last.Bottom);
                }
                else
                {
                    last = RectF64.FromSize(left, line.Top, width, line.Height);
                    count++;
                }
                if (count <= destination.Length)
                {
                    destination[count - 1] = last;
                }
                isOpen = true;
            }
        }
        return count;
    }

    /// <summary>Gets what a reader takes for one character: a letter with its accents, or an emoji of several parts.</summary>
    /// <param name="index">A place in the text.</param>
    /// <returns>The text of the character. It is empty at the end of the text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not in the text or at its end.</exception>
    public TextRange GetCharacter(int index)
    {
        ThrowIfOutside(index, nameof(index));
        return index == Text.Length ? new TextRange(index, index) : new TextRange(GetClusterStart(index), GetClusterEnd(index));
    }

    /// <summary>Gets the word at a place, as a double click selects it.</summary>
    /// <param name="index">A place in the text.</param>
    /// <returns>The text of the word, or of what stands between two words. It is empty at the end of the text.</returns>
    /// <remarks>
    /// The rules are those of Unicode. In languages without spaces, such as Chinese, Japanese and Thai, a word is a single character or a run of letters, because
    /// finding the words needs a dictionary. <see cref="TextLayoutOptions.Segmenter"/> can have one.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not in the text or at its end.</exception>
    public TextRange GetWord(int index)
    {
        ThrowIfOutside(index, nameof(index));
        if (index == Text.Length)
        {
            return new TextRange(index, index);
        }
        if (HasWords)
        {
            return FindWord(_boundaries, index);
        }

        var paragraph = GetParagraph(index);
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(paragraph.Length);
        using var wordsBuffer = new PooledBuffer<TextBoundaries>(paragraph.Length + 1);
        var properties = propertiesBuffer.Span;
        var words = wordsBuffer.Span;
        words.Clear();
        UnicodeData.GetProperties(Text.AsSpan(paragraph.Start, paragraph.Length), properties);
        WordBreaker.Find(properties, words);
        var word = FindWord(words, index - paragraph.Start);
        return new TextRange(paragraph.Start + word.Start, paragraph.Start + word.End);

        static TextRange FindWord(ReadOnlySpan<TextBoundaries> words, int index)
        {
            var (start, end) = (index, index + 1);
            while ((words[start] & TextBoundaries.Word) == 0)
            {
                start--;
            }
            while ((words[end] & TextBoundaries.Word) == 0)
            {
                end++;
            }
            return new TextRange(start, end);
        }
    }

    /// <summary>Gets the paragraph of a character, with its line break. A word is never in two paragraphs.</summary>
    private TextRange GetParagraph(int index)
    {
        var start = index;
        while (start > 0 && (!IsNewLine(Text[start - 1]) || (Text[start - 1] == '\r' && Text[start] == '\n')))
        {
            start--;
        }
        var end = index;
        while (end < Text.Length && !IsNewLine(Text[end]))
        {
            end++;
        }
        return new TextRange(start, Math.Min(end + (Text.AsSpan(end).StartsWith("\r\n") ? 2 : 1), Text.Length));

        static bool IsNewLine(char character) => WordBreaker.IsNewLine(UnicodeData.GetProperties(character).WordBreak);
    }

    private void ThrowIfOutside(int index, string name)
    {
        if ((uint)index > (uint)Text.Length)
        {
            throw new ArgumentOutOfRangeException(name, index, $"The place must be from 0 to {Text.Length}.");
        }
    }

    /// <summary>Finds the next place on the screen.</summary>
    private TextPosition Step(TextPosition position, bool toRight)
    {
        ThrowIfOutside(position.Index, nameof(position));
        var (line, run, index) = Find(position);
        if (TryCross(line, ref run, ref index, toRight))
        {
            return GetPlaceAfterStep(line, run, index, toRight);
        }

        if (toRight != LineArray[line].IsRightToLeft)
        {
            return line + 1 < LineArray.Length ? GetSide(line + 1, isEnd: false) : position;
        }
        if (line == 0)
        {
            return position;
        }
        line--;
        var side = GetSide(line, isEnd: true);
        if (!EndsWhereNextLineStarts(line))
        {
            // At the end of a paragraph, what somebody writes comes last, whatever the direction of its last word is.
            var end = new TextPosition(LineArray[line].ShownEnd);
            return IsSamePlace(end, side) ? end : side;
        }
        // The caret was at this place of the text already, so it goes over the last character too.
        (_, run, index) = Find(side);
        return TryCross(line, ref run, ref index, toRight) ? GetPlaceAfterStep(line, run, index, toRight) : GetSide(line, isEnd: false);
    }

    /// <summary>Goes over one character of a line, and over all without a width before it.</summary>
    /// <param name="line">The line.</param>
    /// <param name="run">The run with the place, or -1 if the line has none. It changes if there is such a character.</param>
    /// <param name="index">The place in the text of the run. It changes if there is such a character.</param>
    /// <param name="toRight">Whether to go to the right.</param>
    private bool TryCross(int line, ref int run, ref int index, bool toRight)
    {
        if (run < 0)
        {
            return false;
        }

        var last = toRight ? LineArray[line].FirstRun + LineArray[line].RunCount - 1 : LineArray[line].FirstRun;
        var (nextRun, place) = (run, index);
        while (true)
        {
            var range = RunArray[nextRun].Range;
            var isForward = toRight != RunArray[nextRun].IsRightToLeft;
            if (place == (isForward ? range.End : range.Start))
            {
                if (nextRun == last)
                {
                    return false;
                }
                nextRun += toRight ? 1 : -1;
                range = RunArray[nextRun].Range;
                place = toRight == RunArray[nextRun].IsRightToLeft ? range.End : range.Start;
                continue;
            }

            var start = isForward ? place : Math.Max(GetClusterStart(place - 1), range.Start);
            var end = isForward ? Math.Min(GetClusterEnd(place), range.End) : place;
            place = isForward ? end : start;
            if (Sum(start, end) != 0)
            {
                (run, index) = (nextRun, place);
                return true;
            }
        }
    }

    /// <summary>Gets the place beside the character that a step went over, or the one at the side of the line if it was the last character.</summary>
    private TextPosition GetPlaceAfterStep(int line, int run, int index, bool toRight)
    {
        var position = new TextPosition(index) { IsAfterPrevious = toRight != RunArray[run].IsRightToLeft };
        if (TryCross(line, ref run, ref index, toRight))
        {
            return Normalize(position);
        }
        var isEnd = toRight != LineArray[line].IsRightToLeft;
        return isEnd && EndsWhereNextLineStarts(line) ? GetSide(line + 1, isEnd: false) : GetSide(line, isEnd);
    }

    /// <summary>Gets the place at one side of a line, beside the character that is there.</summary>
    private TextPosition GetSide(int line, bool isEnd)
    {
        var (run, index) = FindSide(LineArray[line], isEnd);
        return run < 0 ? new TextPosition(index) : Normalize(new TextPosition(index) { IsAfterPrevious = index == RunArray[run].Range.End });
    }

    /// <summary>Tests whether a line wraps so that its end and the start of the next line are the same place in the text.</summary>
    private bool EndsWhereNextLineStarts(int line)
    {
        if (line + 1 == LineArray.Length)
        {
            return false;
        }
        var start = new TextPosition(LineArray[line + 1].Range.Start);
        return IsSamePlace(GetSide(line, isEnd: true), start with { IsAfterPrevious = true }) && IsSamePlace(GetSide(line + 1, isEnd: false), start);
    }

    /// <summary>Finds the line and the horizontal place of a caret.</summary>
    private (int Line, double X) Locate(TextPosition position)
    {
        var (lineIndex, runIndex, index) = Find(position);
        if (runIndex < 0)
        {
            ref readonly var line = ref LineArray[lineIndex];
            return (lineIndex, line.IsRightToLeft ? line.Left + line.Width : line.Left);
        }
        ref readonly var run = ref RunArray[runIndex];
        var offset = Sum(run.Range.Start, index);
        return (lineIndex, run.IsRightToLeft ? run.Left + run.Width - offset : run.Left + offset);
    }

    /// <summary>Finds the line of a caret, the run that it stands at, and its place in the text of this run.</summary>
    /// <returns>The run is -1 if the line is empty, or shows nothing but an ellipsis.</returns>
    private (int Line, int Run, int Index) Find(TextPosition position)
    {
        var index = GetClusterStart(position.Index);
        var isAfterPrevious = position.IsAfterPrevious && index > 0 && !IsLineBreak(Text[index - 1]);
        var lineIndex = FindLine(isAfterPrevious ? index - 1 : index);
        ref readonly var line = ref LineArray[lineIndex];
        if (index > line.ShownEnd || (index == line.ShownEnd && !isAfterPrevious))
        {
            if (!HasAddedRun(RunArray.AsSpan(line.FirstRun, line.RunCount)))
            {
                // The end of the line is where its paragraph ends.
                var (run, side) = FindSide(line, isEnd: true);
                return (lineIndex, run, side);
            }
            (index, isAfterPrevious) = (line.ShownEnd, true); // Hidden text is before the ellipsis or the hyphen.
        }

        var unit = isAfterPrevious ? index - 1 : index;
        for (var i = line.FirstRun; i < line.FirstRun + line.RunCount; i++)
        {
            if (unit >= RunArray[i].Range.Start && unit < RunArray[i].Range.End)
            {
                return (lineIndex, i, index);
            }
        }
        return (lineIndex, -1, line.Range.Start);
    }

    /// <summary>Finds the run at one side of a line, and the place in its text that is at this side.</summary>
    /// <returns>The run is -1 if the line is empty, or shows nothing but an ellipsis.</returns>
    private (int Run, int Index) FindSide(in TextLine line, bool isEnd)
    {
        var isRight = isEnd != line.IsRightToLeft;
        for (var i = 0; i < line.RunCount; i++)
        {
            var run = line.FirstRun + (isRight ? line.RunCount - 1 - i : i);
            if (!RunArray[run].IsAdded)
            {
                return (run, isRight == RunArray[run].IsRightToLeft ? RunArray[run].Range.Start : RunArray[run].Range.End);
            }
        }
        return (-1, line.Range.Start);
    }

    private static bool HasAddedRun(ReadOnlySpan<TextRun> runs)
    {
        foreach (ref readonly var run in runs)
        {
            if (run.IsAdded)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Chooses the character after the place when both sides are the same place, so that equal places are equal values.</summary>
    private TextPosition Normalize(TextPosition position)
    {
        var other = new TextPosition(position.Index);
        return IsSamePlace(position, other) ? other : position;
    }

    /// <summary>Tests whether a caret stands at the same place on the screen for two places in the text.</summary>
    private bool IsSamePlace(TextPosition position, TextPosition other)
    {
        var (line, x) = Locate(position);
        var (otherLine, otherX) = Locate(other);
        return line == otherLine && Math.Abs(x - otherX) <= GetRounding(LineArray[line]);
    }

    /// <summary>
    /// Gets how much two sums for the same place in a line can differ. Each character can add a rounding step. A fixed part of the distance from
    /// the origin would be too much: far away, a whole word fits in it.
    /// </summary>
    private double GetRounding(in TextLine line)
    {
        var runs = RunArray.AsSpan(line.FirstRun, line.RunCount);
        if (runs.IsEmpty)
        {
            return 0;
        }
        var largest = Math.Max(Math.Abs(runs[0].Left), Math.Abs(runs[^1].Left + runs[^1].Width));
        return (line.Range.Length + 1) * (Math.BitIncrement(largest) - largest);
    }

    /// <summary>Finds the last line that starts before a unit of the text, or with it.</summary>
    private int FindLine(int index)
    {
        var low = 0;
        var high = LineArray.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >>> 1;
            if (LineArray[middle].Range.Start <= index)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }
        return low;
    }

    private int FindLineAt(double y)
    {
        var low = 0;
        var high = LineArray.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >>> 1;
            if (LineArray[middle].Top <= y)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }
        return low;
    }

    private int GetClusterStart(int index)
    {
        while (index > 0 && (_boundaries[index] & TextBoundaries.Character) == 0)
        {
            index--;
        }
        return index;
    }

    private int GetClusterEnd(int index)
    {
        do
        {
            index++;
        }
        while (index < Text.Length && (_boundaries[index] & TextBoundaries.Character) == 0);
        return index;
    }

    private double Sum(int start, int end)
    {
        var sum = 0.0;
        foreach (var advance in _advances.AsSpan(start, end - start))
        {
            sum += advance;
        }
        return sum;
    }

    private static bool IsLineBreak(char character) => character is >= '\n' and <= '\r' or >= '\u001C' and <= '\u001E' or '\u0085' or '\u2028' or '\u2029';
}
