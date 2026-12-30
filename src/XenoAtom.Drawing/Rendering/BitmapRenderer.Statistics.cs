// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public sealed partial class BitmapRenderer
{
    private CellCounters? _counters;
    private long _frameNumber;

    // What was thrown out together with a shared part that is gone.
    private CacheRemovals _removals;

    /// <summary>Gets or sets whether each frame fills <see cref="LastStatistics"/>. At first, it does not, and then a frame takes as long as if this did not exist.</summary>
    /// <remarks>Set it between two frames. The numbers change no pixel, and to collect them allocates nothing.</remarks>
    public bool CollectsStatistics
    {
        get => _counters is not null;
        set
        {
            if (value != CollectsStatistics)
            {
                _shared.Counters = _counters = value ? new(Removals) : null;
            }
        }
    }

    /// <summary>
    /// Gets what the last frame did, or <see langword="null"/> without <see cref="CollectsStatistics"/>, before the first frame, or if an exception has ended the last one.
    /// </summary>
    /// <remarks>
    /// The renderer replaces them with the next frame. A call that throws before it begins to draw, such as for a wrong argument, is no frame.
    /// What draws into a <see cref="DrawingSurface"/> of this renderer is a frame too.
    /// </remarks>
    public RenderStatistics? LastStatistics => _counters?.Last;

    private CacheRemovals Removals => _removals + new CacheRemovals(_shared.Images.RemovedCount, _shared.Paintings.RemovedCount + GlyphCounts.Removed, _shared.Surfaces.RemovedCount);

    // The images of small glyphs, including those of nested frames: how many there are, were made and were thrown out.
    private (int Kept, long Made, long Removed) GlyphCounts
    {
        get
        {
            var (kept, made, removed) = (0, 0L, 0L);
            for (var renderer = _renderer; renderer is not null; renderer = renderer.Frame.Inner)
            {
                var glyphs = renderer.Frame.Glyphs;
                (kept, made, removed) = (kept + glyphs.Count, made + glyphs.MadeCount, removed + glyphs.RemovedCount);
            }
            return (kept, made, removed);
        }
    }

    private void BeginCounting(in PictureContent content, in RenderOptions options, in PixelArea area, Rect32 target)
    {
        _frameNumber++;
        _counters?.Begin(_frameNumber, options.ContinuesTarget ? content.GetWrites(options.Transform, target) : area, target.Size, GlyphCounts.Made);
    }

    // Says that all is drawn. Without this, the frame has no statistics.
    private RenderResult Complete(RenderResult result)
    {
        _counters?.Complete(GlyphCounts.Made);
        return result;
    }

    private void EndCounting()
        => _counters?.End(Removals, new() { Bytes = CachedImageBytes, Entries = _shared.Images.EntryCount },
            new() { Bytes = CachedShapeBytes, Entries = _shared.Paintings.Count + GlyphCounts.Kept }, new() { Bytes = CachedLayerBytes, Entries = CachedLayerBytes > 0 ? 1 : 0 });
}

/// <summary>Counts what the frames of a <see cref="BitmapRenderer"/> do. The frames of the blurred layers share it.</summary>
/// <param name="removals">What the caches have thrown out until now.</param>
internal sealed class CellCounters(CacheRemovals removals)
{
    private FrameCounts _counts = new(removals);
    private long _madeGlyphs; // Until the frame began, and then in it
    private bool _isComplete;

    /// <summary>Gets the statistics of the last frame, or null.</summary>
    public RenderStatistics? Last { get; private set; }

    /// <summary>Says that a frame begins.</summary>
    public void Begin(long frameNumber, in PixelArea area, Size32 targetSize, long madeGlyphs)
    {
        (Last, _isComplete, _madeGlyphs) = (null, false, madeGlyphs);
        _counts.Begin(frameNumber, area, targetSize);
    }

    /// <summary>Adds a part of the frame that is built and has its place, or the picture of a layer in it.</summary>
    public void Add(CellFrame frame)
    {
        if (frame.IsOnlyWalked)
        {
            return;
        }
        foreach (ref readonly var item in frame.Items.AsSpan())
        {
            _counts.DrawCalls += item.Kind is CellItemKind.LayerStart or CellItemKind.LayerEnd ? 0 : 1;
            _counts.Glyphs += item.Kind == CellItemKind.Glyph ? 1 : 0;
        }
        _counts.Layers += frame.DrawnLayerCount;
        _counts.Clips += frame.UsedClipCount;
        _counts.NewShapes += frame.Batch.Count + frame.ClipBatch.Count;
    }

    /// <summary>Adds the shapes drawn in independent blurred layers, which have neither clips nor layers of their own.</summary>
    public void AddShapes(int calls, int shapes)
    {
        _counts.DrawCalls += calls;
        _counts.NewShapes += shapes;
    }

    /// <summary>Says that all is drawn, before the caches get smaller.</summary>
    public void Complete(long madeGlyphs) => (_isComplete, _madeGlyphs) = (true, madeGlyphs - _madeGlyphs);

    /// <summary>Says that the frame is over, also after an exception.</summary>
    public void End(CacheRemovals removals, CacheStatistics images, CacheStatistics shapes, CacheStatistics layers)
    {
        if (_isComplete)
        {
            Last = _counts.End(_madeGlyphs, removals, images, shapes, layers);
        }
    }
}
