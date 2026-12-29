// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Text.Layout;

namespace XenoAtom.Drawing.Text;

/// <summary>
/// A layout that a <see cref="TextLayoutBuilder"/> fills again and again, for a text that changes often, such as a counter or the line that somebody writes.
/// </summary>
/// <remarks>
/// <para>
/// It has the same lines as a <see cref="TextLayout"/> and answers the same questions. The difference is that
/// <see cref="TextLayoutBuilder.Build(TextLayoutOptions, ReusableTextLayout)"/> replaces its text in the same memory, without an allocation.
/// </para>
/// <para>
/// A <c>PictureRecorder</c> copies the glyphs when the layout is drawn. So the layout can get another text at once, also while another thread still draws what was
/// recorded. No member gives a <see cref="GlyphRun"/>, because a run never changes. A text that stays for many frames is drawn faster from a <see cref="TextLayout"/>:
/// a recorder does not copy it, and a renderer finds the images of its glyphs again.
/// </para>
/// <para>One thread at a time can use the layout. The spans that it gives are valid until it is filled again. It keeps the memory of its longest text.</para>
/// </remarks>
/// <example>
/// <code>
/// using var builder = new TextLayoutBuilder(cacheBudget: 64 * 1024);
/// var style = new TextStyle(font);
/// var label = new ReusableTextLayout();
/// Span&lt;char&gt; text = stackalloc char[32];
/// for (var clicks = 0; clicks &lt; 100; clicks++)
/// {
///     text.TryWrite($"Clicked {clicks} times", out var length);
///     builder.Clear().Append(text[..length], style).Build(TextLayoutOptions.Default, label);
///
///     recorder.Clear();
///     label.Draw(recorder, new PointF64(20, 40));
/// }
/// </code>
/// </example>
public sealed class ReusableTextLayout
{
    private char[] _text = [];
    private TextBoundaries[] _boundaries = [];
    private double[] _advances = [];
    private TextLine[] _lines = [];
    private TextRun[] _runs = []; // Without their glyphs
    private (int Start, int Count)[] _runGlyphs = [];
    private uint[] _glyphIds = [];
    private PointF64[] _glyphPlaces = [];
    private InlineBox[] _boxes = [];
    private TextDecorationLine[] _decorations = [];
    private int _length;
    private int _lineCount;
    private int _runCount;
    private int _boxCount;
    private int _decorationCount;
    private bool _hasWords;
    private int _version;

    /// <summary>Creates a layout without a text. It has no lines until a builder fills it.</summary>
    public ReusableTextLayout()
    {
    }

    /// <summary>Gets the whole text, also what is not shown. An inline box is the character <c>U+FFFC</c>.</summary>
    public ReadOnlySpan<char> Text => _text.AsSpan(0, _length);

    /// <summary>Gets the width of the widest line, without the spaces at the end of lines.</summary>
    public double Width { get; private set; }

    /// <summary>Gets the height of all lines.</summary>
    public double Height { get; private set; }

    /// <summary>Gets whether a part of the text is not shown, because of <see cref="TextLayoutOptions.MaxLines"/> or an ellipsis.</summary>
    public bool IsTruncated { get; private set; }

    /// <summary>Gets the lines, from top to bottom. There is at least one after the layout is filled.</summary>
    public ReadOnlySpan<TextLine> Lines => _lines.AsSpan(0, _lineCount);

    /// <summary>Gets the inline boxes that are shown.</summary>
    public ReadOnlySpan<InlineBox> InlineBoxes => _boxes.AsSpan(0, _boxCount);

    /// <summary>Gets the lines below and through the text.</summary>
    public ReadOnlySpan<TextDecorationLine> Decorations => _decorations.AsSpan(0, _decorationCount);

    /// <summary>Gets the runs without their glyphs, which <see cref="GetGlyphs"/> has.</summary>
    internal ReadOnlySpan<TextRun> Runs => _runs.AsSpan(0, _runCount);

