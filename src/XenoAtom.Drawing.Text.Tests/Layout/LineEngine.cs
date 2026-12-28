namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Makes the lines of one paragraph with public types only, as the engine of <c>site/docs/text-lines.md</c> does.</summary>
internal sealed class LineEngine
{
    private readonly FontCollection _collection;
    private readonly TextShaper _shaper;
    private readonly string _text;
    private readonly Font[] _fonts;
    private readonly string? _language;
    private readonly TextDirection _direction;
    private readonly byte[] _levels;
    private readonly TextBoundaries[] _places;
    private readonly double[] _advances;
    private readonly List<ShapedText> _pieces = [];

    /// <param name="collection">The fonts for what the font of a character does not have.</param>
    /// <param name="shaper">The shaper.</param>
    /// <param name="text">The paragraph, without line breaks.</param>
    /// <param name="fonts">The font of each unit.</param>
    /// <param name="direction">The direction of the paragraph.</param>
    /// <param name="language">The language of the text.</param>
    public LineEngine(FontCollection collection, TextShaper shaper, string text, Font[] fonts, TextDirection direction, string? language)
    {
        (_collection, _shaper, _text, _fonts, _language) = (collection, shaper, text, fonts, language);
        _direction = direction == TextDirection.Automatic ? TextAnalysis.GetDirection(text) : direction;
        _direction = _direction == TextDirection.Automatic ? TextDirection.LeftToRight : _direction;

        // What the text is
        _levels = new byte[text.Length];
        _places = new TextBoundaries[text.Length + 1];
        var scripts = new UnicodeScript[text.Length];
        TextAnalysis.GetLevels(text, _direction, _levels);
        TextAnalysis.GetScripts(text, scripts);
        TextAnalysis.GetBoundaries(text, TextBoundaries.Line, _places);

        // Pieces with one font, one direction and one script
        _advances = new double[text.Length];
        for (int start = 0, end; start < text.Length; start = end)
        {
            end = GetNextCharacter(start);
            var isEmoji = TextAnalysis.IsEmoji(text.AsSpan(start, end - start));
            while (end < text.Length && fonts[end] == fonts[start] && _levels[end] == _levels[start] && scripts[end] == scripts[start])
            {
                var next = GetNextCharacter(end);
                if (TextAnalysis.IsEmoji(text.AsSpan(end, next - end)) != isEmoji)
                {
                    break;
                }
                end = next;
            }
            var options = new ShapingOptions { Direction = TextAnalysis.GetDirection(_levels[start]), Script = scripts[start], Language = language };
            AddPiece(new TextRange(start, end), isEmoji, options);
        }
        foreach (var piece in _pieces)
        {
            piece.CopyAdvances(_advances.AsSpan(piece.Range.Start));
        }
    }

    /// <summary>A line, with its pieces from left to right.</summary>
    /// <param name="Range">The text. The next line starts where it ends.</param>
    /// <param name="ContentEnd">The end of the text without what needs no room at the end of the line.</param>
    /// <param name="Pieces">The pieces up to there.</param>
    public sealed record Line(TextRange Range, int ContentEnd, ShapedText[] Pieces)
    {
        public double Width => Pieces.Sum(static piece => piece.Advance);
    }

    public bool IsRightToLeft => _direction == TextDirection.RightToLeft;

