// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A blurred <see cref="Backdrop"/>, or the <see cref="LayerOptions.BackdropFilter"/> of a layer.</summary>
internal struct CellBackdrop
{
    /// <summary>The pixels that it changes. If only a part of a frame is drawn, the ones that this part needs.</summary>
    public Rect32 Pixels;

    /// <summary>The pixels that it can read. Beyond them, the ones at the edge are repeated.</summary>
    public Rect32 Cut;

    /// <summary>Without a graph, how far it blurs them from left to right and from top to bottom, in pixels.</summary>
    public BlurEllipse Ellipse;

    /// <summary>Whether it has a graph, which is a <see cref="LayerOptions.BackdropFilter"/>.</summary>
    public bool HasGraph;

    /// <summary>With a graph, the picture that has its numbers, or null if they are in the content that the frame draws.</summary>
    public Picture? Owner;

    /// <summary>The index of its numbers there.</summary>
    public int Shape;

    /// <summary>Moves the numbers of the graph to the pixels in which it begins.</summary>
    public Matrix3x2F64 Matrix;

    /// <summary>All that the graph can see, in these pixels.</summary>
    public Rect32 Area;

    /// <summary>For a layer that has steps too, how often the columns and the rows of its content are halved, and how far its steps read.</summary>
    public (int X, int Y) Halvings;

    /// <inheritdoc cref="Halvings"/>
    public Size32 Reach;

    /// <summary>What can be visible of what shows the result, in the pixels in which the graph begins. For such a layer, this is its content.</summary>
    public FilterView View;

    /// <summary>For such a layer, its index in the list of layers that wait for their backdrops, or -1.</summary>
    public int WaitingLayer;

    /// <summary>With a graph, the index of the first picture of its steps in the list of their pixels.</summary>
    public int FirstPicture;

    /// <summary>The pixels that it reads.</summary>
    public Rect32 Source;

    /// <summary>How many pixels all surfaces can have while it is drawn: see <see cref="LightSurfaces.MaxUsedPixels"/>.</summary>
    public long MaxUsedPixels;

    /// <summary>The index of its picture in <see cref="CellFrame.Blurs"/>.</summary>
    public int Blur;

    /// <summary>The index of the item that shows it.</summary>
    public int Item;

    /// <summary>Whether it belongs to a layer. Then this item is the first one in the layer, and it reads what is below that.</summary>
    public bool IsOfLayer;

    /// <summary>How many layers are around what it reads. This is only what is in the innermost one of them.</summary>
    public int LayerCount;

    /// <summary>Whether this layer has samples.</summary>
    public bool IsInSeamlessLayer;

    /// <summary>
    /// The innermost layer with <see cref="LayerOptions.IsOpenToBackdrops"/> that it also sees over that: the index in <see cref="CellFrame.LayersOpenToBackdrops"/>
    /// and 1, or 0 for none.
    /// </summary>
    public int OpenLayer;

    /// <summary>
    /// The index in <see cref="CellFrame.RowsBelow"/> for the first row of cells of <see cref="Source"/>, or -1 if there was no place for its rows.
    /// </summary>
    public int FirstRowBelow;
}

// What reads the pixels below it. These are in the frame itself: the painter draws them when all rows are there, and then the backdrop gets its picture. If the
// layer of a backdrop has a blur or a graph itself, its content cannot be drawn before that.
internal sealed partial class CellFrame
{
    // How far a backdrop is read if this is not known: farther than a frame can be.
    private const int MaxReach = 1 << 29;

    // Into how many parts the rows and the columns of the frame are divided for the depth of its backdrops.
    private const int PartsPerSide = 16;

    // How many backdrops with a graph are over each other in each of these parts. They are of the complete frame, also the ones below an opaque rectangle: only
    // the walk that draws leaves them out, and both walks must have the same backdrops.
    private readonly int[] _backdropDepths = new int[PartsPerSide * PartsPerSide];
    private bool _hasBackdropDepths;

    // What is below the layer that comes next, if this one has a backdrop.
    private CellBackdrop? _below;

