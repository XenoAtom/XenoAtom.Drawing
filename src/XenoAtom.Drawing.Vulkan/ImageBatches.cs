// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws of a pass that follow each other, and read no more textures than a shader can have at once.</summary>
internal struct ImageBatch
{
    /// <summary>The first draw, or 0 in the first batch of a pass.</summary>
    public int FirstDraw;

    /// <summary>The draw after the last one, or <see cref="int.MaxValue"/> in the last batch of a pass.</summary>
    public int EndDraw;

    /// <summary>The first texture, in <see cref="ImageBatches.Pages"/>.</summary>
    public int FirstPage;

    public int PageCount;
}

/// <summary>A draw that shows an image or a layer.</summary>
internal struct ImageUse
{
    public int Draw;

    /// <summary>The first of its paints.</summary>
    public int Paint;

    /// <summary>The number of its paints: more than one if the image is split.</summary>
    public int PaintCount;

    public TexturePage Page;

    /// <summary>The place of the texture in the array of its batch.</summary>
    public int Slot;
}

/// <summary>
/// Gives each image of a frame a place in the array of textures. If a pass has more textures than the array can have, it is drawn in several
/// batches with an array each. It knows no object of the GPU.
/// </summary>
/// <param name="maxTextures">How many textures an array can have.</param>
internal sealed class ImageBatches(int maxTextures)
{
    // A page can come from an object of this class that is gone, with the number of a batch there. So no two objects have the same number.
    private static long s_lastStamp;

    private readonly int _maxTextures = maxTextures;
    private UnsafeList<ImageUse> _uses = new();
    private UnsafeList<ImageBatch> _batches = new();
    private readonly List<TexturePage> _pages = [];
    private long _stamp;

    /// <summary>Gets the images, in the order of their draws.</summary>
    public ReadOnlySpan<ImageUse> Uses => _uses.AsSpan();

    /// <summary>Gets the batches of all passes: at least one for each.</summary>
    public ReadOnlySpan<ImageBatch> Batches => _batches.AsSpan();

    /// <summary>Gets what has the textures of the batches, one batch after the other.</summary>
    public List<TexturePage> Pages => _pages;

    /// <summary>Starts a frame.</summary>
    public void Begin()
    {
        _uses.Clear();
        _batches.Clear();
        _pages.Clear();
    }

    /// <summary>
    /// Adds an image. Its draw comes after the ones that were added before, or is the last one of them: a draw can have as many images as an array.
    /// </summary>
    public void Add(int draw, TexturePage page, int paint, int paintCount) => _uses.Add(new() { Draw = draw, Page = page, Paint = paint, PaintCount = paintCount });

    /// <summary>Removes the layers whose page has no texture.</summary>
    /// <param name="paints">Gets their paints. Each one has a paint of its own.</param>
    /// <param name="draws">Gets their draws, in this order.</param>
    public void RemoveLayersWithoutTarget(HashSet<int> paints, List<int> draws)
    {
        var count = 0;
        foreach (ref readonly var use in _uses.AsSpan())
        {
            if (use.Page is LayerPage { Target: null })
            {
                paints.Add(use.Paint);
                draws.Add(use.Draw);
            }
            else
            {
                _uses[count++] = use;
            }
        }
        _uses.UnsafeSetCount(count);
    }

    /// <summary>Finds the batches of a pass, and the place of each of its textures. A pass has no texture that is only for another one.</summary>
    /// <param name="draws">The draws of the pass, in their order.</param>
    /// <returns>The first batch, and the number of batches.</returns>
    public (int First, int Count) AddPass(ReadOnlySpan<DrawRange> draws)
    {
        _stamp = Interlocked.Increment(ref s_lastStamp);
        var (firstBatch, batch) = (_batches.Count, new ImageBatch { FirstPage = _pages.Count });
        foreach (var range in draws)
        {
            var first = FindUse(range.First);
            for (var i = first; i < _uses.Count && _uses[i].Draw < range.End; i++)
            {
                ref var use = ref _uses.UnsafeGetRefAt(i);
                var page = use.Page;
                if (page.Batch != _stamp)
                {
                    if (batch.PageCount == _maxTextures)
                    {
                        batch.EndDraw = use.Draw;
                        _batches.Add(batch);

                        // One call draws it, so the images of it that already have a place come along, if it is not alone in its batch.
                        var isSplit = i > first && _uses[i - 1].Draw == use.Draw && batch.FirstDraw < use.Draw;
                        batch = new() { FirstDraw = use.Draw, FirstPage = _pages.Count };
                        _stamp = Interlocked.Increment(ref s_lastStamp);
                        if (isSplit)
                        {
                            i = FindUse(use.Draw) - 1;
                            continue;
                        }
                    }
                    (page.Batch, page.Slot) = (_stamp, batch.PageCount++);
                    _pages.Add(page);
                }
                use.Slot = page.Slot;
            }
        }
        batch.EndDraw = int.MaxValue;
        _batches.Add(batch);
        return (firstBatch, _batches.Count - firstBatch);
    }

    /// <summary>Gets the instances of a batch.</summary>
    /// <param name="batch">The batch.</param>
    /// <param name="instances">The instances of its pass. If it has several batches, they are in the order of their draws.</param>
    /// <returns>The first one, and the end.</returns>
    public static (int First, int End) GetInstances(in ImageBatch batch, ReadOnlySpan<GpuInstance> instances)
        => (Find(batch.FirstDraw, instances), Find(batch.EndDraw, instances));

    /// <summary>Finds the first instance of a draw or of the ones after it.</summary>
    /// <param name="draw">The draw. For 0 and <see cref="int.MaxValue"/>, the order of the instances does not matter.</param>
    /// <param name="instances">The instances, in the order of their draws.</param>
    public static int Find(int draw, ReadOnlySpan<GpuInstance> instances)
    {
        if (draw is 0 or int.MaxValue)
        {
            return draw == 0 ? 0 : instances.Length;
        }
        var (first, end) = (0, instances.Length);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            if (instances[middle].DrawIndex < draw)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }
        return first;
    }

    private int FindUse(int draw)
    {
        var (first, end) = (0, draw == 0 ? 0 : _uses.Count);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            if (_uses[middle].Draw < draw)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }
        return first;
    }
}
