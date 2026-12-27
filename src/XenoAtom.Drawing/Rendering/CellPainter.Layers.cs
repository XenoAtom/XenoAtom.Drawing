// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// The layers. From the topmost item down, the end of a layer comes first. Then a cell gets the end, what can be seen of the content, and the start. A cell
// in which the finished layer would be drawn as it is needs neither of both: its content is drawn into the pixels below the layer.
internal sealed partial class CellPainter
{
    // What a cell has instead of the end of a layer.
    private const int NotVisible = -1;
    private const int DrawnDirectly = -2;

    // For each cell, whether it has layers, and whether something in no layer has a blend mode.
    private UnsafeList<CellFlags> _flags = new();

    // For each level from 1 on, the entry of each cell with the end of its layer.
    private UnsafeList<int> _ends = new();

    // The pixels of the cell that is drawn, and of the layers in it.
    private Level[] _levels = [];

    [Flags]
    private enum CellFlags : byte
    {
        None = 0,
        HasLayers = 1,
        HasModes = 2,

        // What hides the rest of the cell is a blurred backdrop. It replaces what is below it, but it is not opaque.
        IsReplaced = 4,
    }

    // Each thread gets the memory for all layers of a frame, also if it draws none of them yet.
    private void PrepareLayers(int depth, ulong seamlessLevels)
    {
        while (_levels.Length <= depth)
        {
            ObjectArray.Add(ref _levels, new(_levels.Length == 0 ? _cell : new float[TileBlendKernels.CellLength]));
        }
        for (; seamlessLevels != 0; seamlessLevels &= seamlessLevels - 1)
        {
            _levels[BitOperations.TrailingZeroCount(seamlessLevels) + 1].PrepareSamples();
        }
    }

    private void BeginLayers(int depth, bool readsTarget)
    {
        _flags.UnsafeSetCount(_columnCount);
        // A root blur needs the old pixels even in an empty cell.
        _flags.AsSpan().Fill(readsTarget ? CellFlags.HasModes : _isSeamless ? CellFlags.HasLayers : CellFlags.None);
        _ends.UnsafeSetCount(depth * _columnCount);
    }

    private Span<int> GetEnds(int level) => _ends.AsSpan().Slice((level - 1) * _columnCount, _columnCount);

    // Comes to the end of a layer, from above. Returns false if nobody sees the layer in any cell.
    private bool TryEnterLayer(CellFrame frame, int index, in CellItem item, int row, ReadOnlySpan<CellPart> clip)
    {
        var level = _level + 1;
        var ends = GetEnds(level);
        ends.Fill(NotVisible);
        var rect = frame.Rects[item.Index];
        var isVisible = false;
        var (first, end) = GetColumns(item.Pixels);
        for (var column = first; column < end; column++)
        {
            var part = clip.IsEmpty ? CellPart.All : clip[column];
            if (_hiddenFrom[column] < level || part == CellPart.None)
            {
                continue;
            }
            isVisible = true;
            var isWhole = IsWhole(rect, column, row);
            if (item.ChangesNothing && isWhole && part == CellPart.All)
            {
                ends[column] = DrawnDirectly;
                continue;
            }
            ends[column] = _entries.Count;
            _entries.Add(new(_first[column], index, isWhole ? WholeCell : 0, isCut: part != CellPart.All));
            _first[column] = ends[column];
        }
        if (isVisible)
        {
            EnterLayer(level, ends);
        }
        return isVisible;
    }

    // What comes next is in a layer, and hidden in the cells that show nothing of it.
    private void EnterLayer(int level, ReadOnlySpan<int> ends)
    {
        for (var column = 0; column < _columnCount; column++)
        {
            if (ends[column] == NotVisible)
            {
                _hiddenFrom[column] = Math.Min(_hiddenFrom[column], (byte)level);
            }
        }
        _level = level;
    }

    // The items below a backdrop begin in the open layers around it, as if these ended there. In a row, only the ones that touch it have a start.
    private void EnterOpenLayers(CellFrame frame, int layer, int row)
    {
        var (index, outer) = frame.LayersOpenToBackdrops[layer - 1];
        if (outer > 0)
        {
            EnterOpenLayers(frame, outer, row);
        }
        ref readonly var item = ref frame.Items.UnsafeGetRefAt(index);
        var rows = CellFrame.GetCellIndices(item.Pixels);
        if (row >= rows.Top && row < rows.Bottom && !TryEnterLayer(frame, index, item, row, item.Clip == 0 ? default : _clipper.GetCells(item.Clip)))
        {
            EnterLayer(_level + 1, GetEnds(_level + 1));
        }
    }