    // The innermost open layer around the next item, as CellBackdrop.OpenLayer, and what is below the outermost one.
    private int _openLayer;
    private (Rect32 Cut, int LayerCount, bool IsSeamless) _belowOpenLayers;

    // All backdrops of the frame that need a picture, in their order. Only the ones that this part of it needs still have pixels.
    private UnsafeList<CellBackdrop> _allBackdrops = new();
    private BackdropWalk _backdropWalk;
    private int _backdropCount;

    // For how many pixels the pictures of the backdrops count that stay until this part of the frame is drawn.
    private long _pixelsOfBackdrops;

    // The layers with steps whose content shows a backdrop.
    private UnsafeList<WaitingLayer> _waitingLayers = new();

    /// <summary>The backdrops of the items that need a picture.</summary>
    public UnsafeList<CellBackdrop> Backdrops = new();

    /// <summary>The layers whose backdrops also see what is below: the item that ends each one, and the one around it as <see cref="CellBackdrop.OpenLayer"/>.</summary>
    public UnsafeList<(int End, int Outer)> LayersOpenToBackdrops = new();

    /// <summary>For each row of cells that a backdrop reads, the topmost item below it in <see cref="RowItems"/>, or -1.</summary>
    public UnsafeList<int> RowsBelow = new();

    /// <summary>Gets or sets the picture for the backdrop of the layer whose content is the frame. The caller keeps it.</summary>
    public CellBlur PictureBelow { get; set; }

    private enum BackdropWalk
    {
        // The whole frame is drawn, or there are too many backdrops, or none reads pixels beside its own. So each one has all of its pixels.
        None,

        // This walk only finds the backdrops.
        Find,

        // It has found them.
        Known,
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdrop(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var filter = content.GetBackdrop(command.Shape);
        if (filter == default || !TryGetPixelsOfBackdrop(content, command, transform, clip, out var pixels))
        {
            return;
        }
        if (filter.HasGraph)
        {
            AddBackdropWithGraph(content, command, GetBelow(transform), pixels, clip);
            return;
        }
        var (isBlurred, hasPicture) = (filter.Deviation > 0, filter.Deviation > 0 || _openLayer > 0); // Without one, it changes the pixels of its layer
        var backdrop = GetBelow(transform);
        (backdrop.Pixels, backdrop.Ellipse) = (pixels, BlurEllipse.Create(filter.Deviation, transform));
        if ((hasPicture && !TryGetNeededPixels(ref backdrop, content, default)) || !backdrop.Pixels.IntersectsWith(_view) || !HasPlace())
        {
            return;
        }
        var colors = CreateFilter(content, filter);
        AddBackdropItem(BlendMode.Source, isBlurred && HasPattern(BlendMode.Source), isOfLayer: false, hasPicture ? AddPicture(backdrop, content, colors) : colors, pixels, hasPicture ? backdrop.Pixels : pixels, clip);
    }

    // The first thing in a layer with a backdrop.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdropOfLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var below = _below;
        _below = null;
        if (!TryGetPixelsOfBackdrop(content, command, transform, clip, out var pixels))
        {
            return;
        }
        if (below is { } backdrop)
        {
            backdrop.IsOfLayer = true;
            AddBackdropWithGraph(content, command, backdrop, pixels, clip);
        }
        else if (PictureBelow.Surface is not null && pixels.IntersectsWith(_view) && HasPlace())
        {
            // The frame is the content of the layer.
            Blurs.Add(PictureBelow);
            AddBackdropItem(BlendMode.SourceOver, hasPattern: false, isOfLayer: true, new() { Blur = Blurs.Count }, pixels, pixels, clip);
        }
    }

