// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>Cuts an analyzed text into lines and gives each glyph its place. It keeps its buffers for the next text.</summary>
/// <remarks>
/// A line gets as much text as fits. The widths of the whole items say where it ends, about. When glyphs depend on each other at that place,
/// both sides are shaped again, which can change the width: then the end moves, and the line is measured again.
/// <para>
/// With letter spacing, the width depends on the characters that stand at the sides, which only the order of the pieces says. So
/// <see cref="MeasureLine"/> cuts the line into its pieces already.
/// </para>
/// </remarks>
internal sealed class LineComposer(ContentAnalysis analysis)
{
    private const char SoftHyphen = '\u00AD';

    /// <summary>
    /// How often the end of a line moves by a single step. After that, the steps double, so that no text and no font makes a line take long.
    /// </summary>
    private const int SingleSteps = 8;

    private TextLayoutOptions _options = TextLayoutOptions.Default;
    private double _tabWidth;
    private TextParagraph _paragraph;

    // The line that was measured last: the space of each unit, the end without spaces, and the width with what is added.
    private double[] _advances = [];
    private int _measuredEnd;
    private int _contentEnd;
    private double _width;
    private bool _hasAdded; // Whether the line ends with _added

    private byte[] _levels = [];
    private UnsafeList<Piece> _pieces = new();
    private UnsafeList<byte> _pieceLevels = new();
    private int[] _order = [];

    // Only for a text with letter spacing: the one of each piece, and the one on the left and right side of what is added.
    private UnsafeList<PieceSpacing> _spacings = new();
    private (double Left, double Right) _addedSpacing;

    // What the layout gets.
    private UnsafeList<TextLine> _lines = new();
    private UnsafeList<LayoutRun> _runs = new();
    private UnsafeList<uint> _glyphIds = new();
    private UnsafeList<PointF64> _glyphPlaces = new();
    private UnsafeList<TextRange> _glyphClusters = new(); // Only if the options ask for them.
    private UnsafeList<InlineBox> _boxes = new();
    private UnsafeList<TextDecorationLine> _decorations = new();

    // The space of each unit, for a layout that is filled again. It gets everything in one step at the end.
    private double[] _layoutAdvances = [];

    // The hyphen or the ellipsis that was used last, because lines often need the same one again.
    private AddedText _added;

    // The lines so far, also when they are only measured.
    private int _lineCount;
    private double _widest;
    private double _bottom;

    /// <summary>A text at the end of a line that is not in the text of the user. It is a struct because a line can try several styles.</summary>
    private readonly record struct AddedText(string Text, ResolvedStyle Style, bool IsRightToLeft, ShapedText Shaped, double Width);

    /// <summary>A part of a line before it is in its visual order.</summary>
    private struct Piece
    {
        public int Start;
        public int End;
        public TextItemKind Kind;
        public byte Level;
        public ResolvedStyle Style;

        /// <summary>The glyphs of the item, or of its part in the line. The piece is inside of them.</summary>
        public ShapedText Shaped;
    }

    /// <summary>The letter spacing of a <see cref="Piece"/>. It is not in there, because most texts have none.</summary>
    private struct PieceSpacing
    {
        /// <summary>The half of the space that is on each side of a character.</summary>
        public double Half;

        /// <summary>The end of the first character if there is no space before it, or 0.</summary>
        public int UnspacedEnd;
    }

    private bool KeepsWords => _options.Wrapping == TextWrapping.WrapWholeWords;

    private bool HasLetterSpacing => analysis.LargestLetterSpacing != 0;

    /// <summary>Makes the layout of the text.</summary>
    public TextLayout Compose(TextLayoutOptions options)
    {
        var advances = new double[analysis.Text.Length];
        var isTruncated = ComposeLines(options, advances);
        var text = analysis.Text.ToString();
        var runs = CreateRuns(text);
        return new TextLayout(text, analysis.Boundaries.ToArray(), advances)
        {
            Width = _widest,
            Height = _bottom,
            IsTruncated = isTruncated,
            HasWords = analysis.HasWords,
            LineArray = _lines.ToArray(),
            RunArray = runs,
            InlineBoxArray = _boxes.ToArray(),
            DecorationArray = _decorations.ToArray(),
        };
    }

    /// <summary>Fills a layout with what <see cref="Compose(TextLayoutOptions)"/> gives. If this throws, the layout still has its old text.</summary>
    public void Compose(TextLayoutOptions options, ReusableTextLayout layout)
    {
        var length = analysis.Text.Length;
        if (_layoutAdvances.Length < length)
        {
            _layoutAdvances = new double[Math.Max(length, 2 * _layoutAdvances.Length)];
        }
        _layoutAdvances.AsSpan(0, length).Clear();
        var isTruncated = ComposeLines(options, _layoutAdvances);
        layout.Set(new ReusableTextLayout.Content
        {
            Text = analysis.Text,
            Boundaries = analysis.Boundaries,
            Advances = _layoutAdvances.AsSpan(0, length),
            Lines = _lines.AsSpan(),
            Runs = _runs.AsSpan(),
            GlyphIds = _glyphIds.AsSpan(),
            GlyphPlaces = _glyphPlaces.AsSpan(),
            Boxes = _boxes.AsSpan(),
            Decorations = _decorations.AsSpan(),
            Size = new SizeF64(_widest, _bottom),
            IsTruncated = isTruncated,
            HasWords = analysis.HasWords,
        });
    }