    // Comes to the start of a layer. What is hidden in it can be seen below it again, except where the whole layer is opaque.
    private void LeaveLayer(CellFrame frame, int index, in CellItem item)
    {
        var level = _level--;
        var ends = GetEnds(level);
        var reachesOut = item.BlendMode.ReachesOut();
        var flags = level == 1 && item.BlendMode != BlendMode.SourceOver ? CellFlags.HasLayers | CellFlags.HasModes : CellFlags.HasLayers;
        for (var column = 0; column < _columnCount; column++)
        {
            ref var hiddenFrom = ref _hiddenFrom.UnsafeGetRefAt(column);
            var isClosed = hiddenFrom == level;
            if (isClosed)
            {
                hiddenFrom = Open;
                isClosed = (_flags[column] & CellFlags.IsReplaced) == 0;
                _flags[column] &= ~CellFlags.IsReplaced;
            }
            var end = ends[column];
            if (end == NotVisible)
            {
                continue;
            }
            if (end != DrawnDirectly)
            {
                var entry = _entries[end];
                if (_first[column] == end && !reachesOut)
                {
                    _first[column] = entry.Next; // It is empty here
                    continue;
                }
                _flags[column] |= flags;
                _entries.Add(new(_first[column], index, isClosed ? WholeCell : 0, isCut: false));
                _first[column] = _entries.Count - 1;
                isClosed = isClosed && entry.IsWhole && frame.Items.UnsafeGetRefAt(entry.Item).IsOpaque;
            }
            if (isClosed)
            {
                Hide(ref hiddenFrom, _level);
            }
        }
    }

    private void AddBackdrop(CellFrame frame, int index, in CellItem item, int row, ReadOnlySpan<CellPart> clip)
    {
        var rect = frame.Rects[item.Index];
        var blur = frame.Filters[item.Paint - 1].Blur;
        if (blur > 0 && frame.Blurs[blur - 1].Surface is null)
        {
            return; // There was no place for its picture
        }
        var replaces = item.BlendMode == BlendMode.Source;
        var flags = _level == 0 && replaces ? CellFlags.HasLayers | CellFlags.HasModes : CellFlags.HasLayers;
        var (first, end) = GetColumns(item.Pixels);
        for (var column = first; column < end; column++)
        {
            var count = _entries.Count;
            var isWhole = IsWhole(rect, column, row);
            Add(column, index, isWhole ? WholeCell : 0, closes: isWhole && blur > 0 && replaces, clip);
            if (_entries.Count > count)
            {
                _flags[column] |= _hiddenFrom[column] == _level ? flags | CellFlags.IsReplaced : flags;
            }
        }
    }

    // As DrawCell, for a cell with layers or with something that changes what is below it.
    private bool DrawCellWithLayers(CellFrame frame, int column, int row, in CellTarget target, out Vector4 color)
    {
        // The background is no part of the picture, so a mode must not see it.
        var hasModes = (_flags[column] & CellFlags.HasModes) != 0;
        color = hasModes ? default : target.Background.GetValueOrDefault();
        var (depth, level) = (0, _levels[0]);
        var isOpaque = _hiddenFrom[column] == 0 && (_flags[column] & CellFlags.IsReplaced) == 0;
        var hasBelow = hasModes && target.ContinuesTarget;
        level.Begin(color, !hasBelow && (isOpaque || color.W >= 1), _isSeamless);
        int left = (_firstColumn + column) * TileSize, top = row * TileSize;
        if (hasBelow)
        {
            target.ReadBelow(_firstColumn + column, row, level.GetPixels(), _below);
        }
        var entries = 0;
        for (var i = _first[column]; i >= 0; i = _entries[i].Next)
        {
            if ((++entries & 255) == 0)
            {
                frame.Cancellation?.Check();
            }
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
            switch (item.Kind)
            {
                case CellItemKind.LayerStart:
                    level = _levels[++depth];
                    level.Begin(default, isOpaque: entry.Tile == WholeCell, item.IsSeamless);
                    continue;
                case CellItemKind.LayerEnd:
                    var layer = level;
                    level = _levels[--depth];
                    if (item.HasBackdrop)
                    {
                        level.ResolveSamples();
                    }
                    DrawLayer(frame, entry, item, column, left, top, layer, level);
                    if (depth == 0 && target.KeepsAlpha && !item.BlendMode.KeepsOpaque())
                    {
                        level.MakeOpaque();
                    }
                    continue;
                case CellItemKind.Backdrop:
                    DrawBackdrop(frame, entry, item, column, left, top, level);
                    if (depth == 0 && target.KeepsAlpha && !item.BlendMode.KeepsOpaque())
                    {
                        level.MakeOpaque();
                    }
                    continue;
                case CellItemKind.Glyph when frame.GetGlyph(item, out _).PartCount > 1:
                    // Not in a layer, and not with a mode
                    if (!level.IsOpaque && target.Background is null && !hasBelow)
                    {
                        target.ReadBelow(_firstColumn + column, row, level.GetPixels(), _below);
                        hasBelow = true;
                    }
                    DrawSubpixels(frame, item, left, top, level.GetPixels(), level.IsOpaque);
                    continue;
            }
            if (item.HasBackdrop)
            {
                level.ResolveSamples();
            }
            if (entry.IsWhole && item.Paint == 0 && !level.HasPixels)
            {
                level.Color = item.IsOpaque ? item.Color : level.Color * (1 - item.Color.W) + item.Color;
            }
            else if (level.IsSeamless && !item.HasBackdrop && (level.HasSamples || !entry.IsWhole))
            {
                DrawSamples(frame, entry, item, column, left, top, level);
            }
            else
            {
                DrawItem(frame, entry, item, column, left, top, level.GetPixels(), level.IsOpaque);
            }
        }

        if (hasModes && !hasBelow && target.Background is { } background)
        {
            TileBlendKernels.Fill(_colors, background);
            LayerKernels.Blend(BlendMode.DestinationOver, level.GetPixels(), default, _colors, TileBox.All, frame.IsClipped);
            level.IsOpaque |= background.W >= 1;
        }
        if (!level.HasPixels)
        {
            color = level.IsOpaque ? level.Color with { W = 1 } : level.Color;
            if (level.IsOpaque || target.Background is not null)
            {
                return true;
            }
            if (color == Vector4.Zero)
            {
                return false;
            }
        }
        // Even an opaque bitmap may have spare or hidden bytes that an untouched pixel must keep.
        WriteCell(target, column, row, level.GetPixels(), level.IsOpaque && !(hasBelow && target.KeepsAlpha), hasBelow && target.IsBitmap);
        return false;
    }

