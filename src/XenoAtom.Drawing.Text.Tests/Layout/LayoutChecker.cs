using System.Globalization;
using XenoAtom.Drawing.Text.Layout;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Checks what holds for each layout, whatever its text and its options.</summary>
internal static class LayoutChecker
{
    private const double Tolerance = 1e-6;

    public static void Check(TextLayout layout, TextLayoutOptions options, string message)
    {
        var text = layout.Text;
        var properties = new CharacterProperties[text.Length];
        var boundaries = new TextBoundaries[text.Length + 1];
        UnicodeData.GetProperties(text, properties);
        ClusterBreaker.Find(properties, boundaries);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == TextContent.BoxCharacter && layout.InlineBoxes.ToArray().Any(box => box.Index == i))
            {
                boundaries[i] |= TextBoundaries.Character;
            }
        }
        LineBreaker.Find(properties, boundaries, breakBetweenClusters: true);
        for (var i = 0; i < text.Length; i++)
        {
            // They end a paragraph, though the rules for lines do not say so.
            if (text[i] is >= '\u001C' and <= '\u001E')
            {
                boundaries[i + 1] |= TextBoundaries.Line | TextBoundaries.MandatoryLine;
            }
        }

        var lines = layout.Lines.ToArray();
        Assert.IsNotEmpty(lines, message);
        Assert.IsLessThanOrEqualTo(options.MaxLines, lines.Length, message);
        Assert.AreEqual(0, lines[0].Range.Start, message);
        Assert.AreEqual(text.Length, lines[^1].Range.End, message);
        Assert.AreEqual(lines.Max(line => line.Width), layout.Width, message);
        var top = 0.0;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var where = $"{message}, line {i}";
            Assert.AreEqual(top, line.Top, Tolerance, where);
            Assert.IsGreaterThan(line.Top, line.Baseline, where);
            Assert.IsGreaterThan(0, line.Height, where);
            top += line.Height;
            if (i > 0)
            {
                Assert.AreEqual(lines[i - 1].Range.End, line.Range.Start, where);
            }

            CheckEnd(line, isLast: i == lines.Length - 1, options, boundaries, text, where);
            CheckRuns(layout, line, where);
            CheckClusters(layout, line, options, where);
            CheckPlace(layout, line, options, where);
        }
        Assert.AreEqual(top, layout.Height, Tolerance, message);
        CheckCarets(layout, boundaries, message);
        CheckSteps(layout, message);
    }

    /// <summary>A line ends where it may, and is not wider than it must be.</summary>
    private static void CheckEnd(TextLine line, bool isLast, TextLayoutOptions options, TextBoundaries[] boundaries, string text, string message)
    {
        Assert.IsTrue(line.Range.Start <= line.ContentEnd && line.ContentEnd <= line.ShownEnd && line.ShownEnd <= line.Range.End, message);
        if (line.Range.Length == 0)
        {
            Assert.IsTrue(isLast, message);
            return;
        }

        var end = isLast ? line.ShownEnd : line.Range.End;
        for (var i = line.Range.Start + 1; i < end; i++)
        {
            Assert.IsFalse((boundaries[i] & TextBoundaries.MandatoryLine) != 0 && i < line.ShownEnd, $"{message}: a line break at {i} is ignored.");
        }
        Assert.IsTrue((boundaries[line.Range.End] & TextBoundaries.Character) != 0, message);

        var isInWord = (boundaries[line.Range.End] & TextBoundaries.Line) == 0;
        if (isInWord)
        {
            Assert.AreEqual(TextWrapping.Wrap, options.Wrapping, message);
            Assert.IsTrue(isLast || !IsSpace(text, line.Range.End, boundaries), $"{message}: the next line starts with a space.");
            for (var i = line.Range.Start + 1; i < line.ContentEnd; i++)
            {
                Assert.IsTrue((boundaries[i] & (TextBoundaries.Line | TextBoundaries.Character)) != (TextBoundaries.Line | TextBoundaries.Character), $"{message}: a word is cut although the line could end at {i}.");
            }
        }
        if (line.Width > options.MaxWidth * (1 + 1e-12) && !line.HasEllipsis && options.Wrapping != TextWrapping.NoWrap)
        {
            // Only what cannot be cut is too wide.
            var kind = TextBoundaries.Character | (options.Wrapping == TextWrapping.Wrap ? TextBoundaries.None : TextBoundaries.Line);
            for (var i = line.Range.Start + 1; i < line.ContentEnd; i++)
            {
                Assert.IsTrue((boundaries[i] & kind) != kind, $"{message}: too wide, but it could end at {i}: {text[line.Range.Start..line.Range.End]}");
            }
        }
        if (!string.IsNullOrEmpty(options.Ellipsis))
        {
            Assert.IsTrue(line.HasEllipsis || line.Width <= options.MaxWidth * (1 + 1e-12), message);
        }
    }

    /// <summary>The runs stand beside each other and have all of the text that is shown.</summary>
    private static void CheckRuns(TextLayout layout, TextLine line, string message)
    {
        var runs = layout.RunArray.AsSpan(line.FirstRun, line.RunCount).ToArray();
        var place = line.Range.Start;
        foreach (var run in runs.Where(run => !run.IsAdded).OrderBy(run => run.Range.Start))
        {
            Assert.AreEqual(place, run.Range.Start, message);
            place = run.Range.End;
        }
        Assert.AreEqual(line.ShownEnd, place, message);
        Assert.IsLessThanOrEqualTo(1, runs.Count(run => run.IsAdded), message);

        for (var i = 1; i < runs.Length; i++)
        {
            Assert.AreEqual(runs[i - 1].Left + runs[i - 1].Width, runs[i].Left, Tolerance, message);
        }
        foreach (var run in runs)
        {
            if (run.Glyphs is null)
            {
                continue;
            }
            Assert.IsTrue(run.IsAdded || run.Range.Start < line.ContentEnd, message);
            Assert.AreEqual(run.Font.Size, run.Glyphs.Size, message);
            Assert.AreSame(run.Font.Instance, run.Glyphs.Source, message);
            foreach (var position in run.Glyphs.Positions)
            {
                // Marks can stand outside of the run, but not far.
                Assert.IsTrue(position.IsFinite, message);
                Assert.IsLessThan(8 * run.Font.Size, Math.Abs(position.Y - line.Baseline), message);
                Assert.IsTrue(position.X > run.Left - 8 * run.Font.Size && position.X < run.Left + run.Width + 8 * run.Font.Size, message);
            }
        }
    }

    /// <summary>The glyphs of a run have all of its text, in its direction.</summary>
    private static void CheckClusters(TextLayout layout, TextLine line, TextLayoutOptions options, string message)
    {
        var place = line.Range.Start;
        foreach (var run in layout.RunArray.AsSpan(line.FirstRun, line.RunCount).ToArray().Where(run => run.Glyphs is not null).OrderBy(run => run.Range.Start))
        {
            var glyphs = run.Glyphs!;
            var clusters = glyphs.Clusters.ToArray();
            if (!options.IncludeTextInGlyphs)
            {
                Assert.IsNull(glyphs.Text, message);
                Assert.IsEmpty(clusters, message);
                continue;
            }
            Assert.AreSame(layout.Text, glyphs.Text, message);
            Assert.HasCount(glyphs.Count, clusters, message);
            if (run.IsAdded)
            {
                Assert.IsTrue(clusters.All(cluster => cluster == run.Range), message);
                continue;
            }

            // They go in the direction of the run. Spaces at the end of a line have its direction, but their glyphs have the one of the text before.
            var parts = clusters.Where((cluster, i) => i == 0 || cluster != clusters[i - 1]).ToArray();
            var starts = parts.Where(part => !layout.Text.AsSpan(part.Start, part.Length).ToArray().All(IsInvisible)).Select(part => part.Start).ToArray();
            CollectionAssert.AreEqual(run.IsRightToLeft ? starts.OrderDescending().ToArray() : starts.Order().ToArray(), starts, message);

            // Each one ends where the next one of the text starts. A ligature can go on in the next run, which has another color.
            Array.Sort(parts, static (x, y) => x.Start.CompareTo(y.Start));
            Assert.AreEqual(Math.Max(place, run.Range.Start), parts[0].Start, message);
            foreach (var part in parts)
            {
                Assert.IsTrue(part.Length > 0 && (part == parts[0] || part.Start == place), message);
                place = part.End;
            }
            Assert.IsGreaterThanOrEqualTo(run.Range.End, place, message);
        }

        static bool IsInvisible(char character) => char.IsWhiteSpace(character) || char.GetUnicodeCategory(character) is UnicodeCategory.Format;
    }

    /// <summary>The line stands where the alignment wants it. Spaces at its end are outside.</summary>
    private static void CheckPlace(TextLayout layout, TextLine line, TextLayoutOptions options, string message)
    {
        var runs = layout.RunArray.AsSpan(line.FirstRun, line.RunCount).ToArray();
        var content = runs.Where(run => run.IsAdded || run.Range.Start < line.ContentEnd).ToArray();
        if (content.Length > 0)
        {
            Assert.AreEqual(line.Left, content.Min(run => run.Left), Tolerance, message);
            Assert.AreEqual(line.Left + line.Width, content.Max(run => run.Left + run.Width), Tolerance, message);
        }

        var room = double.IsInfinity(options.MaxWidth) ? layout.Width : options.MaxWidth;
        var rest = room - line.Width;
        if (rest < 0)
        {
            Assert.AreEqual(line.IsRightToLeft ? room : 0, line.IsRightToLeft ? line.Left + line.Width : line.Left, Tolerance, message);
            return;
        }
        var expected = options.Alignment switch
        {
            TextAlignment.Left => 0,
            TextAlignment.Right => rest,
            TextAlignment.Center => rest / 2,
            TextAlignment.End => line.IsRightToLeft ? 0 : rest,
            _ => line.IsRightToLeft ? rest : 0,
        };
        Assert.AreEqual(expected, line.Left, Tolerance, message);
    }

    /// <summary>A click on a caret gives a place where the same caret stands, and the parts of a selection are the whole.</summary>
    private static void CheckCarets(TextLayout layout, TextBoundaries[] boundaries, string message)
    {
        var lines = layout.Lines;
        for (var i = 0; i <= layout.Text.Length; i++)
        {
            foreach (var isAfter in new[] { false, true })
            {
                var position = new TextPosition(i) { IsAfterPrevious = isAfter };
                var caret = layout.GetCaret(position);
                var line = lines[layout.GetLineIndex(position)];
                Assert.AreEqual(line.Top, caret.Top, message);
                Assert.AreEqual(line.Height, caret.Height, Tolerance, message);
                Assert.AreEqual(0, caret.Width, message);

                var hit = layout.HitTest(new PointF64(caret.Left, caret.Top + line.Height / 2));
                Assert.AreEqual(caret.Left, layout.GetCaret(hit.Position).Left, 1e-5, $"{message}: caret {position}, hit {hit}");
                Assert.IsTrue((boundaries[hit.Position.Index] & TextBoundaries.Character) != 0 || layout.Text.Length == 0, message);
            }
        }

        var random = new Random(layout.Text.Length);
        for (var i = 0; i < 5; i++)
        {
            var (first, second) = (random.Next(layout.Text.Length + 1), random.Next(layout.Text.Length + 1));
            var place = layout.GetCharacter(Math.Min(first, second)).Start;
            var end = layout.GetCharacter(Math.Max(first, second)).Start;
            var middle = layout.GetCharacter(place + (end - place) / 2).Start;
            Assert.AreEqual(
                GetWidth(layout.GetSelection(new TextRange(place, end))),
                GetWidth(layout.GetSelection(new TextRange(place, middle))) + GetWidth(layout.GetSelection(new TextRange(end, middle))),
                1e-5,
                message);
        }
        var shown = layout.RunArray.Where(run => !run.IsAdded).Sum(run => run.Width);
        Assert.AreEqual(shown, GetWidth(layout.GetSelection(new TextRange(0, layout.Text.Length))), 1e-5, message);

        static double GetWidth(RectF64[] rectangles) => rectangles.Sum(rectangle => rectangle.Width);
    }

    /// <summary>A step to a side goes to the nearest caret that a line has there, and at the side of the line to the line before or after it.</summary>
    private static void CheckSteps(TextLayout layout, string message)
    {
        // All places where a caret can stand, from left to right, with the places in the text that are there.
        var lines = layout.Lines.ToArray();
        var places = lines.Select(_ => new List<(double X, List<int> Indices)>()).ToArray();
        var positions = Enumerable.Range(0, layout.Text.Length + 1).SelectMany(i => new[] { new TextPosition(i), new TextPosition(i) { IsAfterPrevious = true } })
            .Select(position => (Position: position, Line: layout.GetLineIndex(position), X: layout.GetCaret(position).Left)).ToArray();
        foreach (var (position, line, x) in positions.OrderBy(item => item.X))
        {
            if (places[line].Count == 0 || x - places[line][^1].X > Tolerance)
            {
                places[line].Add((x, []));
            }
            places[line][^1].Indices.Add(position.Index);
        }

        foreach (var (position, line, x) in positions)
        {
            var place = places[line].FindIndex(item => Math.Abs(item.X - x) <= Tolerance);
            foreach (var toRight in new[] { false, true })
            {
                var where = $"{message}: from {position} to the {(toRight ? "right" : "left")}";
                var next = toRight ? layout.GetPositionRightOf(position) : layout.GetPositionLeftOf(position);
                if (GetNext(line, place, toRight) is not var (nextLine, nextPlace))
                {
                    Assert.AreEqual(position, next, where);
                    continue;
                }
                Assert.AreEqual(nextLine, layout.GetLineIndex(next), where);
                Assert.AreEqual(places[nextLine][nextPlace].X, layout.GetCaret(next).Left, Tolerance, where);
                Assert.AreEqual(next.Index, layout.GetCharacter(next.Index).Start, where);
            }
        }

        (int Line, int Place)? GetNext(int line, int place, bool toRight)
        {
            var isForward = toRight != lines[line].IsRightToLeft;
            var next = place + (toRight ? 1 : -1);
            if (next >= 0 && next < places[line].Count)
            {
                return isForward && next == GetSide(line, isEnd: true) && Wraps(line) ? (line + 1, GetSide(line + 1, isEnd: false)) : (line, next);
            }
            if (isForward)
            {
                return line + 1 < lines.Length ? (line + 1, GetSide(line + 1, isEnd: false)) : null;
            }
            if (line == 0)
            {
                return null;
            }
            var end = GetSide(line - 1, isEnd: true);
            return (line - 1, Wraps(line - 1) && places[line - 1].Count > 1 ? end + (toRight ? 1 : -1) : end);
        }

        int GetSide(int line, bool isEnd) => isEnd != lines[line].IsRightToLeft ? places[line].Count - 1 : 0;

        // Whether the end of a line and the start of the next are the same place in the text.
        bool Wraps(int line) => line + 1 < lines.Length &&
            places[line][GetSide(line, isEnd: true)].Indices.Contains(lines[line + 1].Range.Start) &&
            places[line + 1][GetSide(line + 1, isEnd: false)].Indices.Contains(lines[line + 1].Range.Start);
    }

    /// <summary>Tests whether a character is a space or a line break, with nothing on it.</summary>
    private static bool IsSpace(string text, int index, TextBoundaries[] boundaries) =>
        text[index] is ' ' or '\t' or '\r' or '\n' or '\u000B' or '\u2028' or '\u2029' &&
        ((boundaries[index + 1] & TextBoundaries.Character) != 0 || text[index] == '\r');
}