    /// <summary>Makes the lines with all that is in them, at their places in the layout.</summary>
    /// <returns>Whether a part of the text is not shown.</returns>
    private bool ComposeLines(TextLayoutOptions options, double[] advances)
    {
        _lines.Clear();
        _runs.Clear();
        _glyphIds.Clear();
        _glyphPlaces.Clear();
        _glyphClusters.Clear();
        _boxes.Clear();
        _decorations.Clear();

        var isTruncated = AddLines(options, advances);
        Align();
        AddBoxesAndDecorations();
        PlaceGlyphs();
        return isTruncated;
    }

    /// <summary>Lets go of the glyphs of the last text, before the shaper uses their memory again.</summary>
    public void ForgetGlyphs()
    {
        _pieces.Clear();
        (_added, _hasAdded) = (default, false);
    }

    /// <summary>Gets the size of the layout that <see cref="Compose(TextLayoutOptions)"/> makes.</summary>
    public SizeF64 Measure(TextLayoutOptions options)
    {
        AddLines(options, null);
        return new SizeF64(_widest, _bottom);
    }

    /// <summary>Gives back the buffers of a long text.</summary>
    public void Trim()
    {
        _advances = [];
        _levels = [];
        _order = [];
        _pieces = new();
        _pieceLevels = new();
        _spacings = new();
        _lines = new();
        _runs = new();
        _glyphIds = new();
        _glyphPlaces = new();
        _glyphClusters = new();
        _boxes = new();
        _decorations = new();
        _layoutAdvances = [];
        (_added, _hasAdded) = (default, false);
    }

    /// <summary>Cuts the text into lines.</summary>
    /// <param name="options">The width of the lines and all that belongs to it.</param>
    /// <param name="advances">Receives the space of each unit of the text. If it is <see langword="null"/>, the lines are only measured.</param>
    /// <returns>Whether a part of the text is not shown.</returns>
    private bool AddLines(TextLayoutOptions options, double[]? advances)
    {
        _options = options;
        _tabWidth = options.TabWidth;
        (_lineCount, _widest, _bottom) = (0, 0, 0);
        var hardEnd = 0;
        var isTruncated = false;
        foreach (var paragraph in analysis.Paragraphs.AsSpan())
        {
            _paragraph = paragraph;
            var start = paragraph.Start;
            do
            {
                if (_lineCount == options.MaxLines)
                {
                    return true;
                }
                if (hardEnd <= start)
                {
                    hardEnd = FindHardEnd(start);
                }
                start = AddLine(start, hardEnd, advances, ref isTruncated);
            }
            while (start < paragraph.End);
        }
        return isTruncated;
    }

    /// <summary>Adds a line.</summary>
    /// <returns>The start of the next line.</returns>
    private int AddLine(int start, int hardEnd, double[]? advances, ref bool isTruncated)
    {
        var end = FitLine(start, hardEnd);
        var isLast = _lineCount + 1 == _options.MaxLines && end < analysis.Text.Length;
        var shownEnd = end;
        var hasEllipsis = !string.IsNullOrEmpty(_options.Ellipsis) && (isLast || _width > _options.MaxWidth);
        if (hasEllipsis)
        {
            shownEnd = FitEllipsis(start, isLast ? hardEnd : end);
        }
        isTruncated |= hasEllipsis || isLast;

        Debug.Assert(_measuredEnd == shownEnd);
        if (!HasLetterSpacing)
        {
            AddPieces(start, shownEnd);
        }
        if (_options.Alignment == TextAlignment.Justify && end != hardEnd && !hasEllipsis)
        {
            Justify(start);
        }
        var (ascent, height) = GetExtents(start);
        if (advances is not null)
        {
            // The text after the last line belongs to it, so that each place in the text has a line.
            BuildLine(start, shownEnd, isLast ? analysis.Text.Length : end, hasEllipsis, ascent, height);
            _advances.AsSpan(0, shownEnd - start).CopyTo(advances.AsSpan(start));
        }

        _lineCount++;
        _widest = Math.Max(_widest, _width);
        _bottom += height;
        return end;
    }

    /// <summary>Finds the next place where a line must end.</summary>
    private int FindHardEnd(int start)
    {
        var boundaries = analysis.Boundaries;
        var end = Math.Min(start + 1, boundaries.Length - 1);
        while (end < boundaries.Length - 1 && (boundaries[end] & TextBoundaries.MandatoryLine) == 0)
        {
            end++;
        }
        return end;
    }

    /// <summary>Finds the end of a line, and measures it.</summary>
    private int FitLine(int start, int hardEnd)
    {
        var maximum = _options.MaxWidth;
        if (_options.Wrapping == TextWrapping.NoWrap || double.IsPositiveInfinity(maximum))
        {
            MeasureLine(start, hardEnd, hardEnd);
            return hardEnd;
        }

        var end = FindEnd(start, hardEnd, AddRoom(maximum), out var isInWord);
        MeasureLine(start, end, hardEnd);
        return _width <= maximum ? MoveEndForward(start, end, hardEnd, isInWord) : MoveEndBack(start, end, hardEnd, isInWord);
    }

    /// <summary>
    /// Makes a width larger by the letter spacing that a line can lose at its sides, and a little more because of rounding. So the end that is
    /// found with it is the right one or a later one.
    /// </summary>
    private double AddRoom(double width) => HasLetterSpacing ? (width + analysis.LargestLetterSpacing) * (1 + 1e-9) : width;