    // Draws a finished layer into the pixels below it.
    private void DrawLayer(CellFrame frame, in Entry entry, in CellItem item, int column, int left, int top, Level layer, Level below)
    {
        // A mode mixes the mean of all samples. After that, the pixels have one color again.
        var (mode, box, hasShare) = (item.BlendMode, TileBox.All, false);
        var hasSamples = below.IsSeamless && mode == BlendMode.SourceOver && (below.HasSamples || !entry.IsWhole);
        if (hasSamples ? !TryGetSamples(frame, entry, item, column, left, top, out box, out hasShare) : !entry.IsWhole && !TryGetCoverage(frame, entry, item, column, left, top, out box))
        {
            return;
        }

        if (!layer.HasPixels && !item.HasPattern)
        {
            if (item.Paint > 0)
            {
                layer.Color = LayerKernels.ApplyFilter(frame.Filters[item.Paint - 1], layer.Color, frame.IsClipped);
            }
            layer.Color *= item.Color.W;
            if (entry.IsWhole && !below.HasPixels)
            {
                below.Color = mode == BlendMode.SourceOver ? below.Color * (1 - layer.Color.W) + layer.Color : LayerKernels.Blend(mode, layer.Color, below.Color, frame.IsClipped);
                below.IsOpaque &= mode.KeepsOpaque();
                return;
            }
            if (mode == BlendMode.SourceOver)
            {
                if (hasSamples)
                {
                    below.BlendSamples(_samples, hasShare ? _coverage : default, layer.Color, default, box);
                }
                else if (entry.IsWhole)
                {
                    TileBlendKernels.Blend(below.GetPixels(), layer.Color, below.IsOpaque);
                }
                else
                {
                    TileBlendKernels.Blend(below.GetPixels(), _coverage, layer.Color, box, below.IsOpaque);
                }
                return;
            }
        }
        else
        {
            var pixels = layer.GetPixels();
            if (item.Paint > 0)
            {
                LayerKernels.ApplyFilter(frame.Filters[item.Paint - 1], pixels, box, frame.IsClipped);
            }
            if (item.Color.W < 1)
            {
                GradientKernels.Multiply(pixels, box, item.Color.W);
            }
            if (item.HasPattern)
            {
                GradientKernels.AddPattern(pixels, box, left, top, frame.Paints.Target);
            }
        }

        if (hasSamples)
        {
            below.BlendSamples(_samples, hasShare ? _coverage : default, default, layer.GetPixels(), box);
            return;
        }
        var cell = below.GetPixels();
        if (mode != BlendMode.SourceOver)
        {
            LayerKernels.Blend(mode, cell, entry.IsWhole ? default : _coverage, layer.GetPixels(), box, frame.IsClipped);
            below.IsOpaque &= mode.KeepsOpaque();
        }
        else if (entry.IsWhole)
        {
            TileBlendKernels.Blend(cell, layer.GetPixels(), below.IsOpaque);
        }
        else
        {
            TileBlendKernels.Blend(cell, _coverage, layer.GetPixels(), box, below.IsOpaque);
        }
    }