    // The result is drawn over what is there. In a layer, this is nothing. Without one, it is what the backdrop has read, which is the same picture in the end.
    private void AddBackdropWithGraph(in PictureContent content, in PictureCommand command, CellBackdrop backdrop, Rect32 pixels, int clip)
    {
        SetGraph(ref backdrop, content, command, pixels);
        if (TryGetNeededPixels(ref backdrop, content, PlaneTarget) && HasPlace())
        {
            var filter = AddPicture(backdrop, content, default);
            AddBackdropItem(BlendMode.SourceOver, _plan!.HasBlur && HasPattern(BlendMode.SourceOver), backdrop.IsOfLayer, filter, pixels, backdrop.Pixels, clip);
        }
    }

    // All pixels of a backdrop decide what its clip does, but its picture only has the ones that are needed.
    private void AddBackdropItem(BlendMode mode, bool hasPattern, bool isOfLayer, in CellFilter filter, Rect32 pixels, Rect32 needed, int clip)
    {
        HasBackdrops = true;
        AddWholePixels(new() { Kind = CellItemKind.Backdrop, Color = new(0, 0, 0, 1), BlendMode = mode, HasPattern = hasPattern, IsSeamless = isOfLayer && _isSeamless }, pixels, pixels, filter, clip);
        ref var added = ref Items.UnsafeGetRefAt(Items.Count - 1);
        added.Pixels = Rect32.Intersect(added.Pixels, needed);
    }

    // The first cell of a picture that is blurred can begin before its pixels. A backdrop there would have nothing to read, and nobody sees it.
    private bool TryGetPixelsOfBackdrop(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip, out Rect32 pixels)
    {
        var bounds = RectF64.Intersect(transform.TransformBounds(content.GetRect(command.Shape)), Clips[clip].Rect);
        pixels = bounds.IsEmpty ? default : Rect32.Intersect(Rect32.Intersect(bounds.RoundOut(), Clips[clip].Pixels), _cut);
        return !pixels.IsEmpty;
    }

    // What something can read that is drawn next.
    private CellBackdrop GetBelow(in Matrix3x2F64 transform)
    {
        var (cut, layerCount, isSeamless) = _openLayer > 0 ? _belowOpenLayers : (_cut, _layerCount, _isSeamless);
        return new()
        {
            Cut = cut, LayerCount = layerCount, IsInSeamlessLayer = isSeamless, OpenLayer = _openLayer, WaitingLayer = -1, FirstRowBelow = -1,
            Matrix = transform * Matrix3x2F64.CreateTranslation(-_options.Way.Width, -_options.Way.Height), View = _options.Blurs.View,
            MaxUsedPixels = _shared.Surfaces.MaxUsedPixels,
        };
    }

    // Draws what is in an open layer. Its end is not known yet.
    private void AddContentOfOpenLayer(in PictureContent content, bool isSeamless, bool isLeftOut, in Matrix3x2F64 transform, int clip, Rect32 pixels)
    {
        var outer = (_openLayer, _belowOpenLayers);
        _belowOpenLayers = _openLayer > 0 ? _belowOpenLayers : (_cut, _layerCount, _isSeamless);
        LayersOpenToBackdrops.Add((-1, _openLayer));
        _openLayer = LayersOpenToBackdrops.Count;
        AddContent(content, isSeamless, isLeftOut, transform, clip, pixels);
        (_openLayer, _belowOpenLayers) = outer;
    }

    private static void SetGraph(ref CellBackdrop backdrop, in PictureContent content, in PictureCommand command, Rect32 pixels)
    {
        (backdrop.HasGraph, backdrop.Owner, backdrop.Shape, backdrop.Pixels) = (true, content.Owner, command.Shape, pixels);
        backdrop.Area = FilterPlan.GetAreaOfBackdrop(backdrop.Matrix.TransformBounds(content.GetRect(command.Shape)));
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
        AddAll(content, view, isLeftOut: true);
        if (_backdropWalk == BackdropWalk.None)
        {
            return visible;
        }
        FindNeededPixels(content, ref view, isKept: true);
        _backdropWalk = BackdropWalk.Known;
        return view;
    }

