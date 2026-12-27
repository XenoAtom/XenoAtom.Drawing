// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The seamless layers. The shader of a pixel goes from the front to the back through all shapes that can cover it, and keeps how much light each of its
// samples still lets through. So no target has samples. The lists with these shapes are made when the frame is complete, and used again as long as
// nothing changes.
internal sealed partial class FrameBuilder
{
    // The lists of a pass that do not fit are made for nothing. After this many, the other ones of the frame are not tried.
    private const int MaxFailedPasses = 4;

    /// <summary>The lists of the seamless layers.</summary>
    public readonly CellLists Lists = new(maxBufferSize);

    // For each seamless pass the place of its first batch in the list below, or -1 if its lists do not fit.
    private UnsafeList<int> _firstBatches = new();
    private UnsafeList<DrawRange> _cellsOfBatches = new();

    // What the lists were made from. They only change with it.
    private UnsafeList<int> _passKey = new();
    private UnsafeList<int> _lastPassKey = new();
    private UnsafeList<GpuInstance> _lastInstances = new();
    private UnsafeList<GpuDraw> _lastDraws = new();
    private UnsafeList<ClipState> _lastClips = new();
    private UnsafeList<GpuShape> _lastShapes = new();
    private bool _hasLists;
    private FrameClock _clock;
    private FrameUse _lastUseOfLists; // The default value if they are free

    /// <summary>Gets the cells of the seamless passes: for each batch from the first one to the one before the end.</summary>
    public ReadOnlySpan<DrawRange> CellsOfBatches => _cellsOfBatches.AsSpan();

    /// <summary>Gets how often lists were made.</summary>
    public int ListsCount { get; private set; }

    /// <summary>Says that a frame begins, before it is built. The lists are freed when no frame has needed them for as long as a texture is kept.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    public void BeginFrame(FrameExtent extent = FrameExtent.Complete)
    {
        _clock.Begin(extent);
        Paints.Pieces.BeginFrame(extent);
        if (_lastUseOfLists.Frame > 0 && _clock.IsOld(_lastUseOfLists, WorkingTargets.MaxAge))
        {
            FreeLists();
        }
    }

    /// <summary>Gets the bytes reserved for the cells, entries and keys of seamless layers.</summary>
    internal long CellBytes => (long)Lists.Cells.Capacity * Unsafe.SizeOf<GpuCell>() + (long)Lists.Entries.Capacity * Unsafe.SizeOf<GpuCellEntry>()
        + (long)_cellsOfBatches.Capacity * Unsafe.SizeOf<DrawRange>() + ((long)_firstBatches.Capacity + _passKey.Capacity + _lastPassKey.Capacity) * sizeof(int);

    /// <summary>Discards the lists and the keys used to find them again.</summary>
    internal void FreeLists()
    {
        _lastUseOfLists = default;
        Lists.Free();
        (_firstBatches, _cellsOfBatches, _passKey, _lastPassKey) = (new(), new(), new(), new());
        (_lastInstances, _lastDraws, _lastClips, _lastShapes, _hasLists) = (new(), new(), new(), new(), false);
    }

