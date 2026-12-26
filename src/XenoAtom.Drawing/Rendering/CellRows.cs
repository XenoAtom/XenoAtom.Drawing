// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws rows of cells. If there is enough to do, the thread pool helps.</summary>
/// <remarks>
/// A row only reads what is in its frame, and only changes its own pixels. So it does not matter which thread draws it, or when. The frames of blurred
/// layers in each other are drawn one after the other, so all of them share the painters.
/// </remarks>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
internal sealed unsafe class CellRows(int costPerHelper) : SharedWork(maxHelpers: 0, costPerHelper)
{
    // One for each thread.
    private CellPainter[] _painters = [new()];
    private CellFrame? _frame;
    private int _firstRow;

    // The backdrop whose pixels below are drawn, or -1 for the frame itself.
    private int _backdrop;

    // A span cannot be in a class, so this is the address of the CellTarget of the caller. It stays valid: a ref struct is always on a stack, which does not
    // move, and the caller waits there until all rows are done.
    private void* _target;

    /// <summary>Draws all rows of a frame, and returns when they are done.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="target">What gets the pixels.</param>
    public void Draw(CellFrame frame, in CellTarget target) => Draw(frame, -1, frame.Cells, frame.CostOfRows, target);

    /// <summary>Draws what a blurred backdrop reads, and returns when it is done. All blurred backdrops below this one have their pictures.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="backdrop">The index of the backdrop in <see cref="CellFrame.Backdrops"/>.</param>
    /// <param name="target">What gets the pixels of <see cref="CellBackdrop.Source"/>.</param>
    public void DrawBelow(CellFrame frame, int backdrop, in CellTarget target)
    {
        var cells = CellFrame.GetCellIndices(frame.Backdrops[backdrop].Source);
        Draw(frame, backdrop, cells, frame.CostOfRows * cells.Height / Math.Max(frame.Cells.Height, 1), target);
    }

    private void Draw(CellFrame frame, int backdrop, Rect32 cells, long cost, in CellTarget target)
    {
        var helperCount = GetHelperCount(cells.Height, cost);
        var first = _painters.Length;
        if (first <= helperCount)
        {
            Array.Resize(ref _painters, helperCount + 1);
            for (var i = first; i <= helperCount; i++)
            {
                _painters[i] = new();
            }
        }
        (_frame, _backdrop, _firstRow) = (frame, backdrop, cells.Top);
        _target = Unsafe.AsPointer(ref Unsafe.AsRef(in target));
        try
        {
            DoAll(cells.Height, helperCount);
        }
        finally
        {
            _frame = null;
            _target = null;
        }
    }

    /// <summary>Gets about how many bytes the lists of all threads have needed since the last call.</summary>
    public long TakeListSize()
    {
        var size = 0L;
        foreach (var painter in _painters)
        {
            size += painter.TakeListSize();
        }
        return size;
    }

    protected override void Work(int chunk, int worker)
    {
        ref readonly var target = ref Unsafe.AsRef<CellTarget>(_target);
        if (_backdrop < 0)
        {
            _painters[worker].DrawRow(_frame!, _firstRow + chunk, target);
        }
        else
        {
            _painters[worker].DrawRowBelow(_frame!, _frame!.Backdrops.UnsafeGetRefAt(_backdrop), _firstRow + chunk, target);
        }
    }
}
