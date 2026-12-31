// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Text;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Svg;

// SVG says where the text begins and which spaces count. The library shapes it, and gives the glyphs, their widths and their outlines.
internal sealed partial class SvgReader
{
    /// <summary>What a letter costs: it is shaped, and has an outline.</summary>
    private const int StepsOfLetter = 128;

    private static readonly string[] s_widths =
        ["ultra-condensed", "extra-condensed", "condensed", "semi-condensed", "normal", "semi-expanded", "expanded", "extra-expanded", "ultra-expanded"];

    private static readonly double[] s_widthPercents = [50, 62.5, 75, 87.5, 100, 112.5, 125, 150, 200];

    private TextLayoutBuilder? _textBuilder;

    /// <summary>Reads a text as one node for each piece with a style. The pieces of an element with an opacity or another effect are in a node of their own.</summary>
    private List<SvgNode> ReadText(SvgElement text, SvgStyle style, SizeF64 viewport, out RectF64? bounds)
    {
        bounds = null;
        var letters = new List<Letter>();
        ReadLetters(text, style, viewport, null, letters);
        if (letters is [.., { IsCollapsible: true }])
        {
            letters.RemoveAt(letters.Count - 1);
        }

        var pieces = new List<Piece>();
        var formats = new Dictionary<SvgStyle, TextFormat?>();
        var pen = new PointF64(0, 0);
        for (var start = 0; start < letters.Count;)
        {
            // A place starts a new part, which has an anchor of its own
            var end = start + 1;
            while (end < letters.Count && letters[end] is { X: null, Y: null })
            {
                end++;
            }
            pen = new(letters[start].X ?? pen.X, letters[start].Y ?? pen.Y);
            pen = AddPart(letters.GetRange(start, end - start), formats, pen, pieces, ref bounds);
            start = end;
        }

        var next = 0;
        return CreateNodes(pieces, null, viewport, bounds, ref next);
    }

    /// <summary>Creates the nodes of the pieces in a group, up to the first piece that is not in it. A group in it that is hidden has none, because a filter could fill it.</summary>
    private List<SvgNode> CreateNodes(List<Piece> pieces, Group? group, SizeF64 viewport, RectF64? bounds, ref int next)
    {
        using var level = _context.Enter();
        var nodes = new List<SvgNode>();
        while (next < pieces.Count)
        {
            var piece = pieces[next];
            Group? inner = null;
            for (var around = piece.Letter.Group; around != group; around = around.Outside)
            {
                _context.Spend(1);
                if (around is null)
                {
                    return nodes;
                }
                inner = around;
            }
            if (inner is null)
            {
                nodes.Add(new() { Style = piece.Style, Viewport = viewport, Path = piece.Path, Glyphs = piece.Glyphs, GlyphTransform = piece.GlyphTransform, TextBounds = bounds });
                next++;
            }
            else if (CreateNodes(pieces, inner, viewport, bounds, ref next) is var children && children.Exists(static child => !child.IsPiece || SvgPainter.IsVisible(child.Style!)))
            {
                nodes.Add(new() { Style = inner.Style, Viewport = viewport, TextBounds = bounds, Children = children });
            }
        }
        return nodes;
    }

