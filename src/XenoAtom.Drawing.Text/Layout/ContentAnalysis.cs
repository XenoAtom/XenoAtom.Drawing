// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>
/// What a text is before it has lines: its paragraphs, its items with their glyphs, and the space that each character takes. It keeps its
/// buffers for the next text.
/// </summary>
internal sealed class ContentAnalysis(TextContent content, FontCollection fallback, TextShaper shaper)
{
    private readonly FallbackFinder _fallback = fallback.CreateFallbackFinder(shaper);
    private BidiResolver _bidiResolver = new();

    private CharacterProperties[] _properties = [];
    private TextBoundaries[] _boundaries = [];
    private byte[] _levels = [];
    private UnicodeScript[] _scripts = [];
    private double[] _advances = [];

    public UnsafeList<TextItem> Items = new();
    public UnsafeList<TextParagraph> Paragraphs = new();

    private UnsafeList<LineBreakPart> _parts = new();

    // What the methods below work on.
    private TextParagraph _paragraph;
    private ResolvedStyle _style = null!;
    private UnicodeScript _script;
    private byte _level;

    // The language for the choice of a font, when the style has none.
    private string? _hanLanguage;

    public TextContent Content => content;

    public ReadOnlySpan<char> Text => content.Text.AsSpan();

    public ReadOnlySpan<CharacterProperties> Properties => _properties.AsSpan(0, content.Text.Count);

    /// <summary>Gets what is at each place, one more than the text has units.</summary>
    public ReadOnlySpan<TextBoundaries> Boundaries => _boundaries.AsSpan(0, content.Text.Count + 1);

    public ReadOnlySpan<byte> Levels => _levels.AsSpan(0, content.Text.Count);

    /// <summary>
    /// Gets the space of each UTF-16 unit, with what the style adds. It is right for items that are not cut. A tab has none, because that
    /// depends on the line.
    /// </summary>
    public ReadOnlySpan<double> Advances => _advances.AsSpan(0, content.Text.Count);

    /// <summary>Gets whether <see cref="Boundaries"/> also has <see cref="TextBoundaries.Word"/>, because a segmenter knows words that the rules do not.</summary>
    public bool HasWords { get; private set; }

    /// <summary>Gets the largest <see cref="TextStyle.LetterSpacing"/> of the text, without its sign. It is 0 when no character has one.</summary>
    public double LargestLetterSpacing { get; private set; }

    /// <summary>Analyzes the text of the content.</summary>
    /// <param name="direction">The direction of the paragraphs.</param>
    /// <param name="segmenter">What knows the words of scripts without spaces, or <see langword="null"/>.</param>
    public void Analyze(TextDirection direction, IWordSegmenter? segmenter)
    {
        Items.Clear();
        Paragraphs.Clear();
        LargestLetterSpacing = 0;
        var text = Text;
        if (_properties.Length < text.Length + 1)
        {
            var length = Math.Max(text.Length + 1, Math.Min(2 * _properties.Length, Array.MaxLength));
            _properties = new CharacterProperties[length];
            _boundaries = new TextBoundaries[length];
            _levels = new byte[length];
            _scripts = new UnicodeScript[length];
            _advances = new double[length];
        }

        var properties = _properties.AsSpan(0, text.Length);
        var boundaries = _boundaries.AsSpan(0, text.Length + 1);
        boundaries.Clear();
        UnicodeData.GetProperties(text, properties);
        ClusterBreaker.Find(properties, boundaries);
        foreach (ref readonly var box in content.Boxes.AsSpan())
        {
            // A mark after a box has nothing to stand on: it goes with the box.
            boundaries[box.Index] |= TextBoundaries.Character;
        }
        LineBreaker.Find(properties, boundaries, breakBetweenClusters: true);
        HasWords = segmenter is not null;
        if (segmenter is not null)
        {
            WordBreaker.Find(properties, boundaries);
            FindWords(segmenter);
        }
        TextAnalysis.RemoveInsideCharacters(boundaries);

        byte? level = direction switch
        {
            TextDirection.LeftToRight => 0,
            TextDirection.RightToLeft => 1,
            _ => null,
        };
        for (var start = 0; start < text.Length;)
        {
            var end = BidiResolver.FindParagraphEnd(properties, start);
            // U+001C..U+001E end a bidi paragraph but are not mandatory breaks in the line breaker.
            boundaries[end] |= TextBoundaries.Line | TextBoundaries.MandatoryLine;
            var paragraphLevel = _bidiResolver.Resolve(text[start..end], properties[start..end], level, _levels.AsSpan(start, end - start));
            _paragraph = new TextParagraph(start, end, paragraphLevel);
            Paragraphs.Add(_paragraph);
            var scripts = _scripts.AsSpan(start, end - start);
            ScriptItemizer.Find(text[start..end], properties[start..end], boundaries[start..(end + 1)], scripts);
            _hanLanguage = GetHanLanguage(scripts);
            AddItems();
            start = end;
        }
        if (text.Length == 0 || IsLineBreak(properties[^1]))
        {
            // The line after the last line break has the direction of the one before, so that a caret does not jump while somebody writes.
            Paragraphs.Add(new TextParagraph(text.Length, text.Length, level ?? (Paragraphs.Count > 0 ? _paragraph.Level : (byte)0)));
        }
    }

