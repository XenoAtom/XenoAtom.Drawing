// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A blurred <see cref="Backdrop"/>.</summary>
internal struct CellBackdrop
{
    /// <summary>The pixels that it changes. If only a part of a frame is drawn, the ones that this part needs.</summary>
    public Rect32 Pixels;

    /// <summary>The pixels that it can read. Beyond them, the ones at the edge are repeated.</summary>
    public Rect32 Cut;

    /// <summary>How far it blurs them from left to right and from top to bottom, in pixels.</summary>
    public BlurEllipse Ellipse;

    /// <summary>The pixels that it reads.</summary>
    public Rect32 Source;

    /// <summary>The index of its picture in <see cref="CellFrame.Blurs"/>.</summary>
    public int Blur;

    /// <summary>How many layers are around it. It only reads what is in the innermost one.</summary>
    public int LayerCount;

    /// <summary>Whether this layer has samples.</summary>
    public bool IsInSeamlessLayer;

    /// <summary>
    /// The index in <see cref="CellFrame.RowsBelow"/> for the first row of cells of <see cref="Source"/>, or -1 if there was no place for its rows.
    /// </summary>
    public int FirstRowBelow;

    /// <summary>Adds the steps of its blur, from the last one to the pixels that it reads.</summary>
    /// <param name="way">How far the pixels of the frame are from the ones in which the blur begins.</param>
    /// <param name="steps">The steps are added here.</param>
    public readonly void AddSteps(Size32 way, ref UnsafeList<FilterStep> steps)
    {
        var back = new Size32(-way.Width, -way.Height);
        BlurPlan.AddStepsOfBackdrop(Pixels.Offset(back), Ellipse, Cut.Offset(back), ref steps);
    }
}

// The blurs and the graphs of filters. The content of such a layer is drawn at once, by a renderer for it alone, and then it is changed. So the frame has a
// layer that only shows this picture. What a backdrop reads is in the frame itself: the painter draws it when all rows are there, and then the backdrop gets its picture.
internal sealed partial class CellFrame
{
    // How many pixels something takes that has no room.
    private const int PixelsWithoutRoom = 1 << 12;

    private UnsafeList<FilterStep> _steps = new();
    private FilterPlan? _plan;

    // Draws what is in the layers with steps, one after the other.
    private CellRenderer? _inner;

    // The pixels of the layer around the next item, or of the target.
    private Rect32 _cut;

    // All blurred backdrops of the frame, in their order. Only the ones that this part of it needs still have pixels.
    private UnsafeList<CellBackdrop> _allBackdrops = new();
    private BackdropWalk _backdropWalk;
    private int _backdropCount;

    /// <summary>The finished pictures of blurs.</summary>
    public UnsafeList<CellBlur> Blurs = new();

    /// <summary>The blurred backdrops of the items.</summary>
    public UnsafeList<CellBackdrop> Backdrops = new();

    /// <summary>For each row of cells that a backdrop reads, the topmost item below it in <see cref="RowItems"/>, or -1.</summary>
    public UnsafeList<int> RowsBelow = new();

    /// <summary>Gets or sets whether there was no place for the picture of a blur. In a smaller part of the frame, there can be one.</summary>
    public bool LacksMemory { get; set; }

    private enum BackdropWalk
    {
        // The whole frame is drawn, or there are too many backdrops. So each one has all of its pixels.
        None,

        // This walk only finds the backdrops.
        Find,

        // It has found them.
        Known,
    }

    // Finds which pixels are needed for some pixels of the target. A backdrop reads what is around its own pixels, and another one can be there.
    private Rect32 GetPixelsToBuild(in PictureContent content, Rect32 view)
    {
        _backdropWalk = BackdropWalk.None;
        var visible = _options.Visible;
        if (view == visible || _options.IsLeftOut || (content.Effects & PictureEffects.HasBlurredBackdrop) == 0)
        {
            return view;
        }
        _backdropWalk = BackdropWalk.Find;
        _allBackdrops.Clear();
        AddAll(content, view, isLeftOut: true);
        if (_backdropWalk == BackdropWalk.None)
        {
            return visible;
        }
        for (var i = _allBackdrops.Count - 1; i >= 0; i--)
        {
            ref var backdrop = ref _allBackdrops.UnsafeGetRefAt(i);
            backdrop.Pixels = Rect32.Intersect(backdrop.Pixels, view);
            if (!backdrop.Pixels.IsEmpty)
            {
                view = Rect32.Union(view, GetCells(GetSource(backdrop), visible));
            }
        }
        _backdropWalk = BackdropWalk.Known;
        return view;
    }

    private Rect32 GetSource(in CellBackdrop backdrop)
    {
        _steps.Clear();
        backdrop.AddSteps(_options.Way, ref _steps);
        return _steps[_steps.Count - 1].Pixels.Offset(_options.Way);
    }