    /// <summary>Adds a part of a text whose letters follow each other, and returns where it would end without its anchor. The next part starts there.</summary>
    private PointF64 AddPart(List<Letter> letters, Dictionary<SvgStyle, TextFormat?> formats, PointF64 pen, List<Piece> pieces, ref RectF64? bounds)
    {
        // A piece has one style, and can be moved and turned
        _textBuilder ??= new(_context.Options.Fonts);
        _textBuilder.Clear();
        var text = new StringBuilder();
        var letterOf = new List<int>(); // For each char
        var count = 0;
        for (var start = 0; start < letters.Count;)
        {
            var (first, end) = (letters[start], start);
            text.Clear();
            do
            {
                text.Append(letters[end].Value.ToString());
                letterOf.AddRange(Enumerable.Repeat(end, letters[end].Value.Utf16SequenceLength));
                end++;
            }
            while (end < letters.Count && letters[end] is var other && other.Style == first.Style && (other.IsMark || (other is { MoveX: null, MoveY: null, Rotation: 0 } && first.Rotation == 0)));
            if (GetFormat(first.Style, formats) is not { } format)
            {
                return pen;
            }

            // Nobody sees the color. It keeps pieces apart that are equal otherwise
            _textBuilder.Append(text.ToString(), new TextStyle(format.Font, Color.FromLinear(count++, 0, 0)) { LetterSpacing = format.LetterSpacing, WordSpacing = format.WordSpacing });
            start = end;
        }

        var isRightToLeft = letters[0].Style.GetWord("direction", "ltr", "rtl") == "rtl";
        var layout = _textBuilder.Build(new TextLayoutOptions { Direction = isRightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight });
        if (layout.Runs.IsEmpty)
        {
            return pen;
        }
        var baseline = layout.Lines[0].Baseline;
        var moves = new SizeF64[letters.Count];
        var move = default(SizeF64);
        for (var i = 0; i < moves.Length; i++)
        {
            moves[i] = move += new SizeF64(letters[i].MoveX ?? 0, letters[i].MoveY ?? 0);
        }

        // Spaces at the end count too, unlike in the width of the layout
        var (left, right) = (double.MaxValue, double.MinValue);
        foreach (var run in layout.Runs)
        {
            (left, right) = (Math.Min(left, run.Left), Math.Max(right, run.Left + run.Width));
        }
        var width = right - Math.Min(left, 0);
        var length = width + moves[^1].Width - moves[0].Width;
        var anchor = letters[0].Style.GetWord("text-anchor", "start", "middle", "end");
        var next = pen + moves[^1] + new SizeF64(isRightToLeft ? -width : width, 0);
        pen -= new SizeF64(anchor == "middle" ? length / 2 : anchor == "end" != isRightToLeft ? length : 0, 0);

        var (below, above) = (new List<Line>(), new List<Line>());
        var glyphPieces = new List<Piece>();
        for (var i = 0; i < layout.Runs.Length; i++)
        {
            var run = layout.Runs[i];
            var letter = letters[letterOf[Math.Min(run.Range.Start, letterOf.Count - 1)]];
            letter.Run = i;
            var format = GetFormat(letter.Style, formats)!;
            var place = pen + moves[letterOf[Math.Min(run.Range.Start, letterOf.Count - 1)]] + new SizeF64(0, format.Shift);
            var metrics = run.Font.Metrics;
            var turn = letter.Rotation == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(double.DegreesToRadians(letter.Rotation), new(place.X + run.Left, place.Y));
            var box = turn.TransformBounds(RectF64.FromSize(place.X + run.Left, place.Y - metrics.Ascent, run.Width, metrics.Ascent + metrics.Descent));
            bounds = bounds is { } other ? RectF64.Union(other, box) : box;
            foreach (var (kind, owner) in SvgPainter.IsVisible(letter.Style) ? format.Decorations : [])
            {
                var (top, thickness) = kind switch
                {
                    Decoration.Underline => (metrics.UnderlinePosition, metrics.UnderlineThickness),
                    Decoration.Overline => (-metrics.Ascent, metrics.UnderlineThickness),
                    _ => (-metrics.StrikethroughPosition, metrics.StrikethroughThickness),
                };
                AddLine(kind == Decoration.Strikethrough ? above : below, new(owner, letter, RectF64.FromSize(place.X + run.Left, place.Y + top, run.Width, thickness), turn));
            }
            if (run.Glyphs is { } glyphs)
            {
                if (glyphs.Glyphs.Contains(0u))
                {
                    letter.Style.Omit("a character that no font has");
                }
                var transform = Matrix3x2F64.CreateTranslation(place.X, place.Y - baseline) * turn;
                var path = new PathBuilder().AddGlyphs(glyphs).Build().Transform(transform);
                _context.Spend(path.Points.Length);
                glyphPieces.Add(new(letter.Style, letter, path) { Glyphs = run.Font.Face.HasColorGlyphs ? glyphs : null, GlyphTransform = transform });
            }
            else if (letter.Group is not null)
            {
                glyphPieces.Add(new(letter.Style, letter, new PathBuilder().Build())); // A filter can fill the text around a space
            }
        }

        // Lines are below or above all letters, but only of their section
        List<Piece> all = [.. below.Select(static line => line.ToPiece()), .. glyphPieces, .. above.Select(static line => line.ToPiece())];
        if (letters[0].Section == letters[^1].Section)
        {
            pieces.AddRange(all);
        }
        else
        {
            AddSections(all, null, pieces);
        }
        return next;
    }