    /// <summary>Finds the words of a segmenter, which gets the language of each style. Lines end between them.</summary>
    private void FindWords(IWordSegmenter segmenter)
    {
        var text = Text;
        var styles = content.Styles.AsSpan();
        _parts.Clear();
        for (var i = 0; i < styles.Length; i++)
        {
            var end = i + 1 < styles.Length ? styles[i + 1].Start : text.Length;
            _parts.Add(new LineBreakPart(new TextRange(styles[i].Start, end), new LineBreakOptions { Language = styles[i].Style.Style.Language, Segmenter = segmenter }));
        }
        TailoredLineBreaker.FindWords(text, _properties.AsSpan(0, text.Length), _parts.AsSpan(), TextBoundaries.Line | TextBoundaries.Word, _boundaries.AsSpan(0, text.Length + 1));
    }

    /// <summary>Gets the glyphs of a part of an item, because a line ends inside of it.</summary>
    /// <param name="item">The item, which is a text.</param>
    /// <param name="part">The part of the text.</param>
    /// <param name="advances">Receives the space of each unit of the part.</param>
    public ShapedText Cut(in TextItem item, TextRange part, Span<double> advances)
    {
        var shaped = shaper.Cut(item.Shaped, part);
        GetAdvances(shaped, item.Script, advances);
        return shaped;
    }

    /// <summary>Shapes a text that is not in the content, such as an ellipsis, with the font of a style or another one that has it.</summary>
    public ShapedText ShapeOther(string text, ResolvedStyle style, bool isRightToLeft)
    {
        var shaped = Shape(style.ShapingFont);
        return shaped.HasMissingGlyphs && _fallback.Find(text, style.FallbackRequest, style.Style.Language) is { } other ? Shape(other) : shaped;

        ShapedText Shape(Font font) => new(
            shaper.ShapeGlyphs(text, 0, text.Length, font, isRightToLeft, UnicodeScript.Common, style.Style.Language), font, 0, new TextRange(0, text.Length));
    }