    /// <summary>Gets the width of a tab, or a little less with letter spacing, for the same reason.</summary>
    private double GetLeastTabAdvance(int index, int lineStart, double x)
    {
        var room = index > lineStart && analysis.Text[index - 1] != '\t' ? analysis.LargestLetterSpacing : 0;
        return GetTabAdvance(x - room) - room;
    }

    /// <summary>Finds the end of a line with the widths of the whole items.</summary>
    /// <param name="start">The start of the line.</param>
    /// <param name="hardEnd">Where it ends at the latest.</param>
    /// <param name="maximum">The width that it can have.</param>
    /// <param name="isInWord">Whether not even one word fits, so that the line ends between two characters.</param>
    private int FindEnd(int start, int hardEnd, double maximum, out bool isInWord)
    {
        var boundaries = analysis.Boundaries;
        var advances = analysis.Advances;
        var properties = analysis.Properties;
        var text = analysis.Text;
        var (lastLine, lastCluster) = (-1, -1);
        var (x, contentX) = (0.0, 0.0);
        isInWord = false;
        for (var i = start; i < hardEnd;)
        {
            x += text[i] == '\t' ? GetLeastTabAdvance(i, start, x) : advances[i];
            if (!properties[i].CanHang)
            {
                contentX = x;
            }

            i++;
            if ((boundaries[i] & TextBoundaries.Character) == 0)
            {
                continue;
            }
            var fits = contentX <= maximum;
            if ((boundaries[i] & TextBoundaries.Line) != 0)
            {
                if (fits || (KeepsWords && lastLine < 0))
                {
                    lastLine = i;
                }
            }
            else if (fits)
            {
                lastCluster = i;
            }
            if (!fits && (lastLine >= 0 || !KeepsWords))
            {
                break;
            }
        }
        if (lastLine >= 0 || start == hardEnd)
        {
            return Math.Max(lastLine, start);
        }
        isInWord = true;
        if (lastCluster >= 0)
        {
            return lastCluster;
        }

        return FirstCharacterEnd(start, hardEnd);
    }

    private int FirstCharacterEnd(int start, int hardEnd)
    {
        // Not even one character fits. The spaces and the line break after it still hang over the end of its line.
        var end = FindNext(start, hardEnd, TextBoundaries.Character);
        while (end < hardEnd && FindNext(end, hardEnd, TextBoundaries.Character) is var next && FindContentEnd(end, next) == end)
        {
            end = next;
        }
        return end;
    }

    /// <summary>Looks whether more fits than the widths of the whole items said.</summary>
    private int MoveEndForward(int start, int end, int hardEnd, bool isInWord)
    {
        var kind = isInWord ? TextBoundaries.Character : TextBoundaries.Line;
        for (var i = 0; i < SingleSteps && end < hardEnd; i++)
        {
            var next = FindNext(end, hardEnd, kind);
            if (CanCutAt(start) && CanCutAt(next))
            {
                break; // The widths are exact.
            }

            MeasureLine(start, next, hardEnd);
            if (_width > _options.MaxWidth)
            {
                MeasureLine(start, end, hardEnd);
                break;
            }
            end = next;
        }
        return end;
    }

    /// <summary>Looks for an earlier end, because the line is too wide.</summary>
    private int MoveEndBack(int start, int firstEnd, int hardEnd, bool isInWord)
    {
        var end = firstEnd;
        for (var i = 0; ; i++)
        {
            var previous = end;
            for (var steps = i < SingleSteps ? 1L : 1L << (i - SingleSteps); steps > 0 && previous > start; steps--)
            {
                previous = FindPrevious(previous, start, isInWord ? TextBoundaries.Character : TextBoundaries.Line);
            }
            if (previous == start)
            {
                if (isInWord || KeepsWords)
                {
                    // A ligature can have room for several characters whose separate glyphs do not fit.
                    end = KeepsWords ? FindNext(start, firstEnd, TextBoundaries.Line) : FirstCharacterEnd(start, firstEnd);
                    MeasureLine(start, end, hardEnd);
                    return end;
                }
                isInWord = true;
                i = -1;
                continue;
            }

            end = previous;
            MeasureLine(start, end, hardEnd);
            if (_width <= _options.MaxWidth)
            {
                return end;
            }
        }
    }