    // Counts the pixels that a blur reads in a complete frame, so that each part of one leaves out the same ones.
    private bool TryTakePixels(Rect32 pixels)
    {
        var count = (long)pixels.Width * pixels.Height;
        if (count > _blurredPixelsLeft)
        {
            // It takes something all the same. So a million of them do not all look for their pixels, only to find no room for them.
            _blurredPixelsLeft -= Math.Min(_blurredPixelsLeft, PixelsWithoutRoom);
            AddLimit(RenderLimitKinds.LayerPixels);
            return false;
        }
        _blurredPixelsLeft -= count;
        return true;
    }

    // Whether a graph can still have room. This is known before its passes, which take longer to find than most other things in a frame.
    private bool CanTakePixels()
    {
        if (_blurredPixelsLeft > 0)
        {
            return true;
        }
        AddLimit(RenderLimitKinds.LayerPixels);
        return false;
    }

    // Finds the pixels of a blurred backdrop that are needed. Each walk comes here for the same ones.
    private bool TryGetNeededPixels(ref CellBackdrop backdrop)
    {
        if (!TryTakePixels(GetSource(backdrop)))
        {
            return false;
        }
        var index = _backdropCount++;
        if (_backdropWalk == BackdropWalk.Known)
        {
            backdrop.Pixels = _allBackdrops[index].Pixels;
        }
        else if (_backdropWalk == BackdropWalk.Find)
        {
            if (index < _limits.Items)
            {
                _allBackdrops.Add(backdrop);
            }
            else
            {
                _backdropWalk = BackdropWalk.None;
            }
            return false;
        }
        return !backdrop.Pixels.IsEmpty;
    }

    // Prepares the picture of a backdrop. Returns the filter that reads it.
    private CellFilter AddBlur(CellBackdrop backdrop, in CellFilter filter)
    {
        (backdrop.Source, backdrop.Blur, backdrop.LayerCount, backdrop.IsInSeamlessLayer, backdrop.FirstRowBelow) = (GetSource(backdrop), Blurs.Count, _layerCount, _isSeamless, -1);
        LacksMemory |= (long)backdrop.Source.Width * backdrop.Source.Height > _shared.Surfaces.MaxPixelsOfOne;
        Backdrops.Add(backdrop);
        Blurs.Add(new(_steps[0], null));
        return filter with { Blur = Blurs.Count };
    }

    // Remembers what is below a backdrop in the rows that it reads. Returns false if there are too many of them.
    private bool TryAddRowsBelow(ref CellBackdrop backdrop)
    {
        var cells = GetCellIndices(backdrop.Source);
        if (RowsBelow.Count > _limits.RowItems - cells.Height)
        {
            return false;
        }
        backdrop.FirstRowBelow = RowsBelow.Count;
        for (var row = cells.Top; row < cells.Bottom; row++)
        {
            RowsBelow.Add(GetTopItem(row));
        }
        return true;
    }