    /// <summary>
    /// Adds the pieces in a group from left to right, as letters without an effect. A group in it stays whole, also if the letters of another one are
    /// between its own: then it is where its first letter is.
    /// </summary>
    private void AddSections(List<Piece> all, Group? group, List<Piece> pieces)
    {
        using var level = _context.Enter();
        var sections = new Dictionary<object, List<Piece>>();
        foreach (var piece in all)
        {
            object section = piece.Letter.Section;
            for (var around = piece.Letter.Group; around != group; around = around!.Outside)
            {
                _context.Spend(1);
                section = around!;
            }
            if (!sections.TryGetValue(section, out var own))
            {
                sections.Add(section, own = []);
            }
            own.Add(piece);
        }
        foreach (var (section, own) in sections.OrderBy(static pair => pair.Value.Min(static piece => piece.Letter.Run)))
        {
            if (section is Group inner)
            {
                AddSections(own, inner, pieces);
            }
            else
            {
                pieces.AddRange(own);
            }
        }
    }

    // Lines that go on with each other are one. Two with a common edge would show it.
    private static void AddLine(List<Line> lines, Line line)
    {
        const double error = 1e-6;
        if (lines is [.., var last] && last.Style == line.Style && last.Letter.Section == line.Letter.Section && last.Turn.IsIdentity && line.Turn.IsIdentity && last.Rect.Top == line.Rect.Top && last.Rect.Bottom == line.Rect.Bottom
            && Math.Abs(last.Rect.Right - line.Rect.Left) <= error * (1 + line.Rect.Height))
        {
            lines[^1] = last with { Rect = new(last.Rect.TopLeft, line.Rect.BottomRight) };
            return;
        }
        lines.Add(line);
    }

    /// <summary>Gets the font of a style and what belongs to it, or <c>null</c> if there is no font at all.</summary>
    private TextFormat? GetFormat(SvgStyle style, Dictionary<SvgStyle, TextFormat?> formats)
    {
        if (!formats.TryGetValue(style, out var format))
        {
            _context.Spend(SvgContext.StepsOfElement);
            format = CreateFormat(style, formats);
            formats.Add(style, format);
        }
        return format;
    }

    private TextFormat? CreateFormat(SvgStyle style, Dictionary<SvgStyle, TextFormat?> formats)
    {
        if (FindFont(style) is not { } font)
        {
            style.Omit("a text without any font");
            return null;
        }
        if (style.GetText("writing-mode") is not ("none" or "lr" or "lr-tb" or "rl" or "rl-tb" or "horizontal-tb"))
        {
            style.Omit("vertical text");
        }
        foreach (var name in (ReadOnlySpan<string>)["font-variant", "unicode-bidi"])
        {
            if (style.GetText(name) is not ("none" or "normal"))
            {
                style.Omit($"the property '{name}'");
            }
        }

        // Down from the line on which the letters of the text stand
        var shift = GetBaseline(style, font);
        for (var level = style; level is { Element.Name: not "text", Parent: { } parent }; level = parent)
        {
            _context.Spend(16);
            var text = level.GetText("baseline-shift");
            if (text is "sub" or "super")
            {
                var metrics = (GetFormat(parent, formats)?.Font ?? font).Metrics;
                shift += text == "sub" ? metrics.SubscriptPosition : -metrics.SuperscriptPosition;
            }
            else if (text is not ("none" or "baseline") && SvgText.TryParseLength(text, level, parent.FontSize, out var length))
            {
                shift -= length;
            }
        }

        // The lines of all elements around it, each in the paint of its element
        var decorations = new List<(Decoration, SvgStyle)>();
        for (var level = style; level is not null; level = level.Parent)
        {
            _context.Spend(16);
            foreach (var word in SvgText.Split(level.GetText("text-decoration")))
            {
                if (word is not ("none" or "underline" or "overline" or "line-through"))
                {
                    level.Omit($"'text-decoration' with '{word}'");
                    continue;
                }
                var kind = word switch { "underline" => Decoration.Underline, "overline" => Decoration.Overline, _ => Decoration.Strikethrough };
                if (word != "none" && !decorations.Exists(other => other.Item1 == kind))
                {
                    decorations.Add((kind, level));
                }
            }
        }
        return new(font, GetSpacing("letter-spacing"), GetSpacing("word-spacing"), shift, decorations);

        double GetSpacing(string name) => style.Get(name, 0.0, static (string text, SvgStyle own, out double value) => (value = 0) == 0 && (text == "normal" || SvgText.TryParseLength(text, own, double.NaN, out value)));
    }