    /// <summary>Finds the end of the text that fits before an ellipsis, and measures the line with it.</summary>
    private int FitEllipsis(int start, int limit)
    {
        var maximum = _options.MaxWidth;
        var end = start;
        if (limit > start)
        {
            var styles = analysis.Content.Styles.AsSpan();
            var style = analysis.FindStyle(start);
            var limitWidth = AddRoom(maximum);
            var room = limitWidth - GetAdded(_options.Ellipsis!, start, _paragraph.Level).Width;
            var boundaries = analysis.Boundaries;
            var advances = analysis.Advances;
            var properties = analysis.Properties;
            var text = analysis.Text;
            var x = 0.0;
            for (var i = start; i < limit;)
            {
                x += text[i] == '\t' ? GetLeastTabAdvance(i, start, x) : advances[i];
                if (x > limitWidth && !properties[i].CanHang)
                {
                    break;
                }
                if ((boundaries[i] & TextBoundaries.Character) != 0 && style + 1 < styles.Length && styles[style + 1].Start <= i)
                {
                    // A smaller font can make room for more text, even if the first ellipsis did not fit.
                    style = analysis.FindStyle(i);
                    room = limitWidth - GetAdded(_options.Ellipsis!, i, _paragraph.Level).Width;
                }
                i++;
                if (x <= room && (boundaries[i] & TextBoundaries.Character) != 0)
                {
                    end = i;
                }
            }
        }

        for (var i = 0; ; i++)
        {
            end = FindContentEnd(start, end); // No space between the text and the ellipsis.
            MeasureWithEllipsis(end);
            if (_width <= maximum || end == start)
            {
                break;
            }
            for (var steps = i < SingleSteps ? 1L : 1L << (i - SingleSteps); steps > 0 && end > start; steps--)
            {
                end = FindPrevious(end, start, TextBoundaries.Character);
            }
        }

        // A cut inside a ligature may leave more room than its carets suggested.
        for (var i = 0; i < SingleSteps && end < limit; i++)
        {
            var next = FindNext(end, limit, TextBoundaries.Character);
            if ((CanCutAt(start) && CanCutAt(next)) || FindContentEnd(end, next) == end)
            {
                break;
            }
            MeasureWithEllipsis(next);
            if (_width > maximum)
            {
                MeasureWithEllipsis(end);
                break;
            }
            end = next;
        }
        return end;

        void MeasureWithEllipsis(int stop)
        {
            GetAdded(_options.Ellipsis!, FindPrevious(stop, start, TextBoundaries.Character), _paragraph.Level);
            MeasureLine(start, stop, stop, hasEllipsis: true);
        }
    }

    /// <summary>Measures a line as it will be: with new glyphs where it cuts a text, with tabs, and with an ellipsis or a hyphen.</summary>
    /// <param name="start">The start of the line.</param>
    /// <param name="end">The end of its text.</param>
    /// <param name="hardEnd">Where it ends at the latest.</param>
    /// <param name="hasEllipsis">Whether it ends with the ellipsis that <see cref="GetAdded"/> gave last.</param>
    private void MeasureLine(int start, int end, int hardEnd, bool hasEllipsis = false)
    {
        if (_advances.Length < end - start)
        {
            _advances = new double[Math.Max(end - start, 2 * _advances.Length)];
        }

        var advances = _advances.AsSpan(0, end - start);
        analysis.Advances[start..end].CopyTo(advances);
        var contentLength = FindContentEnd(start, end) - start;
        var text = analysis.Text[start..end];
        _hasAdded = hasEllipsis;
        if (!hasEllipsis && end < hardEnd && end > start && text[^1] == SoftHyphen)
        {
            GetAdded("\u2010", end - 1, analysis.Levels[end - 1]);
            _hasAdded = true;
        }
        _measuredEnd = end;
        _contentEnd = start + contentLength;
        var addedWidth = _hasAdded ? _added.Width : 0;
        if (HasLetterSpacing)
        {
            AddPieces(start, end);
            AddSpacings(start);
            addedWidth += _hasAdded ? _addedSpacing.Left + _addedSpacing.Right : 0;
        }
        else if (start < end)
        {
            var first = analysis.FindItem(start);
            var last = analysis.FindItem(end - 1);
            TryShapeCut(analysis.Items[first], start, end, out _);
            if (last != first)
            {
                TryShapeCut(analysis.Items[last], start, end, out _);
            }
        }

        var hasTabs = text.Contains('\t');
        var width = 0.0;
        var x = 0.0;
        for (var i = 0; i < advances.Length; i++)
        {
            if (hasTabs && text[i] == '\t')
            {
                advances[i] = GetTabAdvance(x);
            }
            x += advances[i];
            if (i + 1 == contentLength)
            {
                width = x;
            }
        }

        _width = width + addedWidth;
    }

    /// <summary>Gets the glyphs and the advances of the part of an item that is in a line, if they are other ones there.</summary>
    /// <returns><see langword="false"/> if those of the item are right.</returns>
    private bool TryShapeCut(in TextItem item, int lineStart, int lineEnd, out ShapedText cut)
    {
        var start = Math.Max(item.Start, lineStart);
        var end = Math.Min(item.End, lineEnd);
        if (item.CanCutAt(start) && item.CanCutAt(end))
        {
            cut = default;
            return false;
        }
        cut = analysis.Cut(item, new TextRange(start, end), _advances.AsSpan(start - lineStart, end - start));
        return true;
    }

    private bool CanCutAt(int index) => index == analysis.Text.Length || analysis.Items[analysis.FindItem(index)].CanCutAt(index);

    /// <summary>Gets a hyphen or an ellipsis in the style of a character.</summary>
    /// <returns>It is valid until the next call.</returns>
    private ref readonly AddedText GetAdded(string text, int index, byte level)
    {
        var style = analysis.Content.Styles[analysis.FindStyle(index)].Style;
        var isRightToLeft = (level & 1) != 0;
        if (_added.Text != text || _added.IsRightToLeft != isRightToLeft || !ReferenceEquals(_added.Style, style))
        {
            var shaped = analysis.ShapeOther(text, style, isRightToLeft);
            _added = new AddedText(text, style, isRightToLeft, shaped, shaped.Advance);
        }
        return ref _added;
    }