    private LayoutQueries Queries => _lineCount > 0
        ? new(Text, _boundaries.AsSpan(0, _length + 1), _advances.AsSpan(0, _length), Lines, Runs, _hasWords)
        : throw new InvalidOperationException("The layout has no text yet. Fill it with TextLayoutBuilder.Build.");

    /// <inheritdoc cref="TextLayout.Draw(ITextTarget, PointF64)"/>
    /// <exception cref="InvalidOperationException">The target has filled the layout with another text.</exception>
    public void Draw(ITextTarget target, PointF64 position) => Draw(target, Matrix3x2F64.CreateTranslation(position.X, position.Y));

    /// <inheritdoc cref="TextLayout.Draw(ITextTarget, in Matrix3x2F64)"/>
    /// <exception cref="InvalidOperationException">The target has filled the layout with another text.</exception>
    public void Draw(ITextTarget target, in Matrix3x2F64 transform) => Draw(target, transform, null);

    /// <inheritdoc cref="TextLayout.Draw(ITextTarget, PointF64, Color)"/>
    /// <exception cref="InvalidOperationException">The target has filled the layout with another text.</exception>
    public void Draw(ITextTarget target, PointF64 position, Color color) => Draw(target, Matrix3x2F64.CreateTranslation(position.X, position.Y), color);

    /// <inheritdoc cref="TextLayout.Draw(ITextTarget, in Matrix3x2F64, Color)"/>
    /// <exception cref="InvalidOperationException">The target has filled the layout with another text.</exception>
    public void Draw(ITextTarget target, in Matrix3x2F64 transform, Color color) => Draw(target, transform, (Color?)color);

    /// <inheritdoc cref="TextLayout.HitTest(PointF64)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public TextHit HitTest(PointF64 point) => Queries.HitTest(point);

    /// <inheritdoc cref="TextLayout.GetCaret(TextPosition)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public RectF64 GetCaret(TextPosition position) => GetCaret(position, 0);

    /// <inheritdoc cref="TextLayout.GetCaret(TextPosition, double)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public RectF64 GetCaret(TextPosition position, double width) => Queries.GetCaret(position, width);

    /// <inheritdoc cref="TextLayout.GetLineIndex(TextPosition)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public int GetLineIndex(TextPosition position) => Queries.GetLineIndex(position);

    /// <inheritdoc cref="TextLayout.GetPositionLeftOf(TextPosition)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public TextPosition GetPositionLeftOf(TextPosition position) => Queries.GetPositionLeftOf(position);

    /// <inheritdoc cref="TextLayout.GetPositionRightOf(TextPosition)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public TextPosition GetPositionRightOf(TextPosition position) => Queries.GetPositionRightOf(position);

    /// <inheritdoc cref="TextLayout.GetSelection(TextRange, Span{RectF64})"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public int GetSelection(TextRange range, Span<RectF64> destination) => Queries.GetSelection(range, destination);

    /// <inheritdoc cref="TextLayout.GetCharacter(int)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public TextRange GetCharacter(int index) => Queries.GetCharacter(index);

    /// <inheritdoc cref="TextLayout.GetWord(int)"/>
    /// <exception cref="InvalidOperationException">No builder has filled the layout yet.</exception>
    public TextRange GetWord(int index) => Queries.GetWord(index);

    /// <summary>What the composer gives.</summary>
    internal readonly ref struct Content
    {
        public required ReadOnlySpan<char> Text { get; init; }

        public required ReadOnlySpan<TextBoundaries> Boundaries { get; init; }

        public required ReadOnlySpan<double> Advances { get; init; }

        public required ReadOnlySpan<TextLine> Lines { get; init; }

        public required ReadOnlySpan<LayoutRun> Runs { get; init; }

        public required ReadOnlySpan<uint> GlyphIds { get; init; }

        public required ReadOnlySpan<PointF64> GlyphPlaces { get; init; }

        public required ReadOnlySpan<InlineBox> Boxes { get; init; }

        public required ReadOnlySpan<TextDecorationLine> Decorations { get; init; }

        public required SizeF64 Size { get; init; }

        public required bool IsTruncated { get; init; }

        public required bool HasWords { get; init; }
    }

