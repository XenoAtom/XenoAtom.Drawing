// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws that follow each other, and read no more textures than a shader can have at once.</summary>
internal struct ImageBatch
{
    /// <summary>The first draw. The batch ends where the next one begins.</summary>
    public int FirstDraw;

    /// <summary>The first texture, in <see cref="ImageBatches.Pages"/>.</summary>
    public int FirstPage;

    public int PageCount;
}

/// <summary>A draw that shows an image.</summary>
internal struct ImageUse
{
    public int Draw;

    /// <summary>The first of its paints.</summary>
    public int Paint;

    /// <summary>The number of its paints: more than one if the image is split.</summary>
    public int PaintCount;

    public ImagePage Page;

    /// <summary>The place of the texture in the array of its batch.</summary>
    public int Slot;
}

/// <summary>
/// Gives each image of a frame a place in the array of textures. If the frame has more textures than the array can have, it is drawn in several
/// batches with an array each. It knows no object of the GPU.
/// </summary>
/// <param name="maxTextures">How many textures an array can have.</param>
internal sealed class ImageBatches(int maxTextures)
{
    private readonly int _maxTextures = maxTextures;
    private UnsafeList<ImageUse> _uses = new();
    private UnsafeList<ImageBatch> _batches = new();
    private readonly List<ImagePage> _pages = [];
    private long _stamp;

    /// <summary>Gets the images, in the order of their draws.</summary>
    public ReadOnlySpan<ImageUse> Uses => _uses.AsSpan();

    /// <summary>Gets the batches after <see cref="Complete"/>: at least one, and the first one begins with draw 0.</summary>
    public ReadOnlySpan<ImageBatch> Batches => _batches.AsSpan();

    /// <summary>Gets what has the textures of the batches, one batch after the other.</summary>
    public List<ImagePage> Pages => _pages;

    /// <summary>Starts a frame.</summary>
    public void Begin()
    {
        _uses.Clear();
        _batches.Clear();
        _pages.Clear();
    }

    /// <summary>Adds an image. Its draw comes after the ones that were added before.</summary>
    public void Add(int draw, ImagePage page, int paint, int paintCount) => _uses.Add(new() { Draw = draw, Page = page, Paint = paint, PaintCount = paintCount });

    /// <summary>Finds the batches, and the place of each texture.</summary>
    public void Complete()
    {
        _stamp++;
        var batch = new ImageBatch();
        foreach (ref var use in _uses.AsSpan())
        {
            var page = use.Page;
            if (page.Batch != _stamp)
            {
                if (batch.PageCount == _maxTextures)
                {
                    _batches.Add(batch);
                    batch = new() { FirstDraw = use.Draw, FirstPage = _pages.Count };
                    _stamp++;
                }
                (page.Batch, page.Slot) = (_stamp, batch.PageCount++);
                _pages.Add(page);
            }
            use.Slot = page.Slot;
        }
        _batches.Add(batch);
    }

    /// <summary>Gets the instances of a batch.</summary>
    /// <param name="index">The index of the batch.</param>
    /// <param name="instances">The instances of all batches. If there are several, they are in the order of their draws.</param>
    /// <returns>The first one, and the end.</returns>
    public (int First, int End) GetInstances(int index, ReadOnlySpan<GpuInstance> instances)
    {
        return (index == 0 ? 0 : Find(_batches[index].FirstDraw, instances), index == _batches.Count - 1 ? instances.Length : Find(_batches[index + 1].FirstDraw, instances));

        static int Find(int draw, ReadOnlySpan<GpuInstance> instances)
        {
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
    }
}
