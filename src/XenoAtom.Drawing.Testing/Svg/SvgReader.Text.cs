using System.Text;
using System.Xml.Linq;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Testing.Svg;

// Text in Noto Sans. SVG says where the text begins and which spaces count. The library shapes it, and gives the glyphs, their widths and their outlines.
internal sealed partial class SvgReader
{
    /// <summary>Properties that change a text and that the reader does not know.</summary>
    private static readonly string[] s_unknownTextProperties =
    [
        "alignment-baseline", "baseline-shift", "direction", "dominant-baseline", "font-kerning", "font-stretch", "font-style", "font-variant", "font-weight", "text-decoration", "unicode-bidi",
        "word-spacing", "writing-mode",
    ];

    /// <summary>The font of the tests has the same outlines and widths as the one of resvg, but fewer characters.</summary>
    private static readonly FontFace s_face = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));

    /// <summary>Reads a text as one node for each piece with a style.</summary>
    private List<SvgNode> ReadText(XElement text, SvgStyle style, SizeF64 viewport, out RectF64? bounds)
    {
        var letters = new List<Letter>();
        ReadLetters(text, style, viewport, letters);
        if (letters is [.., { IsCollapsible: true }])
        {
            letters.RemoveAt(letters.Count - 1);
        }

        var pieces = new List<(SvgStyle Style, GeometryPath Path)>();
        bounds = null;
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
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
            pen = AddPart(builder, letters[start..end], pen, pieces, ref bounds);
            start = end;
        }

        var all = bounds;
        return pieces.ConvertAll(piece => new SvgNode { Style = piece.Style, Viewport = viewport, Path = piece.Path, TextBounds = all });
    }

    /// <summary>Adds a part of a text whose letters follow each other, and returns where it ends.</summary>
    private static PointF64 AddPart(TextLayoutBuilder builder, List<Letter> letters, PointF64 pen, List<(SvgStyle, GeometryPath)> pieces, ref RectF64? bounds)
    {
        // A piece has one style, and can be moved
        builder.Clear();
        var starts = new List<int>();
        for (var start = 0; start < letters.Count;)
        {
            var end = start + 1;
            while (end < letters.Count && letters[end].Style == letters[start].Style && letters[end] is { MoveX: null, MoveY: null })
            {
                end++;
            }
            var style = letters[start].Style;
            var font = new Font(s_face, style.FontSize, new FontOptions { Features = style.GetText("kerning") == "0" ? [new FontFeature("kern", 0)] : [] });
            var spacing = style.Get("letter-spacing", 0.0, (string text, SvgStyle own, out double value) => SvgText.TryParseLength(text, own.FontSize, double.NaN, out value));
            // Nobody sees the color. It keeps pieces apart that are equal otherwise
            builder.Append(string.Concat(letters[start..end].Select(letter => letter.Value)), new TextStyle(font, Color.FromLinear(starts.Count, 0, 0)) { LetterSpacing = spacing });
            starts.Add(start);
            start = end;
        }

        var layout = builder.Build(new TextLayoutOptions { Direction = TextDirection.LeftToRight });
        var baseline = layout.Lines[0].Baseline;
        var moves = letters.Select(letter => new SizeF64(letter.MoveX ?? 0, letter.MoveY ?? 0)).ToArray();
        SizeF64 GetMove(int index) => moves.Take(index + 1).Aggregate((sum, move) => sum + move);

        // Spaces at the end count too, unlike in the width of the layout
        var width = layout.Runs[^1].Left + layout.Runs[^1].Width;
        var length = width + GetMove(letters.Count - 1).Width - moves[0].Width;
        pen -= new SizeF64(letters[0].Style.GetWord("text-anchor", "start", "middle", "end") switch { "middle" => length / 2, "end" => length, _ => 0 }, 0);
        foreach (var run in layout.Runs)
        {
            var place = pen + GetMove(run.Range.Start);
            var metrics = run.Font.Metrics;
            var box = RectF64.FromSize(place.X + run.Left, place.Y - metrics.Ascent, run.Width, metrics.Ascent + metrics.Descent);
            bounds = bounds is { } other ? RectF64.Union(other, box) : box;
            if (run.Glyphs is { } glyphs)
            {
                var path = new PathBuilder().AddGlyphs(glyphs).Build();
                pieces.Add((letters[starts.FindLast(start => start <= run.Range.Start)].Style, path.Transform(Matrix3x2F64.CreateTranslation(place.X, place.Y - baseline))));
            }
        }
        return pen + GetMove(letters.Count - 1) + new SizeF64(width, 0);
    }

    /// <summary>Reads the letters of an element and of those in it, without the spaces that do not count.</summary>
    private void ReadLetters(XElement element, SvgStyle style, SizeF64 viewport, List<Letter> letters)
    {
        if (Array.Find(s_unknownTextProperties, name => style.GetText(name) is not ("none" or "normal" or "auto")) is { } unknown)
        {
            throw new SvgNotSupportedException($"the property '{unknown}' of a text");
        }
        if (style.GetText("font-family").Split(',')[0].Trim(' ', '\'', '"') != "Noto Sans")
        {
            throw new SvgNotSupportedException("another font");
        }

        var first = letters.Count;
        var keepsSpaces = (string?)element.AncestorsAndSelf().Select(ancestor => ancestor.Attribute(XNamespace.Xml + "space")).FirstOrDefault(space => space is not null) == "preserve";
        foreach (var node in element.Nodes())
        {
            if (node is XText { Value: var text })
            {
                foreach (var rune in text.EnumerateRunes())
                {
                    var isSpace = rune.Value is ' ' or '\t' or '\r' or '\n';
                    if (!isSpace && !s_face.HasCharacter(rune.Value))
                    {
                        throw new SvgNotSupportedException("a character that the font does not have");
                    }
                    // Without a size, there is nothing to shape
                    if (style.FontSize > 0 && (!isSpace || keepsSpaces || letters is [.., { IsCollapsible: false }]))
                    {
                        letters.Add(new(isSpace ? " " : rune.ToString(), style, isSpace && !keepsSpaces));
                    }
                }
            }
            else if (node is XElement child && child.Name.Namespace == Namespace)
            {
                switch (child.Name.LocalName)
                {
                    case "tspan" or "a" when Passes(child) && CreateStyle(child, style) is var own && !IsHidden(own):
                        ReadLetters(child, own, viewport, letters);
                        break;
                    case "textPath" or "tref":
                        throw new SvgNotSupportedException($"the element '{child.Name.LocalName}'");
                }
            }
        }

        // The places of an element are for its first letter, unless an element in it has some too
        if (element.Name.LocalName != "a" && letters.Count > first)
        {
            var letter = letters[first];
            letter.X ??= GetPlace("x", viewport.Width);
            letter.Y ??= GetPlace("y", viewport.Height);
            letter.MoveX ??= GetPlace("dx", viewport.Width);
            letter.MoveY ??= GetPlace("dy", viewport.Height);
        }
        if (element.Attribute("rotate") is not null || element.Attribute("textLength") is not null)
        {
            throw new SvgNotSupportedException("a text with places for its letters");
        }

        double? GetPlace(string name, double whole)
            => ((string?)element.Attribute(name))?.Trim().AsSpan().IndexOfAny(" ,\t\r\n") > 0 ? throw new SvgNotSupportedException("a text with places for its letters")
                : GetLength(element, style, name, whole);
    }

    /// <summary>A character of a text.</summary>
    /// <param name="value">The character, or a space for each kind of it.</param>
    /// <param name="style">The style of the element around it.</param>
    /// <param name="isCollapsible">Whether it is a space that hides those after it.</param>
    private sealed class Letter(string value, SvgStyle style, bool isCollapsible)
    {
        public string Value { get; } = value;

        public SvgStyle Style { get; } = style;

        public bool IsCollapsible { get; } = isCollapsible;

        /// <summary>Gets or sets where the letter is, or <c>null</c> after the one before it.</summary>
        public double? X { get; set; }

        /// <inheritdoc cref="X"/>
        public double? Y { get; set; }

        /// <summary>Gets or sets how far the letter and those after it are moved.</summary>
        public double? MoveX { get; set; }

        /// <inheritdoc cref="MoveX"/>
        public double? MoveY { get; set; }
    }
}