    // Adds what all backdrops read to the pixels that are needed. If they are kept, each backdrop then only has the ones that are needed. Returns how many pixels all
    // backdrops change, and how many pixels of surfaces are missing for their pictures. Without other surfaces, 0 or less means that they have a place.
    private (long Changed, long Missing) FindNeededPixels(in PictureContent content, ref Rect32 view, bool isKept)
    {
        var (changed, missing) = (0L, long.MinValue / 2);
        for (var i = _allBackdrops.Count - 1; i >= 0; i--)
        {
            ref var backdrop = ref _allBackdrops.UnsafeGetRefAt(i);
            var pixels = backdrop.Pixels;
            backdrop.Pixels = Rect32.Intersect(pixels, view);
            if (!backdrop.Pixels.IsEmpty)
            {
                var (most, last) = TryFindSource(backdrop, content, out var source) ? CountPictures(backdrop, source) : default;
                missing = Math.Max(most - backdrop.MaxUsedPixels, last + missing); // The next ones need theirs beside the last picture of this one
                changed += (long)backdrop.Pixels.Width * backdrop.Pixels.Height;
                view = source.IsEmpty ? view : Rect32.Union(view, GetCells(source, _options.Visible));
            }
            backdrop.Pixels = isKept ? backdrop.Pixels : pixels;
        }
        return (changed, missing);
    }

    /// <summary>
    /// Finds out if it helps to divide a view without enough surfaces for its backdrops. The part of the frame that was built is gone then. Each half needs all that its
    /// backdrops read. If many are above each other, this is nearly everything, and each division would draw all of it again.
    /// </summary>
    /// <param name="content">What was built.</param>
    /// <param name="view">Its view.</param>
    /// <param name="first">The first half of the view.</param>
    /// <param name="second">The second half.</param>
    /// <returns>Whether both halves have enough surfaces, or their backdrops change clearly fewer pixels.</returns>
    public bool HelpsToDivide(in PictureContent content, Rect32 view, Rect32 first, Rect32 second)
    {
        var used = _shared.Surfaces.UsedPixels;
        _backdropWalk = BackdropWalk.Find;
        AddAll(content, view, isLeftOut: true);
        var isKnown = _backdropWalk != BackdropWalk.None;
        _backdropWalk = BackdropWalk.None;
        if (!isKnown)
        {
            return false; // Too many of them. Then each half needs everything
        }
        var (all, one, other) = (FindNeededPixels(content, ref view, isKept: false), FindNeededPixels(content, ref first, isKept: false), FindNeededPixels(content, ref second, isKept: false));
        return used + Math.Max(one.Missing, other.Missing) <= 0 || one.Changed + other.Changed < all.Changed + all.Changed / 2;
    }

    // Counts the pictures of a backdrop like LightSurfaces, after TryFindSource: the most that are in use together, at least, and the last one.
    private (long Most, long Last) CountPictures(in CellBackdrop backdrop, Rect32 source)
    {
        var most = (long)source.Width * source.Height > _shared.Surfaces.MaxPixelsOfOne ? long.MaxValue / 2 : LightSurfaces.GetCount(source);
        if (backdrop.HasGraph)
        {
            var result = LightSurfaces.GetCount(_plan!.LastStep.Pixels);
            return (Math.Max(most, result), result);
        }
        var last = most;
        for (var i = _steps.Count - 2; i >= 0; i--)
        {
            ref readonly var step = ref _steps.UnsafeGetRefAt(i);
            if (step.Kind != FilterStepKind.Copy)
            {
                var next = LightSurfaces.GetCount(step.Pixels);
                (most, last) = (Math.Max(most, last + next), next);
            }
        }
        return (most, last);
    }