    /// <summary>Replaces everything.</summary>
    internal void Set(in Content content)
    {
        // Only this can throw. The old text stays until there is room for all of the new one.
        Reserve(ref _text, content.Text.Length, _length);
        Reserve(ref _boundaries, content.Boundaries.Length, _length + 1);
        Reserve(ref _advances, content.Advances.Length, _length);
        Reserve(ref _lines, content.Lines.Length, _lineCount);
        Reserve(ref _runs, content.Runs.Length, _runCount);
        Reserve(ref _runGlyphs, content.Runs.Length, _runCount);
        Reserve(ref _glyphIds, content.GlyphIds.Length, _glyphIds.Length);
        Reserve(ref _glyphPlaces, content.GlyphPlaces.Length, _glyphPlaces.Length);
        Reserve(ref _boxes, content.Boxes.Length, _boxCount);
        Reserve(ref _decorations, content.Decorations.Length, _decorationCount);

        _version++;
        content.Text.CopyTo(_text);
        content.Boundaries.CopyTo(_boundaries);
        content.Advances.CopyTo(_advances);
        content.Lines.CopyTo(_lines);
        content.GlyphIds.CopyTo(_glyphIds);
        content.GlyphPlaces.CopyTo(_glyphPlaces);
        content.Boxes.CopyTo(_boxes);
        content.Decorations.CopyTo(_decorations);
        for (var i = 0; i < content.Runs.Length; i++)
        {
            ref readonly var run = ref content.Runs[i];
            _runGlyphs[i] = (run.GlyphStart, run.GlyphCount);
            _runs[i] = run.ToTextRun(null);
        }
        if (content.Runs.Length < _runCount)
        {
            _runs.AsSpan(content.Runs.Length, _runCount - content.Runs.Length).Clear(); // Keeps no font alive
        }

        (_length, _lineCount, _runCount) = (content.Text.Length, content.Lines.Length, content.Runs.Length);
        (_boxCount, _decorationCount, _hasWords) = (content.Boxes.Length, content.Decorations.Length, content.HasWords);
        (Width, Height, IsTruncated) = (content.Size.Width, content.Size.Height, content.IsTruncated);
    }

    /// <summary>Gets the glyphs of a run, in the memory of the layout.</summary>
    internal GlyphSpan GetGlyphs(int run)
    {
        var font = _runs[run].Font;
        var (start, count) = _runGlyphs[run];
        return new GlyphSpan(font.Instance, font.Size, _glyphIds.AsSpan(start, count), _glyphPlaces.AsSpan(start, count));
    }

    private void Draw(ITextTarget target, in Matrix3x2F64 transform, Color? color)
    {
        ArgumentNullException.ThrowIfNull(target);
        var version = _version;
        for (var i = 0; i < _runCount; i++)
        {
            if (_runGlyphs[i].Count > 0)
            {
                target.DrawGlyphs(GetGlyphs(i), color ?? _runs[i].Style.Color, transform);
                ThrowIfFilledSince(version);
            }
        }
        for (var i = 0; i < _decorationCount; i++)
        {
            target.FillRect(_decorations[i].Bounds, color ?? _decorations[i].Color, transform);
            ThrowIfFilledSince(version);
        }
    }

    /// <summary>The target is code of others. If it fills the layout, the rest would come from another text.</summary>
    private void ThrowIfFilledSince(int version)
    {
        if (_version != version)
        {
            throw new InvalidOperationException("The layout was filled again while it was drawn.");
        }
    }

    /// <summary>Makes an array longer when it is too short.</summary>
    private static void Reserve<T>(ref T[] array, int length, int used)
    {
        if (array.Length < length)
        {
            var larger = new T[Math.Max(length, (int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)length), (uint)Array.MaxLength))];
            array.AsSpan(0, Math.Min(used, array.Length)).CopyTo(larger);
            array = larger;
        }
    }
}
