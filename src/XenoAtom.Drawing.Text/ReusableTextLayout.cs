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
/// It has the same lines as a <see cref="TextLayout"/> and answers the same questions through <see cref="TextLayoutBase"/>. The difference is that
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
public sealed class ReusableTextLayout : TextLayoutBase
{
    private (int Start, int Count)[] _runGlyphs = [];
    private uint[] _glyphIds = [];
    private PointF64[] _glyphPlaces = [];
    private int _version;

    /// <summary>Creates a layout without a text. It has no lines until a builder fills it.</summary>
    public ReusableTextLayout()
    {
    }

    /// <summary>Gets the runs without their glyphs, which <see cref="GetGlyphs"/> has.</summary>
    internal ReadOnlySpan<TextRun> Runs => _runs.AsSpan(0, _runCount);

    /// <inheritdoc />
    public override void Draw(ITextTarget target, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(target);
        var version = _version;
        for (var i = 0; i < _runCount; i++)
        {
            if (_runGlyphs[i].Count > 0)
            {
                target.DrawGlyphs(GetGlyphs(i), _runs[i].Style.Color, transform);
                ThrowIfFilledSince(version);
            }
        }
        for (var i = 0; i < _decorationCount; i++)
        {
            target.FillRect(_decorations[i].Bounds, _decorations[i].Color, transform);
            ThrowIfFilledSince(version);
        }
    }

    /// <inheritdoc />
    public override void Draw(ITextTarget target, in Matrix3x2F64 transform, Color color)
    {
        ArgumentNullException.ThrowIfNull(target);
        var version = _version;
        for (var i = 0; i < _runCount; i++)
        {
            if (_runGlyphs[i].Count > 0)
            {
                target.DrawGlyphs(GetGlyphs(i), color, transform);
                ThrowIfFilledSince(version);
            }
        }
        for (var i = 0; i < _decorationCount; i++)
        {
            target.FillRect(_decorations[i].Bounds, color, transform);
            ThrowIfFilledSince(version);
        }
    }

    /// <inheritdoc />
    public override void AddOutline(PathBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var version = _version;
        for (var i = 0; i < _runCount; i++)
        {
            if (_runGlyphs[i].Count > 0)
            {
                builder.AddGlyphs(GetGlyphs(i));
                ThrowIfFilledSince(version);
            }
        }
        for (var i = 0; i < _decorationCount; i++)
        {
            builder.AddRect(_decorations[i].Bounds);
        }
    }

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
        Reserve(ref _textBuffer, content.Text.Length, _textLength);
        Reserve(ref _boundaries, content.Boundaries.Length, _textLength + 1);
        Reserve(ref _advances, content.Advances.Length, _textLength);
        Reserve(ref _lines, content.Lines.Length, _lineCount);
        Reserve(ref _runs, content.Runs.Length, _runCount);
        Reserve(ref _runGlyphs, content.Runs.Length, _runCount);
        Reserve(ref _glyphIds, content.GlyphIds.Length, _glyphIds.Length);
        Reserve(ref _glyphPlaces, content.GlyphPlaces.Length, _glyphPlaces.Length);
        Reserve(ref _boxes, content.Boxes.Length, _boxCount);
        Reserve(ref _decorations, content.Decorations.Length, _decorationCount);

        _version++;
        content.Text.CopyTo(_textBuffer);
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

        (_textLength, _lineCount, _runCount) = (content.Text.Length, content.Lines.Length, content.Runs.Length);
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