    // Draws what is in a layer and its steps, and adds an item that shows the last picture. Returns false if there is no room for it. Then the whole layer must
    // be left out: a mode such as DestinationIn would take a layer without pixels for a transparent one.
    private bool TryAddSteps(in PictureContent content, in CellLayer layer, bool isLeftOut, in Matrix3x2F64 transform, Rect32 pixels, out bool hasBlur)
    {
        // First all pixels of the layer: what is decided with them is the same in each part of a frame.
        var way = _options.Way;
        var back = new Size32(-way.Width, -way.Height);
        var matrix = transform * Matrix3x2F64.CreateTranslation(back.Width, back.Height);
        hasBlur = false;
        if (layer.Opacity < Paint.MinAlpha)
        {
            return true;
        }
        if (layer.Steps.HasGraph && !CanTakePixels())
        {
            return false;
        }
        if (!TryFindSteps(content, layer, matrix, pixels.Offset(back), out var first, out hasBlur))
        {
            hasBlur = false;
            return true;
        }
        var options = GetOptions(content, layer, matrix, transform, first);
        if (!TryTakePixels(options.Cut))
        {
            return false;
        }
        options.MaxBlurredPixels = _blurredPixelsLeft;
        var isGraph = layer.Steps.HasGraph;
        _reducedBy |= isGraph && _plan!.Halvings > 0 ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None;

        LightSurface? surface = null;
        var hasRoom = true;
        if (!isLeftOut && HasPlace() && TryFindSteps(content, layer, matrix, Rect32.Intersect(pixels, _view).Offset(back), out first, out _))
        {
            surface = _shared.Surfaces.TryRent(first.Pixels);
            hasRoom = surface is not null;
            LacksMemory |= !hasRoom;
        }

        // Without a picture, its commands and its clips still count.
        _inner ??= new(_limits.GetInner(), _shared);
        options.IsLeftOut = surface is null;
        _inner.Result = default;
        var hasContent = surface is null
            ? _inner.Draw(content, options, new(0, 0, 1, 1), default)
            : _inner.Draw(content, options, surface.Pixels.Offset(options.Way), new(surface, options.Way));
        (_commandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner.Frame._commandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
        (_itemLimits, _reducedBy) = (_itemLimits | _inner.Result.OmittedBy, _reducedBy | _inner.Result.ReducedBy);
        _inner.Frame.Clear(); // Its pictures can be used again
        if (surface is null)
        {
            return hasRoom;
        }
        if (!hasContent)
        {
            _shared.Surfaces.Return(surface);
            return true;
        }
        surface = isGraph ? _shared.TryDraw(_plan!, surface) : _shared.TryBlur(_steps.AsSpan(), surface);
        if (surface is null)
        {
            LacksMemory = true;
            return false;
        }
        _paints.Add(new GpuFilter { Flags = (uint)GpuPaintKind.FilteredLayer, Texture = (uint)Blurs.Count });
        Blurs.Add(new(isGraph ? _plan!.LastStep : _steps[0], surface));
        AddPixels(new() { Kind = CellItemKind.Rect, Color = new(0, 0, 0, 1), Paint = _paints.Paints.Length }, pixels, Everything);
        return true;
    }

    // Finds the steps for some pixels, and the first one, which is the content. Returns false if nothing can be seen.
    private bool TryFindSteps(in PictureContent content, in CellLayer layer, in Matrix3x2F64 matrix, Rect32 visible, out FilterStep first, out bool hasBlur)
    {
        var (bounds, hasMargin) = (matrix.TransformBounds(layer.InnerBounds), HasBackdrop(content));
        bool isVisible;
        if (layer.Steps.HasGraph)
        {
            _plan ??= new();
            var graph = content.GetFilterGraph(layer.Steps, out var numbers);
            isVisible = _plan.TryBuild(graph, numbers, bounds, hasMargin, visible, matrix, _options.Blurs, _options.IsEncoded, _options.IsClipped);
            _shared.AddListSize(_plan.ListSize);
            (first, hasBlur) = (_plan.FirstStep, _plan.HasBlur);
            return isVisible;
        }
        _steps.Clear();
        isVisible = BlurPlan.TryAddSteps(bounds, hasMargin, visible, BlurEllipse.Create(layer.Steps.Deviation, matrix), _options.Blurs, ref _steps);
        (first, hasBlur) = (isVisible ? _steps[_steps.Count - 1] : default, _steps.Count > 1);
        return isVisible;
    }

    // How the content of a layer with steps is drawn: into the pixels of the first one, which can be larger than the ones of the target.
    private CellFrameOptions GetOptions(in PictureContent content, in CellLayer layer, in Matrix3x2F64 matrix, in Matrix3x2F64 transform, in FilterStep step)
    {
        // It begins in the first cell. In the target, the smaller copies begin at the same pixels wherever the layer is.
        var all = step.Pixels;
        var way = new Size32(-(all.Left & -TileSize), -(all.Top & -TileSize));
        var (view, reach) = (_options.Blurs.View, content.GetReach(layer.Steps, layer.InnerBounds, transform));
        view = new(Halve(view.Width + 2 * reach.Width, step.HalvingsX), Halve(view.Height + 2 * reach.Height, step.HalvingsY));
        return _options with
        {
            Matrix = matrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -step.HalvingsX), Math.ScaleB(1, -step.HalvingsY)) * Matrix3x2F64.CreateTranslation(way.Width, way.Height),
            Visible = new(0, 0, all.Right + way.Width, all.Bottom + way.Height),
            Cut = all.Offset(way),
            Way = way,
            DitheredBits = 0, // Only the last target gets a pattern
            Text = _options.Text with { Look = _options.Text.Look with { Order = SubpixelOrder.None } },
            SeamlessBounds = layer.IsSeamless ? layer.InnerBounds : null,
            Blurs = _options.Blurs with { View = view },
            MaxCommands = _commandsLeft,
            MaxClips = _clipsLeft,
            MaxLayers = _options.MaxLayers - _layerCount - (layer.IsSeamless ? 0 : 1), // The frame counts its seamless layer itself
        };

        static int Halve(int length, int halvings) => ((length - 1) >> halvings) + 1;
    }

    private static bool HasBackdrop(in PictureContent content) => (content.Effects & PictureEffects.HasBackdrop) != 0;

    private void ClearBlurs()
    {
        foreach (ref readonly var blur in Blurs.AsSpan())
        {
            if (blur.Surface is { } surface)
            {
                _shared.Surfaces.Return(surface);
            }
        }
        Blurs.Clear();
        Backdrops.Clear();
        RowsBelow.Clear();
        LacksMemory = false;
    }
}