    /// <summary>Makes the lines. A word that is wider than a line gets one of its own.</summary>
    public List<Line> CreateLines(double maximum)
    {
        var lines = new List<Line>();
        for (var start = 0; start < _text.Length; start = lines[^1].Range.End)
        {
            var end = FindEnd(start, _text.Length, maximum);
            var line = CreateLine(start, end);
            while (line.Width > maximum && FindEnd(start, end - 1, maximum) is var earlier && earlier > start)
            {
                end = earlier; // The glyphs at a cut can be wider than before.
                line = CreateLine(start, end);
            }
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>Gets how far a caret is from the left side of a line.</summary>
    /// <param name="line">The line.</param>
    /// <param name="index">The place in the text, from the start of the line to its end.</param>
    public double GetCaret(Line line, int index)
    {
        var x = 0.0;
        foreach (var piece in line.Pieces)
        {
            if (piece.Range.Contains(index))
            {
                return x + piece.GetOffset(index);
            }
            x += piece.Advance;
        }

        // At the end of the line, with the spaces that hang over it
        var spaces = 0.0;
        for (var i = line.ContentEnd; i < index; i++)
        {
            spaces += _advances[i];
        }
        return IsRightToLeft ? -spaces : x + spaces;
    }

    /// <summary>Gets what is selected of a line, from left to right.</summary>
    public static List<(double Left, double Right)> GetSelection(Line line, TextRange selection)
    {
        var parts = new List<(double Left, double Right)>();
        var x = 0.0;
        foreach (var piece in line.Pieces)
        {
            var (from, to) = (Math.Max(selection.Start, piece.Range.Start), Math.Min(selection.End, piece.Range.End));
            if (from < to)
            {
                var (a, b) = (x + piece.GetOffset(from), x + piece.GetOffset(to));
                parts.Add((Math.Min(a, b), Math.Max(a, b)));
            }
            x += piece.Advance;
        }
        return parts;
    }

    private void AddPiece(TextRange range, bool isEmoji, in ShapingOptions options)
    {
        var font = _fonts[range.Start];
        var start = range.Start;
        if (isEmoji && !font.Face.HasColorGlyphs)
        {
            // The font may have it without colors, but another one with them is better.
            for (int length; start < range.End; start += length)
            {
                var hasFont = _collection.TryGetFallback(_text.AsSpan(start, range.End - start), font.Size, font.Style, _language, out var other, out length);
                var part = new TextRange(start, start + length);
                if (hasFont && other!.Face.HasColorGlyphs)
                {
                    _pieces.Add(_shaper.Shape(_text, part, other, options));
                }
                else
                {
                    AddText(part, font, options);
                }
            }
            return;
        }
        AddText(range, font, options);
    }

    private void AddText(TextRange range, Font font, in ShapingOptions options)
    {
        var start = range.Start;
        var shaped = _shaper.Shape(_text, range, font, options);
        for (; shaped.TryFindMissing(start, out var missing); start = missing.End)
        {
            if (missing.Start > start)
            {
                _pieces.Add(_shaper.Cut(shaped, new TextRange(start, missing.Start)));
            }
            AddFallback(missing, font, options);
        }
        if (start < range.End)
        {
            _pieces.Add(_shaper.Cut(shaped, new TextRange(start, range.End)));
        }
    }

    private void AddFallback(TextRange range, Font font, in ShapingOptions options)
    {
        for (int start = range.Start, length; start < range.End; start += length)
        {
            _collection.TryGetFallback(_text.AsSpan(start, range.End - start), font.Size, font.Style, _language, out var other, out length);
            _pieces.Add(_shaper.Shape(_text, new TextRange(start, start + length), other ?? font, options));
        }
    }

    private int GetNextCharacter(int index)
    {
        do
        {
            index++;
        }
        while ((_places[index] & TextBoundaries.Character) == 0);
        return index;
    }

    /// <summary>
    /// Finds the last place up to <paramref name="last"/> where a line can end and its text fits. It is the first one if no text fits, and
    /// <paramref name="start"/> if there is none.
    /// </summary>
    private int FindEnd(int start, int last, double maximum)
    {
        var (x, width, end) = (0.0, 0.0, start);
        for (var i = start; i < last;)
        {
            x += _advances[i];
            width = CanHang(_text[i]) ? width : x;
            i++;
            if (width > maximum && end > start)
            {
                break;
            }
            if ((_places[i] & TextBoundaries.Line) != 0)
            {
                end = i;
            }
        }
        return end;
    }

    private Line CreateLine(int start, int end)
    {
        var contentEnd = GetContentEnd(start, end);
        var pieces = new List<ShapedText>();
        foreach (var piece in _pieces)
        {
            var part = new TextRange(Math.Max(start, piece.Range.Start), Math.Min(contentEnd, piece.Range.End));
            if (part.Start < part.End)
            {
                pieces.Add(_shaper.Cut(piece, part));
            }
        }
        var order = new int[pieces.Count];
        TextAnalysis.GetVisualOrder([.. pieces.Select(piece => _levels[piece.Range.Start])], order);
        return new Line(new TextRange(start, end), contentEnd, [.. order.Select(index => pieces[index])]);
    }

    private int GetContentEnd(int start, int end)
    {
        while (end > start)
        {
            // A letter with a joiner after it is one character, and not an end that hangs.
            var previous = end - 1;
            while (previous > start && (_places[previous] & TextBoundaries.Character) == 0)
            {
                previous--;
            }
            if (!_text[previous..end].All(CanHang))
            {
                break;
            }
            end = previous;
        }
        return end;
    }

    /// <summary>Tests for a space, a line break, or an invisible character.</summary>
    private static bool CanHang(char character) => char.IsWhiteSpace(character) && character is not ('\u00A0' or '\u2007' or '\u202F')
        || character is '\u061C' or (>= '\u200B' and <= '\u200F') or (>= '\u202A' and <= '\u202E') or (>= '\u2060' and <= '\u206F') or '\uFEFF' or '\u034F' or (>= '\uFE00' and <= '\uFE0F');
}