    private double GetTabAdvance(double x)
    {
        if (_tabWidth == 0)
        {
            var space = analysis.ShapeOther(" ", analysis.Content.Styles[0].Style, isRightToLeft: false);
            var width = 8 * space.Advance;
            _tabWidth = width > 0 ? width : 4 * space.Font.Size;
        }
        if (!double.IsFinite(x) || _tabWidth == 0)
        {
            return 0; // Without a width, the font has the size 0
        }

        // At a stop, x can be a little before it because of rounding. The tab goes to the next one then.
        var advance = (Math.Floor(x / _tabWidth) + 1) * _tabWidth - x;
        return advance > _tabWidth * 1e-9 ? Math.Min(advance, _tabWidth) : _tabWidth;
    }

    /// <summary>Finds the end of a line without the spaces at its end, and without the invisible characters between and beside them.</summary>
    private int FindContentEnd(int start, int end)
    {
        while (end > start)
        {
            var previous = FindPrevious(end, start, TextBoundaries.Character);
            foreach (var properties in analysis.Properties[previous..end])
            {
                if (!properties.CanHang)
                {
                    return end;
                }
            }
            end = previous;
        }
        return end;
    }

    private int FindNext(int index, int limit, TextBoundaries kind)
    {
        var boundaries = analysis.Boundaries;
        do
        {
            index++;
        }
        while (index < limit && (boundaries[index] & kind) == 0);
        return Math.Min(index, limit);
    }

    private int FindPrevious(int index, int limit, TextBoundaries kind)
    {
        var boundaries = analysis.Boundaries;
        do
        {
            index--;
        }
        while (index > limit && (boundaries[index] & kind) == 0);
        return Math.Max(index, limit);
    }

    /// <summary>Gives the measured line its runs and glyphs.</summary>
    private void BuildLine(int start, int end, int rangeEnd, bool hasEllipsis, double ascent, double height)
    {
        var firstRun = _runs.Count;
        var isRightToLeft = (_paragraph.Level & 1) != 0;
        var x = 0.0;
        if (isRightToLeft)
        {
            // The spaces at the end hang over the left side.
            for (var i = _contentEnd; i < end; i++)
            {
                x -= _advances[i - start];
            }
        }

        foreach (var index in GetVisualOrder())
        {
            x += AddRun(index, start, x);
            MergeLastRun(firstRun);
        }

        var shownEnd = end;
        while (shownEnd > start && ContentAnalysis.IsLineBreak(analysis.Properties[shownEnd - 1]))
        {
            shownEnd--;
        }
        _lines.Add(new TextLine
        {
            Range = new TextRange(start, rangeEnd),
            ContentEnd = _contentEnd,
            ShownEnd = shownEnd,
            Top = _bottom,
            Width = _width,
            Height = height,
            Baseline = _bottom + ascent,
            IsRightToLeft = isRightToLeft,
            HasEllipsis = hasEllipsis,
            FirstRun = firstRun,
            RunCount = _runs.Count - firstRun,
        });
    }

    /// <summary>Gets the indices of the pieces from left to right.</summary>
    private ReadOnlySpan<int> GetVisualOrder()
    {
        if (_order.Length < _pieces.Count)
        {
            _order = new int[Math.Max(_pieces.Count, 2 * _order.Length)];
        }
        var order = _order.AsSpan(0, _pieces.Count);
        BidiResolver.GetVisualOrder(_pieceLevels.AsSpan(), order);
        return order;
    }

    /// <summary>Cuts the line where the item, the style or the direction changes, and where the spaces at its end start.</summary>
    private void AddPieces(int start, int end)
    {
        _pieces.Clear();
        _pieceLevels.Clear();
        if (_levels.Length < end - start)
        {
            _levels = new byte[Math.Max(end - start, 2 * _levels.Length)];
        }
        var levels = _levels.AsSpan(0, end - start);
        analysis.Levels[start..end].CopyTo(levels);
        BidiResolver.ApplyLineRules(analysis.Properties[start..end], _paragraph.Level, levels);
        levels[(_contentEnd - start)..].Fill(_paragraph.Level); // Also with a mark such as U+200F there, which has a direction of its own.

        var boundaries = analysis.Boundaries;
        var styles = analysis.Content.Styles.AsSpan();
        var items = analysis.Items.AsSpan();
        for (var i = start < end ? analysis.FindItem(start) : items.Length; i < items.Length && items[i].Start < end; i++)
        {
            ref readonly var item = ref items[i];
            if (item.Kind == TextItemKind.LineBreak)
            {
                continue;
            }

            ref readonly var shaped = ref TryShapeCut(item, start, end, out var cut) ? ref cut : ref item.Shaped;
            var itemEnd = Math.Min(item.End, end);
            for (var place = Math.Max(item.Start, start); place < itemEnd;)
            {
                var style = analysis.FindStyle(place);
                var next = itemEnd;
                if (style + 1 < styles.Length && styles[style + 1].Start < next)
                {
                    next = styles[style + 1].Start;
                }
                if (place < _contentEnd)
                {
                    next = Math.Min(next, _contentEnd);
                }

                var level = levels[place - start];
                var otherLevel = levels[(place - start)..(next - start)].IndexOfAnyExcept(level);
                next = otherLevel < 0 ? next : place + otherLevel;
                while (next < itemEnd && (boundaries[next] & TextBoundaries.Character) == 0)
                {
                    next++; // A character has the style and the direction of its first unit.
                }
                var pieceStyle = styles[style].Style;
                _pieces.AddByRef(new Piece
                {
                    Start = place, End = next, Kind = item.Kind, Level = level, Style = pieceStyle, Shaped = shaped.WithMeasuresOf(pieceStyle.ShapingFont),
                });
                _pieceLevels.Add(level);
                place = next;
            }
        }

        if (_hasAdded)
        {
            // A hyphen belongs to its word, an ellipsis to the paragraph.
            ref readonly var added = ref _added;
            var level = added.Text == _options.Ellipsis || end == start ? _paragraph.Level : analysis.Levels[end - 1];
            _pieces.AddByRef(new Piece { Start = end, End = end, Kind = TextItemKind.Text, Level = level, Style = added.Style, Shaped = added.Shaped });
            _pieceLevels.Add(level);
        }
    }

