// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// The clips in a seamless layer. A sample is visible or not, so what all shapes of a clip leave is the same for each item in it.
internal sealed partial class CellClipper
{
    // The samples of the pixels of a cell that a clip shows, and what it multiplies them with if a path only has a coverage.
    private readonly ushort[] _visibleSamples = new ushort[CellSamples.PixelCount];
    private readonly float[] _visibleShare = new float[PixelCount];
    private bool _hasVisibleShare;
    private int _clipOfSamples;
    private int _columnOfSamples;

    /// <summary>Removes the samples of an item that its clip hides, in a cell of which the clip shows only some.</summary>
    /// <param name="clip">The index of the clip.</param>
    /// <param name="column">The cell, from the first one of the row.</param>
    /// <param name="masks">The samples that the item covers.</param>
    /// <param name="share">What the colors of the pixels are multiplied by.</param>
    /// <param name="hasShare">Whether they are, and nobody has to fill <paramref name="share"/> otherwise.</param>
    /// <param name="box">The pixels that the item can touch. It gets the ones that can be seen of them.</param>
    /// <returns><c>false</c> if nothing can be seen.</returns>
    public bool TryCutSamples(int clip, int column, Span<ushort> masks, Span<float> share, ref bool hasShare, ref TileBox box)
    {
        var corner = new Point32((_firstColumn + column) * TileSize, _row * TileSize);
        if (!TryCut(_frame!.Clips.UnsafeGetRefAt(clip).Pixels, corner, ref box))
        {
            return false;
        }
        if (_clipOfSamples != clip || _columnOfSamples != column)
        {
            (_clipOfSamples, _columnOfSamples) = (clip, column);
            FindSamples(clip, column, corner);
        }
        CellSamples.Intersect(masks, _visibleSamples);
        if (_hasVisibleShare)
        {
            if (!hasShare)
            {
                share.Fill(1);
                hasShare = true;
            }
            TileBlendKernels.Multiply(share, _visibleShare, box);
        }
        return true;
    }

    [SkipLocalsInit]
    private void FindSamples(int clip, int column, Point32 corner)
    {
        ref var clips = ref _frame!.Clips;
        Span<ushort> masks = stackalloc ushort[CellSamples.PixelCount];
        CellSamples.GetMasks(clips[clip].Rect, corner.X, corner.Y, _visibleSamples);
        _hasVisibleShare = false;
        for (var i = clips[clip].Shape; i != 0; i = clips[i].Next)
        {
            ref readonly var state = ref clips.UnsafeGetRefAt(i);
            if (state.Kind == CellClipKind.Shape)
            {
                ref readonly var shape = ref _frame.ClipShapes.UnsafeGetRefAt(state.Index);
                if (shape.GetPart(corner.X, corner.Y) == CellPart.Some)
                {
                    CellSamples.GetMasks(shape, corner.X, corner.Y, TileBox.All, _share, masks);
                    CellSamples.Intersect(_visibleSamples, masks);
                }
                continue;
            }
            if (!TryGetTile(state, column, out var result, out var index))
            {
                continue; // It shows the whole cell
            }
            ref readonly var tile = ref result.Tiles[index];
            var fillRule = _frame.TileClips.UnsafeGetRefAt(state.Index).FillRule;
            if ((tile.Flags & TileFlags.HasCoverage) == 0)
            {
                CellSamples.GetMasks(tile, GetEdges(result, index), fillRule, isSmaller: state.IsOut, masks);
                CellSamples.Intersect(_visibleSamples, masks, state.IsOut);
                continue;
            }
            CellCoverage.Compute(tile, result.Edges, result.FirstEdge, fillRule, _share);
            if (state.IsOut)
            {
                TileBlendKernels.Invert(_share);
            }
            if (_hasVisibleShare)
            {
                TileBlendKernels.Multiply(_visibleShare, _share, TileBox.All);
            }
            else
            {
                _share.CopyTo(_visibleShare, 0);
                _hasVisibleShare = true;
            }
        }
    }
}
