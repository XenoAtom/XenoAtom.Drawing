// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>
/// What a text is before it has lines: its paragraphs, its items with their glyphs, and the space that each character takes. It keeps its
/// buffers for the next text.
/// </summary>
internal sealed class TextAnalysis(TextContent content, FontCollection fallback, TextShaper shaper)
{
    /// <summary>How much text a fallback font is tried with at first. It doubles as long as the font has everything.</summary>
    private const int FirstChunkLength = 64;

    private BidiResolver _bidiResolver = new();
    private readonly FallbackCache _fallbackCache = new();
    private UnsafeList<ScriptRun> _scriptRuns = new();

    private CharacterProperties[] _properties = [];
    private TextBoundaries[] _boundaries = [];
    private byte[] _levels = [];
    private double[] _advances = [];

    public UnsafeList<TextItem> Items = new();
    public UnsafeList<TextParagraph> Paragraphs = new();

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

    /// <summary>Gets the largest <see cref="TextStyle.LetterSpacing"/> of the text, without its sign. It is 0 when no character has one.</summary>
    public double LargestLetterSpacing { get; private set; }

    public int FallbackCacheCount => _fallbackCache.Count;

    /// <summary>Analyzes the text of the content.</summary>
    /// <param name="direction">The direction of the paragraphs.</param>
    public void Analyze(TextDirection direction)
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
            boundaries[box.Index] |= TextBoundaries.Cluster;
        }
        LineBreaker.Find(properties, boundaries, breakBetweenClusters: true);
        foreach (ref var boundary in boundaries)
        {
            // UAX #14 lets a line end between a space and a mark on it, which is inside of what a reader takes for one character.
            if ((boundary & TextBoundaries.Cluster) == 0)
            {
                boundary = TextBoundaries.None;
            }
        }

        byte? level = direction switch
        {
            TextDirection.LeftToRight => 0,
            TextDirection.RightToLeft => 1,
            _ => null,
        };
        for (var start = 0; start < text.Length;)
        {
            var end = FindParagraphEnd(properties, start);
            // U+001C..U+001E end a bidi paragraph but are not mandatory breaks in the line breaker.
            boundaries[end] |= TextBoundaries.Line | TextBoundaries.MandatoryLine;
            var paragraphLevel = _bidiResolver.Resolve(text[start..end], properties[start..end], level, _levels.AsSpan(start, end - start));
            _paragraph = new TextParagraph(start, end, paragraphLevel);
            Paragraphs.Add(_paragraph);
            ScriptItemizer.Find(text[start..end], properties[start..end], boundaries[start..(end + 1)], ref _scriptRuns);
            _hanLanguage = GetHanLanguage();
            AddItems();
            start = end;
        }
        if (text.Length == 0 || IsLineBreak(properties[^1]))
        {
            // The line after the last line break has the direction of the one before, so that a caret does not jump while somebody writes.
            Paragraphs.Add(new TextParagraph(text.Length, text.Length, level ?? (Paragraphs.Count > 0 ? _paragraph.Level : (byte)0)));
        }
    }

    /// <summary>Shapes a piece of an item again, because a line ends inside of it.</summary>
    /// <param name="item">The item, which is a text.</param>
    /// <param name="start">The start of the piece in the text.</param>
    /// <param name="end">The end of the piece in the text.</param>
    /// <param name="paragraph">The paragraph of the item.</param>
    /// <param name="advances">Receives the space of each unit of the piece.</param>
    public ShapedText Shape(in TextItem item, int start, int end, in TextParagraph paragraph, Span<double> advances)
    {
        // The text around stays the same: letters that join still join when the line ends between them.
        var shaped = shaper.Shape(
            Text[paragraph.Start..paragraph.End], start - paragraph.Start, end - start, item.Font!, (item.Level & 1) != 0, item.Script, item.Language);
        GetAdvances(shaped, item.Font!, item.Script, start, end, advances);
        return shaped;
    }

    /// <summary>Shapes a text that is not in the content, such as an ellipsis, with the font of a style or another one that has it.</summary>
    public (ShapedText Shaped, Font Font) ShapeOther(string text, ResolvedStyle style, bool isRightToLeft)
    {
        var font = style.ShapingFont;
        var shaped = shaper.Shape(text, 0, text.Length, font, isRightToLeft, UnicodeScript.Common, style.Style.Language);
        if (shaped.HasMissingGlyphs && FindFallback(text, font, style.Style.Language) is { } other)
        {
            font = other;
            shaped = shaper.Shape(text, 0, text.Length, font, isRightToLeft, UnicodeScript.Common, style.Style.Language);
        }
        return (shaped, font);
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

    /// <summary>Gives back the buffers of a long text.</summary>
    public void Trim()
    {
        Items = new();
        Paragraphs = new();
        _scriptRuns = new();
        _bidiResolver = new();
        (_properties, _boundaries, _levels, _advances) = ([], [], [], []);
    }

    /// <summary>Tests whether a character is a space that hangs over the end of a line.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSpace(CharacterProperties properties) =>
        !properties.IsTrailingUnit && properties.BidiClass is BidiClass.WS or BidiClass.S or BidiClass.B && properties.LineBreak != LineBreakClass.GL;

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

    private static int FindParagraphEnd(ReadOnlySpan<CharacterProperties> properties, int start)
    {
        for (var i = start; i < properties.Length; i++)
        {
            if (!properties[i].IsTrailingUnit && properties[i].BidiClass == BidiClass.B)
            {
                var isPair = properties[i].LineBreak == LineBreakClass.CR && i + 1 < properties.Length && properties[i + 1].LineBreak == LineBreakClass.LF;
                return isPair ? i + 2 : i + 1;
            }
        }
        return properties.Length;
    }

    /// <summary>Cuts the paragraph into items.</summary>
    private void AddItems()
    {
        var styles = content.Styles.AsSpan();
        var styleIndex = FindStyle(_paragraph.Start);
        var scriptIndex = 0;
        for (var start = _paragraph.Start; start < _paragraph.End;)
        {
            while (styleIndex + 1 < styles.Length && styles[styleIndex + 1].Start <= start)
            {
                styleIndex++;
            }
            while (_paragraph.Start + _scriptRuns[scriptIndex].End <= start)
            {
                scriptIndex++;
            }
            _style = styles[styleIndex].Style;
            _script = _scriptRuns[scriptIndex].Script;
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
                Items.Add(new TextItem { Start = start, End = end, Kind = kind, Level = _level });
                start = end;
                continue;
            }

            // What a reader takes for one character has the style of its first unit.
            var isEmoji = IsEmoji(start, end);
            var scriptEnd = _paragraph.Start + _scriptRuns[scriptIndex].End;
            var nextStyle = styleIndex + 1;
            while (end < scriptEnd && _levels[end] == _level && GetKind(end) == TextItemKind.Text)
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
        (_properties[start].IsEmojiPresentation || end > start + 1) && EmojiLook.IsEmoji(Text[start..end], _properties.AsSpan(start, end - start));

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
            if ((shaped.HasMissingGlyphs || !primary.Face.HasColor || EmojiLook.HasSeparateParts(shaped, 1))
                && FindFallback(Text[place..next], primary, _style.Style.Language) is { } other
                && (shaped.HasMissingGlyphs || other.Face.HasColor))
            {
                chosen = other;
            }
            if (chosen != font)
            {
                if (place > start)
                {
                    AddItem(start, place, font, Shape(font, start, place));
                }
                start = place;
                font = chosen;
            }
            place = next;
        }
        AddItem(start, end, font, Shape(font, start, end));
    }

    /// <summary>Adds text with the font of the style. What the font does not have gets another one.</summary>
    private void AddText(int start, int end)
    {
        var font = _style.ShapingFont;
        var shaped = Shape(font, start, end);
        if (!shaped.HasMissingGlyphs)
        {
            AddItem(start, end, font, shaped);
            return;
        }

        for (var place = start; place < end;)
        {
            var missing = FindMissing(shaped, start, place, end, isFallback: false);
            if (missing > place)
            {
                AddItem(place, missing, font, Shape(font, place, missing));
            }

            var missingEnd = missing;
            while (missingEnd < end)
            {
                var next = GetUnitEnd(missingEnd, end);
                if (!shaped.HasMissing(missingEnd - start, next - start))
                {
                    break;
                }
                missingEnd = next;
            }
            AddFallback(missing, missingEnd);
            place = missingEnd;
        }
    }

    /// <summary>Adds text that the font of the style does not have.</summary>
    /// <remarks>
    /// Each unit gets the font that is the best one for it alone. That font goes on as long as it has the text, so the font of a character
    /// does not depend on what comes after it.
    /// </remarks>
    private void AddFallback(int start, int end)
    {
        var language = _style.Style.Language ?? (_script is UnicodeScript.Han ? _hanLanguage : null);
        while (start < end)
        {
            var stop = GetUnitEnd(start, end);
            var font = FindFallback(Text[start..stop], _style.ShapingFont, language);
            if (font is null)
            {
                // No font has it. The one of the style shows that something is missing.
                while (stop < end)
                {
                    var next = GetUnitEnd(stop, end);
                    if (FindFallback(Text[stop..next], _style.ShapingFont, language) is not null)
                    {
                        break;
                    }
                    stop = next;
                }
                font = _style.ShapingFont;
            }
            else
            {
                // Shaping the whole rest for each font would take long for a text that changes the font all the time.
                var unitEnd = stop;
                for (var length = FirstChunkLength; stop < end; length *= 2)
                {
                    var chunkEnd = length < end - start ? start + length : end;
                    while ((_boundaries[chunkEnd] & TextBoundaries.Cluster) == 0)
                    {
                        chunkEnd++;
                    }
                    chunkEnd = Math.Max(chunkEnd, unitEnd);
                    stop = FindMissing(Shape(font, start, chunkEnd), start, unitEnd, chunkEnd, isFallback: true);
                    if (stop < chunkEnd)
                    {
                        break;
                    }
                }
            }
            AddItem(start, stop, font, Shape(font, start, stop));
            start = stop;
        }
    }

    private void AddItem(int start, int end, Font font, ShapedText shaped)
    {
        GetAdvances(shaped, font, _script, start, end, _advances.AsSpan(start, end - start));
        Items.Add(new TextItem
        {
            Start = start, End = end, Kind = TextItemKind.Text, Level = _level, Script = _script, Font = font, Shaped = shaped, Language = _style.Style.Language,
        });
    }

    private ShapedText Shape(Font font, int start, int end) => shaper.Shape(
        Text[_paragraph.Start.._paragraph.End], start - _paragraph.Start, end - start, font, (_level & 1) != 0, _script, _style.Style.Language);

    private Font? FindFallback(ReadOnlySpan<char> text, Font font, string? language)
    {
        if (!_fallbackCache.TryGet(text, font, language, out var found))
        {
            found = fallback.FindFallback(text, font, language, shaper);
            _fallbackCache.Add(text, font, language, found);
        }
        return found;
    }

    /// <summary>Finds the first unit, from a place on, that a font does not have.</summary>
    /// <param name="shaped">The text with the font.</param>
    /// <param name="shapedStart">Where this text starts.</param>
    /// <param name="start">The place, where a unit starts.</param>
    /// <param name="end">The end of the search, and the result when the font has everything.</param>
    /// <param name="isFallback">Whether private characters must stay with the original font.</param>
    private int FindMissing(ShapedText shaped, int shapedStart, int start, int end, bool isFallback)
    {
        if (shaped.HasMissingGlyphs || (isFallback && FallbackFinder.ContainsPrivateUse(Text[start..end])))
        {
            while (start < end)
            {
                var next = GetUnitEnd(start, end);
                if (shaped.HasMissing(start - shapedStart, next - shapedStart) || (isFallback && FallbackFinder.ContainsPrivateUse(Text[start..next])))
                {
                    return start;
                }
                start = next;
            }
        }
        return end;
    }

    /// <summary>Finds the end of what must have one font: one character, or a word when its letters can join.</summary>
    private int GetUnitEnd(int start, int end)
    {
        var next = GetClusterEnd(start);
        if (TextShaper.CanJoin(_script))
        {
            while (next < end && (_boundaries[next] & TextBoundaries.Line) == 0 && !IsSpace(_properties[next]))
            {
                next = GetClusterEnd(next);
            }
        }
        return Math.Min(next, end);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetClusterEnd(int start)
    {
        do
        {
            start++;
        }
        while ((_boundaries[start] & TextBoundaries.Cluster) == 0);
        return start;
    }

    /// <summary>Gets the language of Han characters from the other characters of the paragraph.</summary>
    private string? GetHanLanguage()
    {
        string? language = null;
        foreach (var run in _scriptRuns.AsSpan())
        {
            if (run.Script is UnicodeScript.Hiragana or UnicodeScript.Katakana)
            {
                return "ja";
            }
            language ??= run.Script == UnicodeScript.Hangul ? "ko" : null;
        }
        return language;
    }

    /// <summary>Gets the space of each unit of a shaped text, with what the styles add.</summary>
    private void GetAdvances(ShapedText shaped, Font font, UnicodeScript script, int start, int end, Span<double> advances)
    {
        var scale = font.Size / shaped.Instance.PartsPerEm;
        var parts = shaped.Advances;
        for (var i = 0; i < parts.Length; i++)
        {
            advances[i] = parts[i] * scale;
        }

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
                if ((_boundaries[place] & TextBoundaries.Cluster) == 0)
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