    /// <summary>
    /// Gets the letter spacing of the pieces, and takes away the half of it at both sides of the line. A tab is such a side too, because the text
    /// after it starts at its stop.
    /// </summary>
    private void AddSpacings(int lineStart)
    {
        _spacings.Clear();
        var half = 0.0;
        foreach (ref readonly var piece in _pieces.AsSpan())
        {
            // What is added counts as one character more, with the space of the one before it.
            if (piece.Start < piece.End)
            {
                half = piece.Kind == TextItemKind.Text ? ContentAnalysis.GetLetterSpacing(analysis.Items[analysis.FindItem(piece.Start)].Script, piece.Style.Style) / 2 : 0;
            }
            _spacings.Add(new PieceSpacing { Half = half });
        }
        _addedSpacing = (half, half);

        var order = GetVisualOrder();
        ReadOnlySpan<bool> sides = [false, true];
        foreach (var isRight in sides)
        {
            var isAtSide = true;
            for (var i = 0; i < order.Length; i++)
            {
                var index = order[isRight ? order.Length - 1 - i : i];
                ref readonly var piece = ref _pieces[index];
                var isHanging = piece.Start >= _contentEnd && piece.Start < piece.End;
                isAtSide = piece.Kind == TextItemKind.Tab || isHanging || (isAtSide && !TrimSide(piece, ref _spacings[index], lineStart, isRight));
            }
        }
    }

    /// <summary>Takes away the letter spacing beside the first thing with a width, as seen from one side.</summary>
    /// <returns>Whether the piece has something with a width.</returns>
    private bool TrimSide(in Piece piece, ref PieceSpacing spacing, int lineStart, bool isRight)
    {
        if (piece.Kind != TextItemKind.Text)
        {
            return true;
        }
        if (piece.Start == piece.End)
        {
            (isRight ? ref _addedSpacing.Right : ref _addedSpacing.Left) = 0;
            return true;
        }

        var parts = piece.Shaped.Parts.Slice(piece.Start - piece.Shaped.Range.Start, piece.End - piece.Start);
        var isAfter = isRight == ((piece.Level & 1) == 0);
        var unit = isAfter ? parts.LastIndexOfAnyExcept(0) : parts.IndexOfAnyExcept(0);
        if (unit < 0)
        {
            return false;
        }

        var end = FindNext(piece.Start + unit, piece.End, TextBoundaries.Character);
        _advances[end - 1 - lineStart] -= spacing.Half;
        if (!isAfter)
        {
            spacing.UnspacedEnd = end;
        }
        return true;
    }

    /// <summary>Makes the spaces of the line wider, until it has the whole width.</summary>
    private void Justify(int start)
    {
        var rest = _options.MaxWidth - _width;
        if (!(rest > 0) || !double.IsFinite(rest))
        {
            return;
        }

        // A tab stays where it is, so only the text after the last one can move.
        var content = analysis.Text[start.._contentEnd];
        var first = content.LastIndexOf('\t') + 1;
        var count = 0;
        foreach (var character in content[first..])
        {
            count += character is ' ' or '\u00A0' ? 1 : 0;
        }
        if (count == 0)
        {
            return;
        }

        for (var i = first; i < content.Length; i++)
        {
            if (content[i] is ' ' or '\u00A0')
            {
                _advances[i] += rest / count;
            }
        }
        _width = _options.MaxWidth;
    }

    /// <summary>Adds a run with its glyphs.</summary>
    /// <returns>The width of the run.</returns>
    private double AddRun(int index, int lineStart, double x)
    {
        ref readonly var piece = ref _pieces[index];
        var glyphStart = _glyphIds.Count;
        var width = 0.0;
        if (piece.Start == piece.End)
        {
            var (left, right) = HasLetterSpacing ? _addedSpacing : (0, 0);
            width = left + AddGlyphsAsShaped(piece, left) + right;
        }
        else
        {
            foreach (var advance in _advances.AsSpan(piece.Start - lineStart, piece.End - piece.Start))
            {
                width += advance;
            }
            if (piece.Kind == TextItemKind.Text && piece.Start < _contentEnd)
            {
                AddGlyphs(piece, lineStart);
                if (HasLetterSpacing)
                {
                    AddSpaceBeforeGlyphs(piece, _spacings[index], glyphStart);
                }
            }
        }

        _runs.Add(new LayoutRun
        {
            Start = piece.Start,
            End = piece.End,
            Kind = piece.Kind,
            IsRightToLeft = (piece.Level & 1) != 0,
            X = x,
            Width = width,
            Style = piece.Style,
            Font = piece.Shaped.FontOrNull ?? piece.Style.Style.Font,
            GlyphStart = glyphStart,
            GlyphCount = _glyphIds.Count - glyphStart,
        });
        return width;
    }