    /// <summary>Gets how far a font is below the line on which it would stand, because another line of it is there.</summary>
    private static double GetBaseline(SvgStyle style, Font font)
    {
        var name = style.GetText("alignment-baseline");
        if (name is "none" or "auto" or "baseline")
        {
            name = style.GetText("dominant-baseline");
        }
        switch (name)
        {
            case "none" or "auto" or "alphabetic" or "baseline" or "use-script" or "no-change" or "reset-size":
                return 0;
            case "middle":
                return font.Metrics.XHeight / 2;
            case "central":
                return font.GetBaseline(FontBaseline.IdeographicCenter, UnicodeScript.Common);
            case "hanging":
                return font.GetBaseline(FontBaseline.Hanging, UnicodeScript.Common);
            case "mathematical":
                return font.GetBaseline(FontBaseline.Mathematical, UnicodeScript.Common);
            case "ideographic":
                return font.GetBaseline(FontBaseline.IdeographicBottom, UnicodeScript.Common);
            case "text-before-edge" or "text-top" or "before-edge":
                return font.Metrics.Ascent;
            case "text-after-edge" or "text-bottom" or "after-edge":
                return -font.Metrics.Descent;
            default:
                style.Omit($"the baseline '{name}'");
                return 0;
        }
    }

    private Font? FindFont(SvgStyle style)
    {
        var (fonts, size) = (_context.Options.Fonts, style.FontSize);
        var wanted = GetFontStyle(style);
        var names = style.GetText("font-family");
        Font? font = null;
        if (names != "none")
        {
            foreach (var name in names.Split(','))
            {
                _context.Spend(16);
                if (name.Trim(' ', '\t', '\r', '\n', '\'', '"') is { Length: > 0 } family && fonts.TryGetFont(family, size, wanted, out font))
                {
                    break;
                }
            }
            if (font is null)
            {
                style.Omit($"the font '{names}'");
            }
        }
        if (font is null && !fonts.TryGetFont("serif", size, wanted, out font) && !fonts.TryGetFont("sans-serif", size, wanted, out font)
            && (fonts.GetFamilyNames() is not [var any, ..] || !fonts.TryGetFont(any, size, wanted, out font)))
        {
            return null;
        }

        var (bold, slant) = font.Face.StyleRange.GetSynthesis(wanted);
        var isKerned = style.GetText("kerning") != "0" && style.GetWord("font-kerning", "auto", "normal", "none") != "none";
        return isKerned && bold == 0 && slant == 0 ? font
            : new(font.Face, size, new FontOptions { Variations = font.Options.Variations, Features = isKerned ? [] : [new FontFeature("kern", 0)], SyntheticBoldEm = bold, SyntheticSlantDegrees = slant });
    }

    private static FontStyle GetFontStyle(SvgStyle style)
    {
        var width = style.Get("font-stretch", 100.0, static (string text, SvgStyle _, out double value) =>
        {
            var index = Array.IndexOf(s_widths, text);
            value = index >= 0 ? s_widthPercents[index] : 0;
            return index >= 0 || (text is [.., '%'] && SvgText.TryParseNumber(text.AsSpan(0, text.Length - 1), out value) && value > 0);
        });
        var weight = (FontWeight)Math.Clamp(GetWeight(style), 1, 1000);
        var (slant, degrees) = style.Get("font-style", (FontSlant.Upright, 0.0), static (string text, SvgStyle _, out (FontSlant, double) value) =>
        {
            const double usual = 14;
            value = text == "italic" ? (FontSlant.Italic, 0) : text == "oblique" ? (FontSlant.Oblique, usual) : (FontSlant.Upright, 0);
            if (!text.StartsWith("oblique ", StringComparison.Ordinal))
            {
                return text is "normal" or "italic" or "oblique";
            }
            var isAngle = SvgText.TryParseAngle(text[8..], allowsNumber: false, out var angle) && Math.Abs(angle) <= 90;
            value = (FontSlant.Oblique, angle);
            return isAngle;
        });
        return slant == FontSlant.Oblique ? FontStyle.CreateOblique(weight, degrees, width) : new(weight, slant, width);
    }