    // Finds the steps of a backdrop, and the pixels that they read, which can be none. Returns false if nobody sees something of it. The content is only used if it
    // has no other owner.
    private bool TryFindSource(in CellBackdrop backdrop, in PictureContent content, out Rect32 source)
    {
        var way = _options.Way;
        var back = new Size32(-way.Width, -way.Height);
        if (!backdrop.HasGraph)
        {
            _steps.Clear();
            BlurPlan.AddStepsOfBackdrop(backdrop.Pixels.Offset(back), backdrop.Ellipse, backdrop.Cut.Offset(back), ref _steps);
            source = _steps[_steps.Count - 1].Pixels.Offset(way);
            return true;
        }
        var owner = backdrop.Owner is null ? content : backdrop.Owner.Content;
        var graph = owner.GetFilterGraph(owner.GetBackdrop(backdrop.Shape), out var numbers);
        var (visible, reach) = (backdrop.Pixels.Offset(back), backdrop.Reach);
        visible = Rect32.Intersect(new(visible.Left - reach.Width, visible.Top - reach.Height, visible.Right + reach.Width, visible.Bottom + reach.Height), backdrop.View.Pixels);
        _plan ??= new();
        var limits = _options.Blurs with { View = backdrop.View };
        var isVisible = _plan.TryBuildBackdrop(graph, numbers, backdrop.Area, backdrop.Cut.Offset(back), visible, backdrop.Halvings, backdrop.Matrix, limits, _options.BlendSpace, _options.IsClipped);
        source = isVisible && _plan.ReadsContent ? _plan.Passes[0].Step.Pixels.Offset(way) : default;
        return isVisible;
    }

    private static FilterGraph GetGraph(in CellBackdrop backdrop, in PictureContent content)
    {
        var owner = backdrop.Owner is null ? content : backdrop.Owner.Content;
        return owner.GetFilterGraph(owner.GetBackdrop(backdrop.Shape), out _);
    }

    // The same as the one of a layer, for the pictures of the steps. The target is the one for the layer around the backdrop.
    private static RectF64 GetPlaneTarget(in CellBackdrop backdrop, in PictureContent content, RectF64 target)
    {
        var owner = backdrop.Owner is null ? content : backdrop.Owner.Content;
        var graph = owner.GetFilterGraph(owner.GetBackdrop(backdrop.Shape), out var numbers);
        if ((graph.EffectsOfPictures & PictureEffects.HasPlanes) == 0)
        {
            return default;
        }
        var reach = FilterPlan.GetReachOfBackdrop(graph, numbers, backdrop.Matrix, backdrop.Matrix.TransformBounds(owner.GetRect(backdrop.Shape)));
        return target.Inflate(new InsetsF64(reach.Width, reach.Height));
    }

    // Finds the pixels of a backdrop that are needed, unless there is no room for what all of them read. Each walk comes here for the same backdrops.
    private bool TryGetNeededPixels(ref CellBackdrop backdrop, in PictureContent content, RectF64 planeTarget)
    {
        if (backdrop.HasGraph && !CanTakePixels())
        {
            return false;
        }
        var morePixels = TryFindSource(backdrop, content, out var source) && backdrop.HasGraph ? _plan!.MorePixels : 0;
        if (!TryTakePixels(source.IsEmpty ? backdrop.Pixels : source, morePixels, backdrop.HasGraph ? GetDepthOfBackdrops(backdrop.Pixels) : 0))
        {
            return false;
        }
        if (backdrop.HasGraph)
        {
            AddDepthOfBackdrop(backdrop.Pixels);
            backdrop.FirstPicture = _allPixelsOfPictures.Count;
            if (!TryCountPictures(GetGraph(backdrop, content), GetPlaneTarget(backdrop, content, planeTarget)))
            {
                return false;
            }
        }
        var index = _backdropCount++;
        if (_backdropWalk == BackdropWalk.Find)
        {
            if (index < _limits.Items)
            {
                _allBackdrops.Add(backdrop);
            }
            else
            {
                _backdropWalk = BackdropWalk.None;
            }
        }
        backdrop.Pixels = Rect32.Intersect(backdrop.Pixels, _backdropWalk == BackdropWalk.Known ? _allBackdrops[index].Pixels : _view);
        return _backdropWalk != BackdropWalk.Find && !backdrop.Pixels.IsEmpty;
    }