    /// <summary>
    /// Puts the last run and the one before together when only the script is another one, such as for a space between words of two scripts.
    /// </summary>
    private void MergeLastRun(int firstRun)
    {
        if (_runs.Count - firstRun < 2)
        {
            return;
        }

        ref var run = ref _runs[_runs.Count - 2];
        ref readonly var last = ref _runs[_runs.Count - 1];
        if (run.GlyphCount == 0 || last.GlyphCount == 0 || run.IsAdded || last.IsAdded || !ReferenceEquals(run.Style, last.Style)
            || run.IsRightToLeft != last.IsRightToLeft || (run.IsRightToLeft ? last.End != run.Start : run.End != last.Start)
            || (!ReferenceEquals(run.Font, last.Font) && !run.Font.Equals(last.Font)))
        {
            return;
        }

        foreach (ref var place in _glyphPlaces.AsSpan().Slice(last.GlyphStart, last.GlyphCount))
        {
            place += new SizeF64(run.Width, 0);
        }
        (run.Start, run.End) = (Math.Min(run.Start, last.Start), Math.Max(run.End, last.End));
        run.Width += last.Width;
        run.GlyphCount += last.GlyphCount;
        _runs.RemoveAt(_runs.Count - 1);
    }

    /// <summary>Adds the glyphs of a piece, at places that count from its left side.</summary>
    private void AddGlyphs(in Piece piece, int lineStart)
    {
        ref readonly var shaped = ref piece.Shaped;
        var glyphs = shaped.GetGlyphSpan(new TextRange(piece.Start, piece.End));
        var ids = Extend(ref _glyphIds, glyphs.Length);
        var places = Extend(ref _glyphPlaces, glyphs.Length);
        shaped.Source!.CopyGlyphs(
            piece.Start - shaped.Origin, glyphs, shaped.Scale, default, _advances.AsSpan(piece.Start - lineStart, piece.End - piece.Start), ids, places);
        if (_options.IncludeTextInGlyphs)
        {
            shaped.Source.CopyClusters(glyphs, shaped.Origin, Extend(ref _glyphClusters, glyphs.Length));
        }
    }

    /// <summary>Moves the glyphs of a piece by the half of the letter spacing that is before a character.</summary>
    private void AddSpaceBeforeGlyphs(in Piece piece, in PieceSpacing spacing, int glyphStart)
    {
        ref readonly var shaped = ref piece.Shaped;
        var space = new SizeF64(shaped.IsRightToLeft ? -spacing.Half : spacing.Half, 0);
        var glyphs = shaped.GetGlyphSpan(new TextRange(piece.Start, piece.End));
        for (var i = 0; i < glyphs.Length; i++)
        {
            if (glyphs[i].Cluster + shaped.Origin >= spacing.UnspacedEnd)
            {
                _glyphPlaces[glyphStart + i] += space;
            }
        }
    }

    /// <summary>Adds the glyphs of a hyphen or an ellipsis.</summary>
    /// <returns>Their width.</returns>
    private double AddGlyphsAsShaped(in Piece piece, double left)
    {
        ref readonly var shaped = ref piece.Shaped;
        var glyphs = shaped.Glyphs;
        var ids = Extend(ref _glyphIds, glyphs.Length);
        var places = Extend(ref _glyphPlaces, glyphs.Length);
        var width = ShapedGlyphs.CopyGlyphs(glyphs, shaped.Scale, new PointF64(left, 0), ids, places);
        if (_options.IncludeTextInGlyphs)
        {
            Extend(ref _glyphClusters, glyphs.Length).Fill(new TextRange(piece.Start, piece.End)); // A part without a length
        }
        return width * shaped.Scale;
    }

    /// <summary>Makes a list longer, and gets the new items, which the caller sets.</summary>
    private static Span<T> Extend<T>(ref UnsafeList<T> list, int count) where T : unmanaged
    {
        var start = list.Count;
        var length = checked(start + count);
        list.UnsafeSetCount(capacity: length <= list.Capacity ? list.Capacity : (int)Math.Max(length, Math.Min(2L * list.Capacity, Array.MaxLength)), count: length);
        return list.AsSpan()[start..];
    }

    /// <summary>Gets the space of the line above and below its baseline.</summary>
    private (double Ascent, double Height) GetExtents(int start)
    {
        var (ascent, descent) = (0.0, 0.0);
        var hasHeight = _options.LineHeight > 0;
        if (_pieces.Count == 0)
        {
            Add(analysis.Content.Styles[analysis.FindStyle(start)].Style.LineMetrics);
        }
        foreach (ref readonly var piece in _pieces.AsSpan())
        {
            Add(piece.Style.LineMetrics);
            if (!hasHeight && piece.Shaped.FontOrNull is { } font && !ReferenceEquals(font, piece.Style.ShapingFont))
            {
                Add(font.LineMetrics);
            }
        }
        // Keep a given height exactly. The sum of the adjusted ascent and descent can lose it to rounding.
        var height = hasHeight ? _options.LineHeight : ascent + descent;
        if (hasHeight)
        {
            var rest = _options.LineHeight - ascent - descent;
            (ascent, descent) = (ascent + rest / 2, descent + rest / 2);
        }

        foreach (ref readonly var piece in _pieces.AsSpan())
        {
            if (piece.Kind == TextItemKind.Box)
            {
                var box = analysis.FindBox(piece.Start);
                if (box.Baseline > ascent || box.Size.Height - box.Baseline > descent)
                {
                    ascent = Math.Max(ascent, box.Baseline);
                    descent = Math.Max(descent, box.Size.Height - box.Baseline);
                    height = ascent + descent;
                }
            }
        }
        return (ascent, height);

        void Add((double Ascent, double Descent, double LineGap) metrics)
        {
            var gap = hasHeight ? 0 : metrics.LineGap / 2;
            ascent = Math.Max(ascent, metrics.Ascent + gap);
            descent = Math.Max(descent, metrics.Descent + gap);
        }
    }

