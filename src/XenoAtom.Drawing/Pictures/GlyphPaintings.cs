// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Keeps the paintings of glyphs, such as emoji, as pictures. Each one is recorded once.</summary>
/// <param name="maxSize">About how many bytes the pictures can have that the last frame did not draw.</param>
internal sealed class GlyphPaintings(long maxSize = 64L << 20)
{
    private readonly GlyphPainter _painter = new();

    // A source can keep the file of a font open, so nothing here holds it.
    private readonly ConditionalWeakTable<GlyphSource, SourcePaintings> _sources = [];
    private UnsafeList<PaintingKey> _oldKeys = new();
    public long MaxSize { get; } = maxSize;
    private long _sizeInUse;
    private long _frame;

    /// <summary>Gets about how many bytes the pictures have.</summary>
    public long Size { get; private set; }

    /// <summary>Gets how many pictures there are.</summary>
    public int Count { get; private set; }

    /// <summary>Gets how many pictures were thrown out since this was created.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>Says that a frame begins. This can forget what the last one did not draw.</summary>
    public void BeginFrame()
    {
        // What each frame draws can be more than the limit. Then this waits until half of it is old.
        if (Size > Math.Max(MaxSize, _sizeInUse * 2))
        {
            RemoveOld();
        }
        _sizeInUse = 0;
        _frame++;
    }

    /// <summary>Gets the picture of a glyph, in the space of the glyph.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">Its number.</param>
    /// <param name="textColor">
    /// The color of the text. Its alpha changes nothing: it is the opacity with which to draw the picture. So a text that fades has one picture.
    /// </param>
    /// <returns>The picture, or null if the glyph is no painting that can be recorded.</returns>
    public Picture? Get(GlyphSource source, uint glyph, Color textColor)
    {
        var paintings = _sources.GetOrCreateValue(source);

        // Nearly all paintings have only colors of their own. So this one is enough for them.
        ref var painting = ref GetPainting(paintings, source, new(glyph, Colors.Black));
        textColor = textColor.WithAlpha(1);
        return painting is { HasTextColor: true, Picture: not null } && textColor != Colors.Black ? GetPainting(paintings, source, new(glyph, textColor)).Picture : painting.Picture;
    }

    /// <summary>Gets whether a glyph is drawn as a picture. A painting that cannot be recorded is drawn as an outline.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">The number of the glyph.</param>
    public bool IsPainting(GlyphSource source, uint glyph) => source.GetKind(glyph) == GlyphKind.Painting && Get(source, glyph, Colors.Black) is not null;

    private ref Painting GetPainting(SourcePaintings paintings, GlyphSource source, PaintingKey key)
    {
        ref var painting = ref paintings.Items.GetValueRefOrNullRef(key, out var exists);
        if (!exists)
        {
            // The source can throw, so nothing is added before.
            _painter.TryRecord(source, key.Glyph, key.Color, out var picture);
            Size += _painter.Size;
            painting = ref paintings.Items.GetValueRefOrAddDefault(key, out _);
            Count++;
            (painting.Picture, painting.HasTextColor, painting.Size) = (picture, _painter.HasTextColor, _painter.Size);
        }
        if (painting.LastFrame != _frame)
        {
            painting.LastFrame = _frame;
            _sizeInUse += painting.Size;
        }
        return ref painting;
    }

    /// <summary>Discards the paintings if they exceed their share of the shape budget.</summary>
    public void TrimTo(long bytes)
    {
        if (Size > bytes)
        {
            _sources.Clear();
            RemovedCount += Count;
            Size = _sizeInUse = Count = 0;
        }
    }

    private void RemoveOld()
    {
        // The garbage collector can have taken sources, so the ones that stay are counted
        var count = Count;
        Size = Count = 0;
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
                    Count++;
                }
            }
            foreach (var key in _oldKeys.AsSpan())
            {
                paintings.Items.Remove(key);
            }
        }
        RemovedCount += count - Count;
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