    // A graph never hides what is below it. So for each backdrop, all others below it are painted again, and a thousand on the same place would take minutes. This
    // is how many there are at most, in the parts of the frame that some pixels touch.
    private int GetDepthOfBackdrops(Rect32 pixels)
    {
        var depth = 0;
        var parts = GetParts(pixels);
        for (var y = parts.Top; y < parts.Bottom; y++)
        {
            foreach (var count in _backdropDepths.AsSpan(y * PartsPerSide + parts.Left, parts.Width))
            {
                depth = Math.Max(depth, count);
            }
        }
        return depth;
    }

    private void AddDepthOfBackdrop(Rect32 pixels)
    {
        var parts = GetParts(pixels);
        for (var y = parts.Top; y < parts.Bottom; y++)
        {
            foreach (ref var count in _backdropDepths.AsSpan(y * PartsPerSide + parts.Left, parts.Width))
            {
                count++;
            }
        }
        _hasBackdropDepths = true;
    }

    private Rect32 GetParts(Rect32 pixels)
    {
        var all = _options.Visible;
        pixels = Rect32.Intersect(pixels, all);
        if (pixels.IsEmpty)
        {
            return default;
        }
        var (width, height) = ((all.Width - 1) / PartsPerSide + 1, (all.Height - 1) / PartsPerSide + 1);
        return new((pixels.Left - all.Left) / width, (pixels.Top - all.Top) / height, (pixels.Right - 1 - all.Left) / width + 1, (pixels.Bottom - 1 - all.Top) / height + 1);
    }