    /// <summary>Finds the item that has a unit of the text.</summary>
    public int FindItem(int index)
    {
        var items = Items.AsSpan();
        var low = 0;
        var high = items.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >>> 1;
            if (items[middle].Start <= index)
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

    /// <summary>Finds the style of a unit of the text.</summary>
    public int FindStyle(int index)
    {
        var styles = content.Styles.AsSpan();
        var low = 0;
        var high = styles.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) >>> 1;
            if (styles[middle].Start <= index)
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

    /// <summary>Keeps the glyphs of the items while lines are made of them, also when they leave the cache.</summary>
    public void HoldGlyphs() => MarkGlyphs(true);

    /// <summary>Lets go of the glyphs of the last text, before the shaper uses their memory again.</summary>
    public void ForgetGlyphs()
    {
        MarkGlyphs(false);
        Items.Clear();
    }

    private void MarkGlyphs(bool isInParagraph)
    {
        foreach (ref readonly var item in Items.AsSpan())
        {
            if (item.Shaped.Source is { } glyphs)
            {
                glyphs.IsInParagraph = isInParagraph;
            }
        }
    }

    /// <summary>Gives back the buffers of a long text.</summary>
    public void Trim()
    {
        ForgetGlyphs();
        Items = new();
        Paragraphs = new();
        _parts = new();
        _bidiResolver = new();
        (_properties, _boundaries, _levels, _scripts, _advances) = ([], [], [], [], []);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsLineBreak(CharacterProperties properties) =>
        !properties.IsTrailingUnit && (properties.BidiClass == BidiClass.B || properties.LineBreak is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL);

    /// <summary>
    /// Tests whether the letters of a script hang together, so that a space between them would tear a word apart. These are the scripts of CSS,
    /// and historic ones of the same kind.
    /// </summary>
    private static bool IsCursive(UnicodeScript script) => script is UnicodeScript.Arabic or UnicodeScript.Syriac or UnicodeScript.Mongolian or UnicodeScript.Nko
        or UnicodeScript.HanifiRohingya or UnicodeScript.Mandaic or UnicodeScript.PhagsPa or UnicodeScript.Adlam or UnicodeScript.Manichaean
        or UnicodeScript.PsalterPahlavi or UnicodeScript.Sogdian or UnicodeScript.Chorasmian or UnicodeScript.OldUyghur;

    /// <summary>Gets the space between the characters of a text with one script and one style.</summary>
    public static double GetLetterSpacing(UnicodeScript script, TextStyle style) => IsCursive(script) ? 0 : style.LetterSpacing;

    /// <summary>Cuts the paragraph into items.</summary>
    private void AddItems()
    {
        var styles = content.Styles.AsSpan();
        var styleIndex = FindStyle(_paragraph.Start);
        for (var start = _paragraph.Start; start < _paragraph.End;)
        {
            while (styleIndex + 1 < styles.Length && styles[styleIndex + 1].Start <= start)
            {
                styleIndex++;
            }
            _style = styles[styleIndex].Style;
            _script = _scripts[start];
            _level = _levels[start];

            var end = GetClusterEnd(start);
            var kind = GetKind(start);
            if (kind != TextItemKind.Text)
            {
                _advances.AsSpan(start, end - start).Clear();
                if (kind == TextItemKind.Box)
                {
                    _advances[start] = FindBox(start).Size.Width;
                }
                Items.AddByRef(new TextItem(start, end, kind, _level));
                start = end;
                continue;
            }

            // What a reader takes for one character has the style of its first unit.
            var isEmoji = IsEmoji(start, end);
            var nextStyle = styleIndex + 1;
            while (end < _paragraph.End && _scripts[end] == _script && _levels[end] == _level && GetKind(end) == TextItemKind.Text)
            {
                while (nextStyle < styles.Length && styles[nextStyle].Start <= end)
                {
                    nextStyle++;
                }
                var next = GetClusterEnd(end);
                if (!styles[nextStyle - 1].Style.ShapesLike(_style) || IsEmoji(end, next) != isEmoji)
                {
                    break;
                }
                end = next;
            }

            if (isEmoji)
            {
                AddEmoji(start, end);
            }
            else
            {
                AddText(start, end);
            }
            start = end;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private TextItemKind GetKind(int index)
    {
        var properties = _properties[index];
        if (IsLineBreak(properties))
        {
            return TextItemKind.LineBreak;
        }
        return properties.LineBreak switch
        {
            LineBreakClass.CB when content.Text[index] == TextContent.BoxCharacter && FindBox(index).Index == index => TextItemKind.Box,
            _ => content.Text[index] == '\t' ? TextItemKind.Tab : TextItemKind.Text,
        };
    }

    /// <summary>Finds the box at a place, or another one if there is none.</summary>
    public TextContent.Box FindBox(int index)
    {
        var boxes = content.Boxes.AsSpan();
        if (boxes.IsEmpty)
        {
            return new TextContent.Box(-1, default, 0);
        }

        var low = 0;
        var high = boxes.Length - 1;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            if (boxes[middle].Index < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        return boxes[low];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsEmoji(int start, int end) =>
        (_properties[start].IsEmojiPresentation || end > start + 1) && EmojiRules.IsEmoji(Text[start..end], _properties[start]);

    /// <summary>Checks each sequence, because a font with all the parts need not have the picture.</summary>
    private void AddEmoji(int start, int end)
    {
        var primary = _style.ShapingFont;
        var font = primary;
        for (var place = start; place < end;)
        {
            var next = GetClusterEnd(place);
            var shaped = Shape(primary, place, next);
            var chosen = primary;
            if ((shaped.HasMissingGlyphs || !primary.Face.HasColorGlyphs || EmojiRules.HasSeparateParts(shaped.Glyphs, 1))
                && _fallback.FindRun(GetFallbackText(place, next, _style.Style.Language), _style.FallbackRequest, out _) is { } other
                && (shaped.HasMissingGlyphs || other.Face.HasColorGlyphs))
            {
                chosen = other;
            }
            if (chosen != font)
            {
                if (place > start)
                {
                    AddItem(Shape(font, start, place));
                }
                start = place;
                font = chosen;
            }
            place = next;
        }
        AddItem(Shape(font, start, end));
    }

    /// <summary>Adds text with the font of the style. What the font does not have gets another one.</summary>
    private void AddText(int start, int end)
    {
        var shaped = Shape(_style.ShapingFont, start, end);
        for (; shaped.TryFindMissing(start, out var missing); start = missing.End)
        {
            if (missing.Start > start)
            {
                AddItem(shaper.Cut(shaped, new TextRange(start, missing.Start)));
            }
            AddFallback(missing.Start, missing.End);
        }
        if (start < end)
        {
            AddItem(shaper.Cut(shaped, new TextRange(start, end)));
        }
    }

    /// <summary>Adds text that the font of the style does not have.</summary>
    private void AddFallback(int start, int end)
    {
        var language = _style.Style.Language ?? (_script is UnicodeScript.Han ? _hanLanguage : null);
        while (start < end)
        {
            // If no font has it, the one of the style shows that something is missing.
            var font = _fallback.FindRun(GetFallbackText(start, end, language), _style.FallbackRequest, out var length) ?? _style.ShapingFont;
            AddItem(Shape(font, start, start + length));
            start += length;
        }
    }

    private FallbackText GetFallbackText(int start, int end, string? language) => new()
    {
        Text = Text[start..end], Properties = _properties.AsSpan(start, end - start), Boundaries = _boundaries.AsSpan(start, end - start + 1), Language = language,
    };

    private void AddItem(in ShapedText shaped)
    {
        var (start, end) = shaped.Range;
        GetAdvances(shaped, _script, _advances.AsSpan(start, end - start));
        Items.AddByRef(new TextItem(shaped, _level, _script));
    }

    private ShapedText Shape(Font font, int start, int end) => new(
        shaper.ShapeGlyphs(
            Text[_paragraph.Start.._paragraph.End], start - _paragraph.Start, end - start, font, (_level & 1) != 0, _script, _style.Style.Language),
        font,
        start,
        new TextRange(start, end));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetClusterEnd(int start)
    {
        do
        {
            start++;
        }
        while ((_boundaries[start] & TextBoundaries.Character) == 0);
        return start;
    }

    /// <summary>Gets the language of Han characters from the other characters of the paragraph.</summary>
    private static string? GetHanLanguage(ReadOnlySpan<UnicodeScript> scripts)
    {
        var values = MemoryMarshal.AsBytes(scripts);
        return values.ContainsAny((byte)UnicodeScript.Hiragana, (byte)UnicodeScript.Katakana) ? "ja" : values.Contains((byte)UnicodeScript.Hangul) ? "ko" : null;
    }

    /// <summary>Gets the space of each unit of a shaped text, with what the styles add.</summary>
    private void GetAdvances(in ShapedText shaped, UnicodeScript script, Span<double> advances)
    {
        shaped.CopyAdvances(advances);
        var parts = shaped.Parts;
        var (start, end) = shaped.Range;
        var styles = content.Styles.AsSpan();
        for (var i = FindStyle(start); i < styles.Length && styles[i].Start < end; i++)
        {
            var style = styles[i].Style.Style;
            var letterSpacing = GetLetterSpacing(script, style);
            if (letterSpacing == 0 && style.WordSpacing == 0)
            {
                continue;
            }
            LargestLetterSpacing = Math.Max(LargestLetterSpacing, Math.Abs(letterSpacing));

            var last = i + 1 < styles.Length ? Math.Min(styles[i + 1].Start, end) : end;
            for (var place = Math.Max(styles[i].Start, start); place < last;)
            {
                // A style that starts inside a character takes effect at the next character only.
                if ((_boundaries[place] & TextBoundaries.Character) == 0)
                {
                    place++;
                    continue;
                }
                // The last unit of a character has the space of both sides. What has no width, such as a joiner, stays without one.
                var next = Math.Min(GetClusterEnd(place), end);
                if (parts[(place - start)..(next - start)].ContainsAnyExcept(0))
                {
                    advances[next - 1 - start] += letterSpacing + (content.Text[place] is ' ' or '\u00A0' ? style.WordSpacing : 0);
                }
                place = next;
            }
        }
    }
}