    /// <summary>
    /// Makes the lists for the seamless layers, when the frame is complete and its pages have their textures. If there is no place for the lists of
    /// a pass, it is not seamless any more: its shapes are drawn one after the other.
    /// </summary>
    public void AddLists()
    {
        if (!Layers.HasSeamlessLayers)
        {
            return;
        }
        _lastUseOfLists = _clock.Use(_lastUseOfLists);
        _passKey.Clear();
        _passKey.Add(Lists.MaxEntries);
        foreach (ref readonly var pass in Layers.Passes)
        {
            if (NeedsLists(pass))
            {
                AddToKey(pass);
            }
        }
        var isSame = AreSame(_passKey.AsSpan(), _lastPassKey.AsSpan()) && AreSame(Instances.AsSpan(), _lastInstances.AsSpan()) && AreSame(Draws.AsSpan(), _lastDraws.AsSpan())
            && AreSame(_clips.AsSpan(), _lastClips.AsSpan()) && AreSame(Shapes.AsSpan(), _lastShapes.AsSpan());
        if (!isSame)
        {
            _lastPassKey.Clear(); // Also if this fails
            _firstBatches.Clear();
            _cellsOfBatches.Clear();
            Lists.Shrink(0, 0);
            ListsCount++;
        }
        var (index, failed) = (0, 0);
        foreach (ref var pass in Layers.Passes)
        {
            if (!NeedsLists(pass))
            {
                continue;
            }
            if (!isSame)
            {
                var first = _cellsOfBatches.Count;
                var fits = failed < MaxFailedPasses && TryAddLists(pass);
                failed += fits ? 0 : 1;
                _firstBatches.Add(fits ? first : -1);
            }
            pass.FirstCells = _firstBatches[index++];
            pass.IsSeamless = pass.FirstCells >= 0;
            if (!pass.IsSeamless)
            {
                _reducedBy |= RenderLimitKinds.SeamlessLayers;
            }
        }
        _hasLists = true;

        static bool NeedsLists(in LayerPass pass) => pass.IsSeamless && pass.Page!.Target is not null;

        // A byte that belongs to no field can contain anything, and two equal ones would differ. StructsComparedByTheirBytes_HaveNoUnusedBytes checks each T.
        static bool AreSame<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right) where T : unmanaged => MemoryMarshal.AsBytes(left).SequenceEqual(MemoryMarshal.AsBytes(right));
    }

    // Keeps what the lists were made from, before the next frame is built in other lists. A frame can be built twice, and only the second one has lists.
    private void KeepLastFrame()
    {
        if (!_hasLists)
        {
            return;
        }
        _hasLists = false;
        (_passKey, _lastPassKey) = (_lastPassKey, _passKey);
        (Instances, _lastInstances) = (_lastInstances, Instances);
        (Draws, _lastDraws) = (_lastDraws, Draws);
        (_clips, _lastClips) = (_lastClips, _clips);
        (Shapes, _lastShapes) = (_lastShapes, Shapes);
    }

    // The instances of a pass are in its ranges.
    private void AddToKey(in LayerPass pass)
    {
        _passKey.Add(pass.Page!.Size.Width);
        _passKey.Add(pass.Page.Size.Height);
        _passKey.Add(pass.IsPlaneSeamless ? 1 : 0);
        _passKey.Add(pass.RangeCount);
        foreach (var range in Layers.GetRanges(pass))
        {
            _passKey.Add(range.First);
            _passKey.Add(range.End);
        }
        _passKey.Add(pass.BatchCount);
        foreach (ref readonly var batch in Images.Batches.Slice(pass.FirstBatch, pass.BatchCount))
        {
            _passKey.Add(batch.FirstDraw);
            _passKey.Add(batch.EndDraw);
        }
    }

    // Each batch has other images, so it is drawn alone, over the ones before it.
    private bool TryAddLists(in LayerPass pass)
    {
        var (cellCount, entryCount, batchCount) = (Lists.Cells.Count, Lists.Entries.Count, _cellsOfBatches.Count);
        var instances = GetInstances(pass, Instances.AsSpan());
        foreach (ref readonly var batch in Images.Batches.Slice(pass.FirstBatch, pass.BatchCount))
        {
            var (first, end) = ImageBatches.GetInstances(batch, instances);
            Lists.Begin(pass.Page!.Size);
            for (var i = end - 1; i >= first && !Lists.IsFull; i--)
            {
                AddToLists(i, instances[i]);
            }
            if (!Lists.TryEnd(out var cells))
            {
                Lists.Shrink(cellCount, entryCount);
                _cellsOfBatches.UnsafeSetCount(batchCount);
                return false;
            }
            _cellsOfBatches.Add(cells);
        }
        return true;
    }

    private void AddToLists(int index, in GpuInstance instance)
    {
        ref readonly var draw = ref Draws.UnsafeGetRefAt(instance.DrawIndex);
        ref readonly var clip = ref _clips.UnsafeGetRefAt((int)draw.Clip);
        var pixels = Rect32.Intersect(instance.PixelBounds.Offset(new Size32(draw.X, draw.Y)), clip.Drawn);
        if (pixels.IsEmpty)
        {
            return;
        }
        switch ((GpuInstanceKind)(instance.Draw >> 24))
        {
            case GpuInstanceKind.TurnedShape:
                Lists.AddTurned(index, pixels, Shapes.UnsafeGetRefAt((int)instance.First));
                break;
            case GpuInstanceKind.Solid:
                Lists.Add(index, pixels, isOpaque: draw.Color.W >= 1 && clip.Solid.Contains(pixels));
                break;
            default:
                Lists.Add(index, pixels, isOpaque: false);
                break;
        }
    }
}
