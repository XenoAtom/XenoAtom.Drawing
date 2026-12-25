// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Keeps the paintings of glyphs, such as emoji, as pictures. Each one is recorded once.</summary>
/// <param name="maxSize">About how many bytes the pictures can have that the last frame did not draw.</param>
internal sealed class GlyphPaintings(long maxSize = 64 << 20)
{
    private readonly GlyphPainter _painter = new();

    // A source can keep the file of a font open, so nothing here holds it.
    private readonly ConditionalWeakTable<GlyphSource, SourcePaintings> _sources = [];
    private UnsafeList<PaintingKey> _oldKeys = new();
    private readonly long _maxSize = maxSize;
    private long _sizeInUse;
    private long _frame;

    /// <summary>Gets about how many bytes the pictures have.</summary>
    public long Size { get; private set; }

    /// <summary>Says that a frame begins. This can forget what the last one did not draw.</summary>
    public void BeginFrame()
    {
        // What each frame draws can be more than the limit. Then this waits until half of it is old.
        if (Size > Math.Max(_maxSize, _sizeInUse * 2))
        {
            RemoveOld();
        }
        _sizeInUse = 0;
        _frame++;
    }

    /// <summary>Gets the picture of a glyph, in the space of the glyph.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">Its number.</param>
    /// <param name="textColor">The color of the text. Its alpha makes all of the picture transparent.</param>
    /// <returns>The picture, or null if the glyph is no painting that can be recorded.</returns>
    public Picture? Get(GlyphSource source, uint glyph, Color textColor)
    {
        var paintings = _sources.GetOrCreateValue(source);

        // Nearly all paintings have only colors of their own, and nearly all texts are opaque. So this one is enough for them.
        ref var painting = ref GetPainting(paintings, source, new(glyph, Colors.Black));
        if (painting.Picture is null)
        {
            return null;
        }
        var color = (painting.HasTextColor ? textColor : Colors.Black).WithAlpha(Math.Clamp(textColor.A, 0, 1));
        return color == Colors.Black ? painting.Picture : GetPainting(paintings, source, new(glyph, color)).Picture;
    }

    private ref Painting GetPainting(SourcePaintings paintings, GlyphSource source, PaintingKey key)
    {
        ref var painting = ref paintings.Items.GetValueRefOrNullRef(key, out var exists);
        if (!exists)
        {
            // The source can throw, so nothing is added before.
            _painter.TryRecord(source, key.Glyph, key.Color, out var picture);
            Size += _painter.Size;
            painting = ref paintings.Items.GetValueRefOrAddDefault(key, out _);
            (painting.Picture, painting.HasTextColor, painting.Size) = (picture, _painter.HasTextColor, _painter.Size);
        }
        if (painting.LastFrame != _frame)
        {
            painting.LastFrame = _frame;
            _sizeInUse += painting.Size;
        }
        return ref painting;
    }

    private void RemoveOld()
    {
        Size = 0;
        foreach (var (_, paintings) in _sources)
        {
            _oldKeys.Clear();
            foreach (var (key, painting) in paintings.Items)
            {
                if (painting.LastFrame < _frame)
                {
                    _oldKeys.Add(key);
                }
                else
                {
                    Size += painting.Size;
                }
            }
            foreach (var key in _oldKeys.AsSpan())
            {
                paintings.Items.Remove(key);
            }
        }
    }

    private sealed class SourcePaintings
    {
        public UnsafeDictionary<PaintingKey, Painting> Items = new();
    }

    private struct Painting
    {
        public Picture? Picture;
        public bool HasTextColor;
        public long Size;
        public long LastFrame;
    }

    private readonly record struct PaintingKey(uint Glyph, Color Color);
}