    // Prepares the picture of a backdrop for the next item. Returns the filter that reads it.
    private CellFilter AddPicture(CellBackdrop backdrop, in PictureContent content, in CellFilter filter)
    {
        var (most, last) = TryFindSource(backdrop, content, out backdrop.Source) ? CountPictures(backdrop, backdrop.Source) : default;
        (backdrop.Blur, backdrop.Item) = (Blurs.Count, Items.Count);
        _reducedBy |= backdrop.HasGraph && _plan!.Halvings > 0 ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None;

        // It is better to know now that they have no place than after some of them are drawn. A layer that waits for a backdrop has another picture in the end.
        var hasRoom = _shared.Surfaces.UsedPixels + _pixelsOfBackdrops + most <= backdrop.MaxUsedPixels;
        (HasTooManyBackdrops, LacksMemory) = (HasTooManyBackdrops || !hasRoom, LacksMemory || !hasRoom);
        _pixelsOfBackdrops += hasRoom && backdrop.WaitingLayer < 0 ? last : 0;
        Backdrops.Add(backdrop);
        Blurs.Add(default);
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
            // Its own layer has begun, but only in the rows that this one touches.
            var top = GetTopItem(row);
            RowsBelow.Add(backdrop.IsOfLayer && top >= 0 && RowItems[top].Item == backdrop.Item - 1 ? RowItems[top].Next : top);
        }
        return true;
    }

    /// <summary>
    /// Draws what is below a backdrop, and changes it. The backdrops before this one have their pictures. If a layer waits for it, this draws the layer too.
    /// </summary>
    /// <param name="index">The index in <see cref="Backdrops"/>.</param>
    /// <param name="content">The content of the frame.</param>
    /// <param name="previous">The old pixels of the target, if a backdrop without a layer around it sees them.</param>
    /// <returns>Whether there was room for all pictures. Without room, the backdrop or the layer cannot be seen.</returns>
    public bool TryDrawBackdrop(int index, in PictureContent content, in CellTarget previous)
    {
        ref readonly var backdrop = ref Backdrops.UnsafeGetRefAt(index);
        if (backdrop.FirstRowBelow < 0)
        {
            return true; // There was no place for its rows
        }
        var maxPixels = _shared.Surfaces.MaxUsedPixels;
        _shared.Surfaces.MaxUsedPixels = backdrop.MaxUsedPixels;
        var hasRoom = TryDrawBelow(backdrop, index, content, previous, out var picture);
        if (backdrop.WaitingLayer >= 0)
        {
            hasRoom &= TryDrawWaitingLayer(backdrop, content, picture, out var layer);
            if (picture.Surface is not null)
            {
                _shared.Surfaces.Return(picture.Surface);
            }
            picture = layer;
        }
        Blurs.UnsafeGetRefAt(backdrop.Blur) = picture;
        (HasTooManyBackdrops, LacksMemory) = (HasTooManyBackdrops || !hasRoom, LacksMemory || !hasRoom);
        _shared.Surfaces.MaxUsedPixels = maxPixels;
        return hasRoom;
    }

    // There is no picture if nothing can be seen. Returns false if there is no room for one.
    private bool TryDrawBelow(in CellBackdrop backdrop, int index, in PictureContent content, in CellTarget previous, out CellBlur picture)
    {
        picture = default;
        if (!TryFindSource(backdrop, content, out var source))
        {
            return true;
        }
        var way = _options.Way;
        var surface = default(LightSurface);
        if (!source.IsEmpty)
        {
            surface = _shared.Surfaces.TryRent(source.Offset(new(-way.Width, -way.Height)));
            if (surface is null)
            {
                return false;
            }
            _shared.Rows.DrawBelow(this, index, backdrop.LayerCount == 0 && previous.ContinuesTarget ? new(surface, previous) : new(surface, way));
        }
        surface = backdrop.HasGraph ? TryDrawPasses(GetGraph(backdrop, content), surface, backdrop.FirstPicture) : _shared.TryBlur(_steps.AsSpan(), surface!);
        var last = backdrop.HasGraph ? _plan!.LastStep : _steps[0];
        (last.HalvingsX, last.HalvingsY) = (last.HalvingsX - backdrop.Halvings.X, last.HalvingsY - backdrop.Halvings.Y);
        picture = new(last, surface);
        return surface is not null;
    }

    // Draws a layer that has a backdrop and steps, for the item that shows it. Without room, the whole layer is left out: its mode would take one without pixels for
    // a transparent one.
    private bool TryDrawWaitingLayer(in CellBackdrop backdrop, in PictureContent content, in CellBlur below, out CellBlur picture)
    {
        ref readonly var waiting = ref _waitingLayers.UnsafeGetRefAt(backdrop.WaitingLayer);
        var (layer, back) = (waiting.Layer, new Size32(-_options.Way.Width, -_options.Way.Height));
        var seen = Rect32.Union(backdrop.Pixels, Rect32.Intersect(waiting.Area, _view));
        var owner = backdrop.Owner is null ? content : backdrop.Owner.Content;
        owner = owner.GetContent(owner.GetLayer(layer.Index));
        TryFindSteps(owner, layer, backdrop.Matrix, backdrop.Pixels.Offset(back), seen.Offset(back), out var first, out _);
        var hasRoom = TryDrawSteps(owner, layer, waiting.Options, first, waiting.FirstPicture, below, out picture);
        if (!hasRoom)
        {
            Items.UnsafeGetRefAt(backdrop.Item + 1).Pixels = default; // The end of the layer. The painter goes on below its start
        }
        else if (picture.Surface is null)
        {
            Items.UnsafeGetRefAt(backdrop.Item).Pixels = default; // It is empty, but its mode can still change what is below it
        }
        return hasRoom;
    }

    private void ClearBackdrops()
    {
        Backdrops.Clear();
        LayersOpenToBackdrops.Clear();
        RowsBelow.Clear();
        _waitingLayers.Clear();
        (_pixelsOfBackdrops, HasTooManyBackdrops) = (0, false);
    }

    // What the next walk begins with. The one that draws a part of a frame needs what the walk before it has found.
    private void ClearWalk()
    {
        if (_hasBackdropDepths)
        {
            _backdropDepths.AsSpan().Clear();
            _hasBackdropDepths = false;
        }
        if (_backdropWalk != BackdropWalk.Known)
        {
            _allBackdrops.Clear();
        }
    }

    /// <summary>
    /// A layer with steps, how its content is drawn as soon as there is a picture of what is below it, all pixels in the clip around it, and the index for the
    /// pictures of its steps.
    /// </summary>
    private readonly record struct WaitingLayer(CellLayer Layer, CellFrameOptions Options, Rect32 Area, int FirstPicture);
}