    private static double GetWeight(SvgStyle style) => style.Get("font-weight", 400.0, static (string text, SvgStyle own, out double value) =>
    {
        // The steps of CSS
        var around = text is "bolder" or "lighter" && own.Parent is { } parent ? GetWeight(parent) : 400;
        value = text switch
        {
            "normal" => 400,
            "bold" => 700,
            "bolder" => around < 350 ? 400 : around < 550 ? 700 : Math.Max(around, 900),
            "lighter" => around < 100 ? around : around < 550 ? 100 : around < 750 ? 400 : 700,
            _ => 0,
        };
        return value > 0 || (SvgText.TryParseNumber(text, out value) && value is >= 1 and <= 1000);
    });

    /// <summary>Reads the letters of an element and of those in it, without the spaces that do not count.</summary>
    /// <param name="element">The element.</param>
    /// <param name="style">Its style.</param>
    /// <param name="viewport">What 100 % is.</param>
    /// <param name="group">The innermost part of the text with an effect that has the element, or that it is.</param>
    /// <param name="letters">Gets the letters.</param>
    private void ReadLetters(SvgElement element, SvgStyle style, SizeF64 viewport, Group? group, List<Letter> letters)
    {
        using var level = _context.Enter();
        var first = letters.Count;
        var around = element;
        while (around is { Parent: { } parent } && around["xml:space"] is null)
        {
            around = parent;
        }
        var keepsSpaces = around["xml:space"] == "preserve";
        foreach (var node in element.Nodes)
        {
            if (node is string text)
            {
                _context.Spend(4);
                foreach (var rune in text.EnumerateRunes())
                {
                    _context.Spend(StepsOfLetter);
                    var isSpace = rune.Value is ' ' or '\t' or '\r' or '\n';
                    // Without a size, there is nothing to shape
                    if (style.FontSize > 0 && (!isSpace || keepsSpaces || letters is [.., { IsCollapsible: false }]))
                    {
                        // A text of SVG has one line, whatever is in it
                        var isBreak = rune.Value is '\v' or '\f' or 0x85 or 0x2028 or 0x2029;
                        var section = letters is [.., var last] ? last.Group == group ? last.Section : last.Section + 1 : 0;
                        letters.Add(new(isSpace || isBreak ? new(' ') : rune, style, isSpace && !keepsSpaces) { Group = group, Section = section });
                    }
                }
            }
            else if (node is SvgElement { IsSvg: true } child)
            {
                _context.Spend(SvgContext.StepsOfElement);
                if (child.Name is "tspan" or "a")
                {
                    if (Passes(child) && CreateStyle(child, style) is var own && !IsHidden(own))
                    {
                        ReadLetters(child, own, viewport, HasEffect(own) ? new(own, group) : group, letters);
                    }
                }
                else
                {
                    OmitUnknown(child);
                }
            }
        }
        if (element["textLength"] is not null)
        {
            style.Omit("the attribute 'textLength'");
        }
        if (element.Name == "a" || letters.Count == first)
        {
            return;
        }

        // The places of an element are for its letters, unless an element in it has some too
        Place("x", viewport.Width, static (letter, value) => letter.X ??= letter.IsMark ? null : value);
        Place("y", viewport.Height, static (letter, value) => letter.Y ??= letter.IsMark ? null : value);
        Place("dx", viewport.Width, static (letter, value) => letter.MoveX ??= value);
        Place("dy", viewport.Height, static (letter, value) => letter.MoveY ??= value);
        if (element["rotate"] is { } angles && SvgText.ParseNumbers(angles, out _) is { Length: > 0 } rotations)
        {
            for (var i = first; i < letters.Count; i++)
            {
                if (!letters[i].HasRotation)
                {
                    (letters[i].HasRotation, letters[i].Rotation) = (true, rotations[Math.Min(i - first, rotations.Length - 1)]);
                }
            }
        }

        void Place(string name, double whole, Action<Letter, double> place)
        {
            if (element[name] is not { } text)
            {
                return;
            }
            var values = SvgText.SplitList(text);
            for (var i = 0; i < values.Length && first + i < letters.Count; i++)
            {
                if (!SvgText.TryParseLength(values[i], style, whole, out var value))
                {
                    break;
                }
                place(letters[first + i], value);
            }
        }
    }

