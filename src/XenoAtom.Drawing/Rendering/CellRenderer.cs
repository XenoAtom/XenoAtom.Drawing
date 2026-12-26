// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>
/// Draws a picture into cells: at once, or in parts if this needs too much memory. This does not change the pixels, as long as one cell alone does not need
/// too much. A <see cref="CellFrame"/> has another one for the blurred layers in it.
/// </summary>
internal sealed class CellRenderer
{
    private const int TileSize = TileBuilder.TileSize;

    // A part that is longer than this is divided more often because of its blurs. The plan of a blur expects that.
    private const int LargeLength = CellFrameOptions.MaxLengthOfView;

    private readonly CellShared _shared;
    private readonly CellPainter _painter;

    // The parts of the target that are not drawn yet. The last one is the next.
    private UnsafeList<Rect32> _parts = new();
    private UnsafeList<FilterStep> _steps = new();

    /// <summary>Creates a renderer.</summary>
    /// <param name="limits">How much memory it can take.</param>
    public CellRenderer(CellLimits limits) : this(limits, new(limits))
    {
    }

    /// <summary>Creates a renderer for the blurred layers in a frame.</summary>
    /// <param name="limits">How much memory it can take.</param>
    /// <param name="shared">What the frame shares with it.</param>
    public CellRenderer(CellLimits limits, CellShared shared)
    {
        _shared = shared;
        _painter = new(limits.Entries);
        Frame = new(limits, shared);
    }

    /// <summary>Gets the frame, with the part that is drawn now.</summary>
    public CellFrame Frame { get; }

    /// <summary>Draws some pixels.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="pixels">The pixels that are needed, a part of <see cref="CellFrameOptions.Visible"/>. There is at least one.</param>
    /// <param name="target">What gets the cells. It leaves out the pixels of them that are not needed.</param>
    /// <returns>Whether there was something to draw. A cell in which nothing is drawn still gets the background.</returns>
    public bool Draw(in PictureContent content, in CellFrameOptions options, Rect32 pixels, in CellTarget target)
    {
        _parts.Clear();
        _parts.Add(CellFrame.GetCells(pixels, options.Visible));
        return DrawParts(content, options, target);
    }

    /// <summary>Draws an area for which <see cref="TryBuild"/> has not found enough memory.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="view">The area, as it was there.</param>
    /// <param name="target">What gets the cells. It leaves out the pixels of them that are not needed.</param>
    public void DrawHalves(in PictureContent content, in CellFrameOptions options, Rect32 view, in CellTarget target)
    {
        _parts.Clear();
        AddHalves(view);
        DrawParts(content, options, target);
    }

    // Draws parts of whole cells. All of them begin here, so they also have the same stack.
    private bool DrawParts(in PictureContent content, in CellFrameOptions options, in CellTarget target)
    {
        var hasItems = false;
        while (_parts.Count > 0)
        {
            var view = _parts.RemoveLast();
            if (TryBuild(content, options, view))
            {
                if (Frame.Items.Count > 0 || target.Background is not null)
                {
                    hasItems |= Frame.Items.Count > 0;
                    DrawRows(target);
                }
            }
            else
            {
                AddHalves(view);
            }
        }
        return hasItems;
    }

    // Fewer rows are always less memory, except if there are too many shapes: a million lines from the top to the bottom are in each row.
    private void AddHalves(Rect32 view)
    {
        _ = Frame.LacksMemory && IsLarge(view) ? _shared.LargeDivisionsLeft-- : _shared.DivisionsLeft--;
        var (first, second) = Halve(view, isBeside: view.Height <= TileSize || (Frame.IsFull && view.Width > view.Height));
        _parts.Add(second);
        _parts.Add(first);
    }

    // Whether an area can be divided because of its blurs, also if it could not because of the rest.
    private bool IsLarge(Rect32 view) => Math.Max(view.Width, view.Height) > LargeLength && _shared.LargeDivisionsLeft > 0;

    /// <summary>Gets two parts with whole cells, beside each other or one below the other.</summary>
    /// <param name="area">What to divide. It has more than one cell in this direction.</param>
    /// <param name="isBeside">Whether the parts are beside each other.</param>
    public static (Rect32 First, Rect32 Second) Halve(Rect32 area, bool isBeside)
    {
        if (isBeside)
        {
            var column = area.Left + (area.Width / 2 + TileSize - 1) / TileSize * TileSize;
            return (new(area.Left, area.Top, column, area.Bottom), new(column, area.Top, area.Right, area.Bottom));
        }
        var row = area.Top + (area.Height / 2 + TileSize - 1) / TileSize * TileSize;
        return (new(area.Left, area.Top, area.Right, row), new(area.Left, row, area.Right, area.Bottom));
    }

    /// <summary>
    /// Builds the frame for an area. One cell is always drawn, and so is each part that cannot be divided any more. What needs more memory than there can be is
    /// left out in it.
    /// </summary>
    /// <param name="content">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="view">The area: whole cells, except at the right and the lower side of <see cref="CellFrameOptions.Visible"/>.</param>
    /// <returns>Whether <see cref="DrawRows"/> can draw it. Otherwise, it has to be divided.</returns>
    public bool TryBuild(in PictureContent content, in CellFrameOptions options, Rect32 view)
    {
        var isLimited = _shared.DivisionsLeft <= 0 || (view.Width <= TileSize && view.Height <= TileSize);
        return Frame.TryBuild(content, options, view, isLimited) && !(Frame.LacksMemory && IsLarge(view)) && TryDrawBackdrops(isLimited && !IsLarge(view));
    }

    // Draws what is below the blurred backdrops, and blurs it. The first one comes first, because the others can read it.
    private bool TryDrawBackdrops(bool isLimited)
    {
        foreach (ref readonly var backdrop in Frame.Backdrops.AsSpan())
        {
            if (backdrop.FirstRowBelow < 0)
            {
                continue; // There was no place for its rows
            }
            _steps.Clear();
            backdrop.AddSteps(Frame.Way, ref _steps);
            var surface = _shared.Surfaces.TryRent(_steps[_steps.Count - 1].Pixels);
            if (surface is not null)
            {
                _painter.DrawBelow(Frame, backdrop, new(surface, Frame.Way));
                surface = _shared.TryBlur(_steps.AsSpan(), surface);
            }
            Frame.Blurs.UnsafeGetRefAt(backdrop.Blur).Surface = surface;
            if (surface is null)
            {
                Frame.LacksMemory = true;
                if (!isLimited)
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>Draws the rows of cells of the frame that <see cref="TryBuild"/> has built.</summary>
    /// <param name="target">What gets them.</param>
    public void DrawRows(in CellTarget target)
    {
        for (var row = Frame.Cells.Top; row < Frame.Cells.Bottom; row++)
        {
            _painter.DrawRow(Frame, row, target);
        }
    }
}
