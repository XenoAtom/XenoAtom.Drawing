// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text;

/// <summary>A piece of a paragraph as glyphs of one font, one direction and one script: what <see cref="TextShaper"/> makes.</summary>
/// <remarks>
/// <para>
/// All places are those of the paragraph, in UTF-16 units. All lengths have the unit of <see cref="Font.Size"/>. The glyphs go from left to right, in
/// both directions of the text.
/// </para>
/// <para>
/// In a vertical text (<see cref="IsVertical"/>), all lengths along the line go down, the glyphs go from top to bottom, and what is said about the left end is
/// about the upper one.
/// </para>
/// <para>
/// A value never changes, and several threads can use it. It stays valid when its shaper is cleared or disposed. Nothing here allocates, except
/// <see cref="CreateRun(PointF64)"/> and <see cref="CreateRun(PointF64, ReadOnlySpan{double})"/>.
/// </para>
/// <para><c>default</c> is an empty text at the place 0 without a font.</para>
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct ShapedText : IEquatable<ShapedText>
{
    private readonly ShapedGlyphs? _glyphs;
    private readonly Font? _font;
    private readonly TextRange _range;

    // The place in the paragraph where the text of _glyphs starts. It can be before the range.
    private readonly int _origin;

    internal ShapedText(ShapedGlyphs glyphs, Font font, int origin, TextRange range)
    {
        _glyphs = glyphs;
        _font = font;
        _origin = origin;
        _range = range;
    }

    /// <summary>Gets the font.</summary>
    /// <exception cref="InvalidOperationException">This is <c>default</c>, which has no font.</exception>
    public Font Font => _font ?? throw new InvalidOperationException("This text is the default value, which has no font. A TextShaper makes one with glyphs.");

    /// <summary>Gets the part of the paragraph.</summary>
    public TextRange Range => _range;

    /// <summary>Gets whether the text goes from right to left.</summary>
    public bool IsRightToLeft => _glyphs is { IsRightToLeft: true };

    /// <summary>Gets whether the glyphs stand upright below each other: see <see cref="ShapingOptions.IsVertical"/>.</summary>
    public bool IsVertical => _glyphs is { IsVertical: true };

    /// <summary>Gets whether the font does not have a part of the text. <see cref="TryFindMissing"/> says which one.</summary>
    public bool HasMissingGlyphs => _glyphs is { HasMissingGlyphs: true } && TryFindMissing(_range.Start, out _);

    /// <summary>Gets the number of glyphs. It can be another one than the number of characters.</summary>
    public int GlyphCount => Glyphs.Length;

    /// <summary>Gets the length of the whole text along the line.</summary>
    public double Advance => GetAdvance(_range);

    /// <summary>Gets what the cache has, and <see langword="null"/> for <c>default</c>.</summary>
    internal ShapedGlyphs? Source => _glyphs;

    /// <summary>Gets the place in the paragraph where the text of <see cref="Source"/> starts.</summary>
    internal int Origin => _origin;

    /// <summary>Gets the glyphs. Their clusters count from <see cref="Origin"/>.</summary>
    internal ReadOnlySpan<ShapedGlyph> Glyphs => GetGlyphSpan(_range);

    /// <summary>Gets the font, and <see langword="null"/> for <c>default</c>.</summary>
    internal Font? FontOrNull => _font;

    /// <summary>Gets the same glyphs with a font that differs only in its measures for a line, if this one does.</summary>
    internal ShapedText WithMeasuresOf(Font font) =>
        _font is null || ReferenceEquals(_font, font) || !_font.ShapesLike(font) ? this : new ShapedText(_glyphs!, font, _origin, _range);

    /// <summary>Gets the advance of each unit, in parts of <see cref="FontInstance.PartsPerEm"/>.</summary>
    internal ReadOnlySpan<long> Parts => _glyphs is null ? [] : _glyphs.Advances.Slice(_range.Start - _origin, _range.Length);

    /// <summary>Gets the length of one part of <see cref="FontInstance.PartsPerEm"/>.</summary>
    internal double Scale => _glyphs is null ? 0 : _font!.Size / _glyphs.Instance.PartsPerEm;

    /// <summary>Gets the length of a part of the text along the line.</summary>
    /// <remarks>
    /// The sum of parts beside each other is the length of both. A part can end inside of a ligature: the font says where its letters are, or they get
    /// the same space. This is what a selection and a caret need. A line that ends there can have other glyphs: see <see cref="TextShaper.Cut"/>.
    /// </remarks>
    /// <param name="part">The part, inside of <see cref="Range"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="part"/> is not inside of the text.</exception>
    public double GetAdvance(TextRange part)
    {
        CheckPart(part);
        if (_glyphs is null)
        {
            return 0;
        }
        if (part.Length == _glyphs.Length)
        {
            return _glyphs.Width * Scale;
        }
        var sum = 0L;
        foreach (var advance in _glyphs.Advances[(part.Start - _origin)..(part.End - _origin)])
        {
            sum += advance;
        }
        return sum * Scale;
    }

    /// <summary>Gets how far a caret is from the left side of the text.</summary>
    /// <remarks>
    /// The time grows with the length of the text. For one place, this does not matter. To find the character below the mouse, do not call this method
    /// for each one: call <see cref="CopyAdvances"/>, and add up the values.
    /// </remarks>
    /// <param name="index">The place between two characters, from the start to the end of <see cref="Range"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not in the text or at its end.</exception>
    public double GetOffset(int index)
    {
        CheckPlace(index, nameof(index));
        return GetAdvance(IsRightToLeft ? new TextRange(index, _range.End) : new TextRange(_range.Start, index));
    }

    /// <summary>Gets the length of each character along the line.</summary>
    /// <param name="advances">
    /// Receives one value for each UTF-16 unit of <see cref="Range"/>. The sum over the units of a character is its length: most have all of it in their
    /// first unit. Values below 0 are possible, in a font that moves back.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="advances"/> is shorter than the text.</exception>
    public void CopyAdvances(Span<double> advances)
    {
        CheckLength(advances.Length, _range.Length, nameof(advances));
        if (_glyphs is not null)
        {
            var scale = Scale;
            var parts = Parts;
            advances = advances[..parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                advances[i] = parts[i] * scale;
            }
        }
    }

    /// <summary>
    /// Tests whether both sides of a place keep their glyphs when a line ends there. <see cref="TextShaper.Cut"/> asks this itself, so nobody has to do it
    /// before.
    /// </summary>
    /// <param name="index">The place, from the start to the end of <see cref="Range"/>. Both of them can be cut.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not in the text or at its end.</exception>
    public bool CanCutAt(int index)
    {
        CheckPlace(index, nameof(index));
        return index == _range.Start || index == _range.End || _glyphs!.CanCutAt(index - _origin);
    }

    /// <summary>Finds a part of the text that the font does not have.</summary>
    /// <remarks>
    /// <para>
    /// The part has whole characters, or whole words where letters join, so another font can draw all of it:
    /// <see cref="FontCollection.TryGetFallback(ReadOnlySpan{char}, double, FontStyle, string?, out Font?, out int)"/> finds one. Private characters are in a part
    /// of their own, because no other font is right for them.
    /// </para>
    /// <para>To find all parts, start with the start of <see cref="Range"/>, and go on from the end of the last one.</para>
    /// </remarks>
    /// <param name="start">The place from which to look. If it is inside of such a part, this part is found.</param>
    /// <param name="missing">Receives the part, or an empty one.</param>
    /// <returns><see langword="true"/> if there is one.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is not in the text or at its end.</exception>
    public bool TryFindMissing(int start, out TextRange missing)
    {
        CheckPlace(start, nameof(start));
        if (_glyphs is { HasMissingGlyphs: true } && start < _range.End)
        {
            var part = _glyphs.FindMissing(start - _origin);
            missing = new TextRange(Math.Max(part.Start + _origin, _range.Start), Math.Min(part.End + _origin, _range.End));
            if (part.Length > 0 && missing.Length > 0)
            {
                return true;
            }
        }
        missing = default;
        return false;
    }

    /// <summary>Finds the glyphs of a part, such as to give it another color with <see cref="GlyphRun.Slice"/>.</summary>
    /// <remarks>
    /// These are the glyphs of the whole text, which stay where they are. They are not the ones of a line that ends there: <see cref="TextShaper.Cut"/>
    /// gives those.
    /// </remarks>
    /// <param name="part">The part, inside of <see cref="Range"/>.</param>
    /// <returns>
    /// The index of the first glyph from the left, and the number of glyphs. A ligature belongs to the part where its text starts, so each glyph is in one
    /// of the parts beside each other.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="part"/> is not inside of the text.</exception>
    public (int Start, int Count) GetGlyphRange(TextRange part)
    {
        CheckPart(part);
        if (_glyphs is null)
        {
            return default;
        }
        var (start, count) = _glyphs.FindGlyphs(part.Start - _origin, part.End - _origin);
        return (start - _glyphs.FindGlyphs(_range.Start - _origin, _range.End - _origin).Start, count);
    }

    /// <summary>Creates a run of all glyphs, to draw it.</summary>
    /// <param name="origin">
    /// The left end of the text on the baseline, in both directions of the text. For a vertical text, it is the upper end in the middle of the line.
    /// </param>
    /// <exception cref="InvalidOperationException">This is <c>default</c>, which has no font.</exception>
    public GlyphRun CreateRun(PointF64 origin) => CreateRun(origin, default, hasAdvances: false);

    /// <summary>Creates a run of all glyphs with another space for each character, such as for letter spacing or a justified line.</summary>
    /// <param name="origin">
    /// The left end of the text on the baseline, in both directions of the text. For a vertical text, it is the upper end in the middle of the line.
    /// </param>
    /// <param name="advances">
    /// The values of <see cref="CopyAdvances"/> with what is added to them. The space that is added to a character is after it: on its left side in a
    /// text from right to left.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="advances"/> has not one value for each UTF-16 unit of the text.</exception>
    /// <exception cref="InvalidOperationException">This is <c>default</c>, which has no font.</exception>
    public GlyphRun CreateRun(PointF64 origin, ReadOnlySpan<double> advances) => CreateRun(origin, advances, hasAdvances: true);

    /// <summary>Gets what <see cref="CreateRun(PointF64)"/> has, without a run. This is for a text that changes in each frame.</summary>
    /// <param name="origin">The left end of the text on the baseline, in both directions of the text.</param>
    /// <param name="glyphs">Receives the number of each glyph, <see cref="GlyphCount"/> values.</param>
    /// <param name="positions">Receives the place of each glyph.</param>
    /// <exception cref="ArgumentException"><paramref name="glyphs"/> or <paramref name="positions"/> is too short.</exception>
    /// <exception cref="InvalidOperationException">The text is vertical, so its glyphs can be turned. The other method gives their rotations.</exception>
    public void CopyGlyphs(PointF64 origin, Span<uint> glyphs, Span<PointF64> positions)
    {
        CheckHorizontal();
        CopyPlaces(origin, glyphs, positions);
    }

    /// <summary>Gets what <see cref="CreateRun(PointF64)"/> has, without a run. This is for a text that can be vertical.</summary>
    /// <param name="origin">The left end of the text on the baseline, or the upper end in the middle of a vertical line.</param>
    /// <param name="glyphs">Receives the number of each glyph, <see cref="GlyphCount"/> values.</param>
    /// <param name="positions">Receives the place of each glyph.</param>
    /// <param name="rotations">Receives how each glyph is turned. In a horizontal text, none is.</param>
    /// <exception cref="ArgumentException"><paramref name="glyphs"/>, <paramref name="positions"/> or <paramref name="rotations"/> is too short.</exception>
    public void CopyGlyphs(PointF64 origin, Span<uint> glyphs, Span<PointF64> positions, Span<GlyphRotation> rotations)
    {
        CopyPlaces(origin, glyphs, positions);
        CopyRotations(rotations);
    }

    private void CopyPlaces(PointF64 origin, Span<uint> glyphs, Span<PointF64> positions)
    {
        var source = Glyphs;
        CheckLength(glyphs.Length, source.Length, nameof(glyphs));
        CheckLength(positions.Length, source.Length, nameof(positions));
        if (IsVertical)
        {
            ShapedGlyphs.CopyVerticalGlyphs(source, Scale, origin, glyphs, positions);
        }
        else
        {
            ShapedGlyphs.CopyGlyphs(source, Scale, origin, glyphs, positions);
        }
    }

    /// <summary>Gets what <see cref="CreateRun(PointF64, ReadOnlySpan{double})"/> has, without a run. This is for a text that changes in each frame.</summary>
    /// <param name="origin">The left end of the text on the baseline, in both directions of the text.</param>
    /// <param name="advances">The values of <see cref="CopyAdvances"/> with what is added to them.</param>
    /// <param name="glyphs">Receives the number of each glyph, <see cref="GlyphCount"/> values.</param>
    /// <param name="positions">Receives the place of each glyph.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="advances"/> has not one value for each UTF-16 unit of the text, or <paramref name="glyphs"/> or <paramref name="positions"/> is too
    /// short.
    /// </exception>
    /// <exception cref="InvalidOperationException">The text is vertical, so its glyphs can be turned. The other method gives their rotations.</exception>
    public void CopyGlyphs(PointF64 origin, ReadOnlySpan<double> advances, Span<uint> glyphs, Span<PointF64> positions)
    {
        CheckHorizontal();
        CopyPlaces(origin, advances, glyphs, positions);
    }

    /// <summary>
    /// Gets what <see cref="CreateRun(PointF64, ReadOnlySpan{double})"/> has, without a run. This is for a text that can be vertical.
    /// </summary>
    /// <param name="origin">The left end of the text on the baseline, or the upper end in the middle of a vertical line.</param>
    /// <param name="advances">The values of <see cref="CopyAdvances"/> with what is added to them.</param>
    /// <param name="glyphs">Receives the number of each glyph, <see cref="GlyphCount"/> values.</param>
    /// <param name="positions">Receives the place of each glyph.</param>
    /// <param name="rotations">Receives how each glyph is turned. In a horizontal text, none is.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="advances"/> has not one value for each UTF-16 unit of the text, or <paramref name="glyphs"/>, <paramref name="positions"/> or
    /// <paramref name="rotations"/> is too short.
    /// </exception>
    public void CopyGlyphs(PointF64 origin, ReadOnlySpan<double> advances, Span<uint> glyphs, Span<PointF64> positions, Span<GlyphRotation> rotations)
    {
        CopyPlaces(origin, advances, glyphs, positions);
        CopyRotations(rotations);
    }

    private void CopyPlaces(PointF64 origin, ReadOnlySpan<double> advances, Span<uint> glyphs, Span<PointF64> positions)
    {
        if (advances.Length != _range.Length)
        {
            throw new ArgumentException($"There are {advances.Length} values, but the text has {_range.Length} UTF-16 units.", nameof(advances));
        }
        var source = Glyphs;
        CheckLength(glyphs.Length, source.Length, nameof(glyphs));
        CheckLength(positions.Length, source.Length, nameof(positions));
        _glyphs?.CopyGlyphs(_range.Start - _origin, source, Scale, origin, advances, glyphs, positions);
    }

    private void CopyRotations(Span<GlyphRotation> rotations)
    {
        CheckLength(rotations.Length, GlyphCount, nameof(rotations));
        _glyphs?.CopyRotations(_range.Start - _origin, _range.End - _origin, rotations);
    }

    /// <summary>Gets the part of the paragraph that each glyph shows, for a <see cref="GlyphRun"/> that keeps its text.</summary>
    /// <param name="clusters">Receives the part for each glyph, <see cref="GlyphCount"/> values.</param>
    /// <exception cref="ArgumentException"><paramref name="clusters"/> is too short.</exception>
    public void CopyClusters(Span<TextRange> clusters)
    {
        var source = Glyphs;
        CheckLength(clusters.Length, source.Length, nameof(clusters));
        _glyphs?.CopyClusters(source, _origin, clusters);
    }

    /// <summary>Tests whether two texts are the same place of a paragraph, shaped in the same way.</summary>
    /// <param name="other">The other text.</param>
    public bool Equals(ShapedText other) =>
        _range == other._range
        && _origin == other._origin
        && _font == other._font
        && (ReferenceEquals(_glyphs, other._glyphs) || (_glyphs is not null && other._glyphs is not null && _glyphs.HasSameRequest(other._glyphs)));

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is ShapedText other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_range, _origin, _font);

    /// <summary>Compares two texts.</summary>
    public static bool operator ==(in ShapedText left, in ShapedText right) => left.Equals(right);

    /// <summary>Compares two texts.</summary>
    public static bool operator !=(in ShapedText left, in ShapedText right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>3..8, 5 glyphs, Noto Sans Regular, 14</c>.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{_range.Start}..{_range.End}, {GlyphCount} glyphs{(_font is null ? "" : ", ")}{_font}");

    /// <summary>Gets the glyphs of a part that is inside of the text.</summary>
    internal ReadOnlySpan<ShapedGlyph> GetGlyphSpan(TextRange part) => _glyphs is null ? [] : _glyphs.GetGlyphs(part.Start - _origin, part.End - _origin);

    /// <summary>Gets a part whose ends can both be cut.</summary>
    internal ShapedText Slice(TextRange part) => _glyphs is null ? default : new ShapedText(_glyphs, _font!, _origin, part);

    internal void CheckPart(TextRange part)
    {
        if (part.Start < _range.Start || part.End > _range.End || part.Start > part.End)
        {
            throw new ArgumentOutOfRangeException(nameof(part), part, $"The part must be inside of the text from {_range.Start} to {_range.End}.");
        }
    }

    private void CheckPlace(int index, string name)
    {
        if (index < _range.Start || index > _range.End)
        {
            throw new ArgumentOutOfRangeException(name, index, $"The place must be from {_range.Start} to {_range.End}.");
        }
    }

    // Also if no glyph is turned: with another font, one would be.
    private void CheckHorizontal()
    {
        if (IsVertical)
        {
            throw new InvalidOperationException("The text is vertical, so its glyphs can be turned. Call the method that gives their rotations too.");
        }
    }

    private static void CheckLength(int length, int needed, string name)
    {
        if (length < needed)
        {
            throw new ArgumentException($"There must be room for {needed} values, but there is only room for {length}.", name);
        }
    }

    private GlyphRun CreateRun(PointF64 origin, ReadOnlySpan<double> advances, bool hasAdvances)
    {
        var font = Font;
        var count = GlyphCount;
        using var glyphBuffer = new PooledBuffer<uint>(count);
        using var positionBuffer = new PooledBuffer<PointF64>(count);
        var glyphs = glyphBuffer.Span;
        var positions = positionBuffer.Span;
        if (hasAdvances)
        {
            CopyPlaces(origin, advances, glyphs, positions);
        }
        else
        {
            CopyPlaces(origin, glyphs, positions);
        }
        using var rotationBuffer = IsVertical ? new PooledBuffer<GlyphRotation>(count) : default;
        var rotations = rotationBuffer.Span;
        if (IsVertical)
        {
            CopyRotations(rotations);
        }
        return new GlyphRun(font.Instance, font.Size, glyphs, positions, rotations) { IsVertical = IsVertical };
    }
}