    /// <summary>Gets whether a part of a text has to be drawn as a group. Browsers ignore its transform.</summary>
    private static bool HasEffect(SvgStyle style)
        => (style.Has("opacity") && style.Get("opacity", 1.0, SvgText.TryParseShare) < 1) || (style.Has("clip-path") && SvgClipShape.GetText(style) != "none")
           || (style.Has("mask") && style.GetText("mask") != "none") || (style.Has("filter") && style.GetText("filter") != "none")
           || (style.Has("mix-blend-mode") && SvgPainter.GetBlendMode(style) != BlendMode.SourceOver) || (style.Has("isolation") && SvgPainter.IsIsolated(style));

    private enum Decoration
    {
        Underline,
        Overline,
        Strikethrough,
    }

    /// <summary>What a style means for its letters.</summary>
    /// <param name="Font">The font.</param>
    /// <param name="LetterSpacing">What is added after each letter.</param>
    /// <param name="WordSpacing">What is added after each space.</param>
    /// <param name="Shift">How far the letters are moved down.</param>
    /// <param name="Decorations">The lines, with the styles that paint them.</param>
    private sealed record TextFormat(Font Font, double LetterSpacing, double WordSpacing, double Shift, List<(Decoration, SvgStyle)> Decorations);

    /// <summary>A line under, over or through a text.</summary>
    /// <param name="Style">The style that paints it, of the element that has the line.</param>
    /// <param name="Letter">The first letter at the line, whose group it is in.</param>
    /// <param name="Rect">The line.</param>
    /// <param name="Turn">How the letter is turned.</param>
    private readonly record struct Line(SvgStyle Style, Letter Letter, RectF64 Rect, Matrix3x2F64 Turn)
    {
        public Piece ToPiece() => new(Style, Letter, new PathBuilder().AddRect(Rect).Build().Transform(Turn));
    }

    /// <summary>Outlines with one style.</summary>
    /// <param name="Style">The style.</param>
    /// <param name="Letter">The first letter, whose group the piece is in.</param>
    /// <param name="Path">The outlines.</param>
    private readonly record struct Piece(SvgStyle Style, Letter Letter, GeometryPath Path)
    {
        public GlyphRun? Glyphs { get; init; }

        public Matrix3x2F64 GlyphTransform { get; init; }
    }

    /// <summary>A part of a text that is drawn as a group, because its element has an effect.</summary>
    /// <param name="style">The style of the element.</param>
    /// <param name="outside">The group around it, or <c>null</c>.</param>
    private sealed class Group(SvgStyle style, Group? outside)
    {
        public SvgStyle Style { get; } = style;

        public Group? Outside { get; } = outside;
    }

    /// <summary>A character of a text.</summary>
    /// <param name="value">The character, or a space for each kind of it.</param>
    /// <param name="style">The style of the element around it.</param>
    /// <param name="isCollapsible">Whether it is a space that hides those after it.</param>
    private sealed class Letter(Rune value, SvgStyle style, bool isCollapsible)
    {
        public Rune Value { get; } = value;

        public SvgStyle Style { get; } = style;

        public bool IsCollapsible { get; } = isCollapsible;

        /// <summary>Gets the innermost group with the letter, or <c>null</c>.</summary>
        public Group? Group { get; init; }

        /// <summary>Gets how many times the group has changed before the letter.</summary>
        public int Section { get; init; }

        /// <summary>Gets or sets the run of the layout that begins with the letter. They are from left to right.</summary>
        public int Run { get; set; }

        /// <summary>Gets whether it belongs to the letter before it, and has no place of its own.</summary>
        public bool IsMark { get; } = value.Value >= 0x300 && Rune.GetUnicodeCategory(value) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;

        /// <summary>Gets or sets where the letter is, or <c>null</c> after the one before it.</summary>
        public double? X { get; set; }

        /// <inheritdoc cref="X"/>
        public double? Y { get; set; }

        /// <summary>Gets or sets how far the letter and those after it are moved.</summary>
        public double? MoveX { get; set; }

        /// <inheritdoc cref="MoveX"/>
        public double? MoveY { get; set; }

        /// <summary>Gets or sets whether an element says how it is turned.</summary>
        public bool HasRotation { get; set; }

        /// <summary>Gets or sets how it is turned, in degrees.</summary>
        public double Rotation { get; set; }
    }
}