    /// <summary>Moves the lines to their side.</summary>
    private void Align()
    {
        var room = double.IsPositiveInfinity(_options.MaxWidth) ? _widest : _options.MaxWidth;
        foreach (ref var line in _lines.AsSpan())
        {
            var rest = room - line.Width;
            var isRight = _options.Alignment switch
            {
                TextAlignment.Left => false,
                TextAlignment.Right => true,
                TextAlignment.End => !line.IsRightToLeft,
                _ => line.IsRightToLeft,
            };

            // A line that is too wide shows its start.
            var left = rest < 0 ? (line.IsRightToLeft ? rest : 0) : _options.Alignment == TextAlignment.Center ? rest / 2 : isRight ? rest : 0;
            line = line with { Left = left };
            foreach (ref var run in _runs.AsSpan().Slice(line.FirstRun, line.RunCount))
            {
                run.X += left;
            }
        }
    }

    /// <summary>Moves the glyphs from their places in the runs to those in the layout.</summary>
    private void PlaceGlyphs()
    {
        var runs = _runs.AsSpan();
        foreach (ref readonly var line in _lines.AsSpan())
        {
            foreach (ref readonly var run in runs.Slice(line.FirstRun, line.RunCount))
            {
                var origin = new PointF64(run.X, line.Baseline);
                foreach (ref var place in _glyphPlaces.AsSpan().Slice(run.GlyphStart, run.GlyphCount))
                {
                    place += origin - default(PointF64);
                }
            }
        }
    }

    /// <summary>Makes the runs that the layout gets.</summary>
    private TextRun[] CreateRuns(string text)
    {
        var runs = _runs.AsSpan();
        var result = new TextRun[runs.Length];
        var all = default(GlyphRun); // Of the runs from first to last, which have the same font.
        for (int i = 0, last = -1, start = 0; i < runs.Length; i++)
        {
            ref readonly var run = ref runs[i];
            if (run.GlyphCount > 0 && i > last)
            {
                start = run.GlyphStart;
                var end = start;
                for (var other = i; other < runs.Length; other++)
                {
                    if (runs[other].GlyphCount > 0)
                    {
                        if (runs[other].Font.Instance != run.Font.Instance || !runs[other].Font.Size.Equals(run.Font.Size))
                        {
                            break;
                        }
                        end = runs[other].GlyphStart + runs[other].GlyphCount;
                        last = other;
                    }
                }
                ReadOnlySpan<uint> glyphs = _glyphIds.AsSpan()[start..end];
                ReadOnlySpan<PointF64> places = _glyphPlaces.AsSpan()[start..end];
                all = _options.IncludeTextInGlyphs
                    ? new GlyphRun(run.Font.Instance, run.Font.Size, glyphs, places, [], text, _glyphClusters.AsSpan()[start..end])
                    : new GlyphRun(run.Font.Instance, run.Font.Size, glyphs, places);
            }

            result[i] = run.ToTextRun(run.GlyphCount > 0 ? all!.Slice(run.GlyphStart - start, run.GlyphCount) : null);
        }
        return result;
    }

    private void AddBoxesAndDecorations()
    {
        var runs = _runs.AsSpan();
        foreach (ref readonly var line in _lines.AsSpan())
        {
            // Runs beside each other with the same lines get one, also when some of them have another font.
            var first = line.FirstRun;
            for (var i = line.FirstRun; i < line.FirstRun + line.RunCount; i++)
            {
                ref readonly var run = ref runs[i];
                if (run.Kind == TextItemKind.Box)
                {
                    var box = analysis.FindBox(run.Start);
                    _boxes.Add(new InlineBox(run.Start, RectF64.FromSize(run.X, line.Baseline - box.Baseline, box.Size.Width, box.Size.Height)));
                }

                var isEnd = i + 1 == line.FirstRun + line.RunCount;
                if (isEnd || !ReferenceEquals(runs[i + 1].Style, run.Style) || IsHanging(runs[i + 1], line) != IsHanging(run, line))
                {
                    if (run.Style.Style.Decorations != TextDecorations.None && !IsHanging(run, line))
                    {
                        AddDecorations(run.Style, runs[first].X, run.X + run.Width, line.Baseline);
                    }
                    first = i + 1;
                }
            }
        }

        static bool IsHanging(in LayoutRun run, in TextLine line) => !run.IsAdded && run.Start >= line.ContentEnd;
    }

    private void AddDecorations(ResolvedStyle style, double left, double right, double baseline)
    {
        var metrics = style.Style.Font.Metrics;
        if ((style.Style.Decorations & TextDecorations.Underline) != 0)
        {
            Add(baseline + metrics.UnderlinePosition, metrics.UnderlineThickness);
        }
        if ((style.Style.Decorations & TextDecorations.Strikethrough) != 0)
        {
            Add(baseline - metrics.StrikethroughPosition, metrics.StrikethroughThickness);
        }

        void Add(double top, double thickness) => _decorations.Add(new TextDecorationLine(
            new RectF64(left, top, right, top + (thickness > 0 ? thickness : style.Style.Font.Size / 16)), style.Style.Color));
    }
}
