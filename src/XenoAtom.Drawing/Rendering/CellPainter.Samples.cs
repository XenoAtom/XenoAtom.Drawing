// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

// The seamless layers. An item gives its color to the samples of a pixel that it covers, and not a share of it to the whole pixel.
internal sealed partial class CellPainter
{
    // For each pixel of a cell, the samples that an item covers.
    private readonly ushort[] _samples = new ushort[CellSamples.PixelCount];

    private void DrawSamples(CellFrame frame, in Entry entry, in CellItem item, int column, int left, int top, Level level)
    {
        if (!TryGetSamples(frame, entry, item, column, left, top, out var box, out var hasShare))
        {
            return;
        }
        if (item.Paint != 0)
        {
            ComputeColors(frame, item, left, top, box, _colors);
        }
        level.BlendSamples(_samples, hasShare ? _coverage : default, item.Color, item.Paint == 0 ? default : _colors, box);
    }

    // Finds the samples that can be seen of an item. Small text, and tiles with very many edges, only have a coverage. This is a share of all samples of a
    // pixel, and nothing covers a sample partly otherwise.
    private bool TryGetSamples(CellFrame frame, in Entry entry, in CellItem item, int column, int left, int top, out TileBox box, out bool hasShare)
    {
        (box, hasShare) = (TileBox.All, false);
        var samples = _samples.AsSpan();
        if (entry.Tile == WholeCell)
        {
            samples.Fill(CellSamples.All);
        }
        else if (item.Kind == CellItemKind.Tiles && (frame.Batch.GetResult(item.Index).Tiles[entry.Tile].Flags & TileFlags.HasCoverage) == 0)
        {
            var result = frame.Batch.GetResult(item.Index);
            ref readonly var tile = ref result.Tiles[entry.Tile];
            box = tile.Box;
            CellSamples.GetMasks(tile, result.Edges.Slice(tile.FirstEdge - result.FirstEdge, tile.EdgeCount), item.FillRule, isSmaller: false, samples, widen: !item.HasNoWidening);
        }
        else if (item.Kind is CellItemKind.Tiles or CellItemKind.Glyph)
        {
            samples.Fill(CellSamples.All);
            hasShare = true;
            box = GetCoverage(frame, item, entry.Tile, left, top);
            if (item.IsText && frame.TextWeight > 0)
            {
                ApplyWeight(frame, item, left, top, box);
            }
        }
        else if (item.Kind == CellItemKind.Shape)
        {
            box = GetBox(item.Pixels, left, top);
            CellSamples.GetMasks(frame.Shapes.UnsafeGetRefAt(item.Index), left, top, box, _coverage, samples);
        }
        else
        {
            box = GetBox(item.Pixels, left, top);
            CellSamples.GetMasks(frame.Rects[item.Index], left, top, samples);
        }
        return !entry.IsCut || _clipper.TryCutSamples(item.Clip, column, samples, _coverage, ref hasShare, ref box);
    }
}
