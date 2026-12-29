// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>Answers what is where in a layout, for a <see cref="TextLayout"/> and a <see cref="ReusableTextLayout"/>. Their methods say what each one does.</summary>
/// <param name="text">The whole text.</param>
/// <param name="boundaries">What is at each place, one more than the text has units.</param>
/// <param name="advances">The space of each unit, 0 for what is not shown.</param>
/// <param name="lines">The lines. There is at least one.</param>
/// <param name="runs">The runs of all lines. Their glyphs do not matter here.</param>
/// <param name="hasWords">Whether the boundaries have the words of a segmenter.</param>
internal readonly ref struct LayoutQueries(
    ReadOnlySpan<char> text, ReadOnlySpan<TextBoundaries> boundaries, ReadOnlySpan<double> advances, ReadOnlySpan<TextLine> lines, ReadOnlySpan<TextRun> runs,
    bool hasWords)
{
    private readonly ReadOnlySpan<char> _text = text;
    private readonly ReadOnlySpan<TextBoundaries> _boundaries = boundaries;
    private readonly ReadOnlySpan<double> _advances = advances;
    private readonly ReadOnlySpan<TextLine> _lines = lines;
    private readonly ReadOnlySpan<TextRun> _runs = runs;
    private readonly bool _hasWords = hasWords;

    public TextHit HitTest(PointF64 point)
    {
        var lineIndex = FindLineAt(point.Y);
        ref readonly var line = ref _lines[lineIndex];
        var found = -1;
        for (var i = line.FirstRun; i < line.FirstRun + line.RunCount; i++)
        {
            if (!_runs[i].IsAdded)
            {
                found = i;
                if (point.X < _runs[i].Left + _runs[i].Width)
                {
                    break;
                }
            }
        }
        if (found < 0)
        {
            return new TextHit(new TextPosition(line.Range.Start), new TextRange(line.Range.Start, line.Range.Start), false);
        }

        ref readonly var run = ref _runs[found];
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

    public RectF64 GetCaret(TextPosition position, double width)
    {
        ThrowIfOutside(position.Index, nameof(position));
        if (!(width >= 0 && double.IsFinite(width)))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width must be finite and not negative.");
        }
        var (line, x) = Locate(position);
        return RectF64.FromSize(x, _lines[line].Top, width, _lines[line].Height);
    }

    public int GetLineIndex(TextPosition position)
    {
        ThrowIfOutside(position.Index, nameof(position));
        return Locate(position).Line;
    }

    public TextPosition GetPositionLeftOf(TextPosition position) => Step(position, toRight: false);

    public TextPosition GetPositionRightOf(TextPosition position) => Step(position, toRight: true);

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
        for (var i = FindLine(start); i < _lines.Length && _lines[i].Range.Start < end; i++)
        {
            ref readonly var line = ref _lines[i];
            var rounding = GetRounding(line);
            var isOpen = false; // Whether the last rectangle can grow.
            foreach (ref readonly var run in _runs.Slice(line.FirstRun, line.RunCount))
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

    public TextRange GetCharacter(int index)
    {
        ThrowIfOutside(index, nameof(index));
        return index == _text.Length ? new TextRange(index, index) : new TextRange(GetClusterStart(index), GetClusterEnd(index));
    }

    public TextRange GetWord(int index)
    {
        ThrowIfOutside(index, nameof(index));
        if (index == _text.Length)
        {
            return new TextRange(index, index);
        }
        if (_hasWords)
        {
            return FindWord(_boundaries, index);
        }

        var paragraph = GetParagraph(index);
        using var propertiesBuffer = new PooledBuffer<CharacterProperties>(paragraph.Length);
        using var wordsBuffer = new PooledBuffer<TextBoundaries>(paragraph.Length + 1);
        var properties = propertiesBuffer.Span;
        var words = wordsBuffer.Span;
        words.Clear();
        UnicodeData.GetProperties(_text.Slice(paragraph.Start, paragraph.Length), properties);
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
        while (start > 0 && (!IsNewLine(_text[start - 1]) || (_text[start - 1] == '\r' && _text[start] == '\n')))
        {
            start--;
        }
        var end = index;
        while (end < _text.Length && !IsNewLine(_text[end]))
        {
            end++;
        }
        return new TextRange(start, Math.Min(end + (_text[end..].StartsWith("\r\n") ? 2 : 1), _text.Length));

        static bool IsNewLine(char character) => WordBreaker.IsNewLine(UnicodeData.GetProperties(character).WordBreak);
    }

    private void ThrowIfOutside(int index, string name)
    {
        if ((uint)index > (uint)_text.Length)
        {
            throw new ArgumentOutOfRangeException(name, index, $"The place must be from 0 to {_text.Length}.");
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

        if (toRight != _lines[line].IsRightToLeft)
        {
            return line + 1 < _lines.Length ? GetSide(line + 1, isEnd: false) : position;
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
            var end = new TextPosition(_lines[line].ShownEnd);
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

        var last = toRight ? _lines[line].FirstRun + _lines[line].RunCount - 1 : _lines[line].FirstRun;
        var (nextRun, place) = (run, index);
        while (true)
        {
            var range = _runs[nextRun].Range;
            var isForward = toRight != _runs[nextRun].IsRightToLeft;
            if (place == (isForward ? range.End : range.Start))
            {
                if (nextRun == last)
                {
                    return false;
                }
                nextRun += toRight ? 1 : -1;
                range = _runs[nextRun].Range;
                place = toRight == _runs[nextRun].IsRightToLeft ? range.End : range.Start;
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
        var position = new TextPosition(index) { IsAfterPrevious = toRight != _runs[run].IsRightToLeft };
        if (TryCross(line, ref run, ref index, toRight))
        {
            return Normalize(position);
        }
        var isEnd = toRight != _lines[line].IsRightToLeft;
        return isEnd && EndsWhereNextLineStarts(line) ? GetSide(line + 1, isEnd: false) : GetSide(line, isEnd);
    }

    /// <summary>Gets the place at one side of a line, beside the character that is there.</summary>
    private TextPosition GetSide(int line, bool isEnd)
    {
        var (run, index) = FindSide(_lines[line], isEnd);
        return run < 0 ? new TextPosition(index) : Normalize(new TextPosition(index) { IsAfterPrevious = index == _runs[run].Range.End });
    }

    /// <summary>Tests whether a line wraps so that its end and the start of the next line are the same place in the text.</summary>
    private bool EndsWhereNextLineStarts(int line)
    {
        if (line + 1 == _lines.Length)
        {
            return false;
        }
        var start = new TextPosition(_lines[line + 1].Range.Start);
        return IsSamePlace(GetSide(line, isEnd: true), start with { IsAfterPrevious = true }) && IsSamePlace(GetSide(line + 1, isEnd: false), start);
    }

    /// <summary>Finds the line and the horizontal place of a caret.</summary>
    private (int Line, double X) Locate(TextPosition position)
    {
        var (lineIndex, runIndex, index) = Find(position);
        if (runIndex < 0)
        {
            ref readonly var line = ref _lines[lineIndex];
            return (lineIndex, line.IsRightToLeft ? line.Left + line.Width : line.Left);
        }
        ref readonly var run = ref _runs[runIndex];
        var offset = Sum(run.Range.Start, index);
        return (lineIndex, run.IsRightToLeft ? run.Left + run.Width - offset : run.Left + offset);
    }

    /// <summary>Finds the line of a caret, the run that it stands at, and its place in the text of this run.</summary>
    /// <returns>The run is -1 if the line is empty, or shows nothing but an ellipsis.</returns>
    private (int Line, int Run, int Index) Find(TextPosition position)
    {
        var index = GetClusterStart(position.Index);
        var isAfterPrevious = position.IsAfterPrevious && index > 0 && !IsLineBreak(_text[index - 1]);
        var lineIndex = FindLine(isAfterPrevious ? index - 1 : index);
        ref readonly var line = ref _lines[lineIndex];
        if (index > line.ShownEnd || (index == line.ShownEnd && !isAfterPrevious))
        {
            if (!HasAddedRun(_runs.Slice(line.FirstRun, line.RunCount)))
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
            if (unit >= _runs[i].Range.Start && unit < _runs[i].Range.End)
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
            if (!_runs[run].IsAdded)
            {
                return (run, isRight == _runs[run].IsRightToLeft ? _runs[run].Range.Start : _runs[run].Range.End);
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
        return line == otherLine && Math.Abs(x - otherX) <= GetRounding(_lines[line]);
    }

    /// <summary>
    /// Gets how much two sums for the same place in a line can differ. Each character can add a rounding step. A fixed part of the distance from
    /// the origin would be too much: far away, a whole word fits in it.
    /// </summary>
    private double GetRounding(in TextLine line)
    {
        var runs = _runs.Slice(line.FirstRun, line.RunCount);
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
        var high = _lines.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >>> 1;
            if (_lines[middle].Range.Start <= index)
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
        var high = _lines.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >>> 1;
            if (_lines[middle].Top <= y)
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
        while (index < _text.Length && (_boundaries[index] & TextBoundaries.Character) == 0);
        return index;
    }

    private double Sum(int start, int end)
    {
        var sum = 0.0;
        foreach (var advance in _advances[start..end])
        {
            sum += advance;
        }
        return sum;
    }

    private static bool IsLineBreak(char character) => character is >= '\n' and <= '\r' or >= '\u001C' and <= '\u001E' or '\u0085' or '\u2028' or '\u2029';
}