    // Changes what is below a backdrop. The short form replaces these pixels. A graph is drawn over them.
    private void DrawBackdrop(CellFrame frame, in Entry entry, in CellItem item, int column, int left, int top, Level below)
    {
        ref readonly var filter = ref frame.Filters.UnsafeGetRefAt(item.Paint - 1);
        var (box, hasShare) = (TileBox.All, false);
        var hasSamples = item.IsSeamless && !entry.IsWhole;
        if (hasSamples ? !TryGetSamples(frame, entry, item, column, left, top, out box, out hasShare) : !entry.IsWhole && !TryGetCoverage(frame, entry, item, column, left, top, out box))
        {
            return;
        }
        var replaces = item.BlendMode == BlendMode.Source;
        below.IsOpaque &= !replaces;
        if (filter.Blur > 0)
        {
            BlurKernels.ReadCell(frame.Blurs[filter.Blur - 1], left - frame.Way.Width, top - frame.Way.Height, box, _colors);
        }
        else if (entry.IsWhole && !below.HasPixels)
        {
            below.Color = LayerKernels.ApplyFilter(filter, below.Color, frame.IsClipped);
            return;
        }
        else
        {
            below.GetPixels().CopyTo(_colors);
        }
        if (filter.HasColors)
        {
            LayerKernels.ApplyFilter(filter, _colors, box, frame.IsClipped);
        }
        if (item.HasPattern)
        {
            GradientKernels.AddPattern(_colors, box, left, top, frame.Paints.Target);
        }
        if (replaces)
        {
            LayerKernels.Blend(BlendMode.Source, below.GetPixels(), entry.IsWhole ? default : _coverage, _colors, box, frame.IsClipped);
        }
        else if (hasSamples)
        {
            below.BlendSamples(_samples, hasShare ? _coverage : default, default, _colors, box);
        }
        else if (entry.IsWhole)
        {
            TileBlendKernels.Blend(below.GetPixels(), _colors, below.IsOpaque);
        }
        else
        {
            TileBlendKernels.Blend(below.GetPixels(), _coverage, _colors, box, below.IsOpaque);
        }
    }

    private bool TryGetCoverage(CellFrame frame, in Entry entry, in CellItem item, int column, int left, int top, out TileBox box)
    {
        box = entry.Tile == WholeCell ? TileBox.All : GetCoverage(frame, item, entry.Tile, left, top);
        return !entry.IsCut || _clipper.TryCut(item, entry.Tile, column, _coverage, _colors, ref box);
    }

    // The pixels of a cell, or of a layer in it.
    private sealed class Level(float[] cell)
    {
        private SampledCell? _samples;

        /// <summary>The color of all pixels, as long as <see cref="HasPixels"/> is <c>false</c>.</summary>
        public Vector4 Color;

        public bool HasPixels;

        /// <summary>Whether all pixels are opaque. Then the alpha of <see cref="Color"/> can be almost 1.</summary>
        public bool IsOpaque;

        /// <summary>Whether an item can cover some of the samples of a pixel.</summary>
        public bool IsSeamless;

        /// <summary>Gets whether a pixel has samples with colors of their own.</summary>
        public bool HasSamples => IsSeamless && _samples!.HasSamples;

        /// <summary>Gets the memory for samples, if a layer needs it here.</summary>
        public void PrepareSamples() => _samples ??= new();

        public void Begin(Vector4 color, bool isOpaque, bool isSeamless)
        {
            Color = isOpaque ? color with { W = 1 } : color;
            (HasPixels, IsOpaque, IsSeamless) = (false, isOpaque, isSeamless);
            if (isSeamless)
            {
                _samples!.Clear();
            }
        }

        /// <summary>Leaves the premultiplied colors over black, with alpha one for the next draw.</summary>
        public void MakeOpaque()
        {
            IsOpaque = true;
            Color.W = 1;
            if (HasPixels)
            {
                for (var x = 0; x < TileSize; x++)
                {
                    cell.AsSpan((x * 4 + 3) * TileSize, TileSize).Fill(1);
                }
            }
        }

        /// <summary>Gets the pixels. If some have samples, they get the mean of them.</summary>
        public Span<float> GetPixels()
        {
            if (!HasPixels)
            {
                HasPixels = true;
                TileBlendKernels.Fill(cell, Color);
            }
            ResolveSamples();
            return cell;
        }

        /// <summary>Gives the pixels that have samples the mean of them.</summary>
        public void ResolveSamples()
        {
            if (HasSamples)
            {
                _samples!.Resolve(cell);
            }
        }

        /// <summary>Draws over the samples of some pixels, as <see cref="SampledCell"/> says.</summary>
        public void BlendSamples(ReadOnlySpan<ushort> masks, ReadOnlySpan<float> share, Vector4 color, ReadOnlySpan<float> colors, TileBox box)
            => _samples!.Blend(HasSamples ? cell : GetPixels(), masks, share, color, colors, box, IsOpaque);
    }
}
