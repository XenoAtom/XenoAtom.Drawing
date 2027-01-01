// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// The blurs and the graphs of filters. The content of such a layer is drawn at once, by a renderer for it alone, and then it is changed. So the frame has a
// layer that only shows this picture.
internal sealed partial class CellFrame
{
    // So many pictures drawn over each other take as long as a blur.
    private const int CopiesPerBlur = 8;

    // How many pixels something takes that has no room.
    private const int PixelsWithoutRoom = 1 << 12;

    // Small independent blurred layers that can be rendered and blurred in parallel across worker threads.
    private const int MaxDeferredBlurPixels = 256 * 256;
    private const int MaxDeferredCommands = 16;

    private UnsafeList<FilterStep> _steps = new();
    private bool _canDeferBlurs;
    private UnsafeList<PendingBlur> _pendingBlurs = new();
    private UnsafeList<FilterStep> _pendingSteps = new();
    private FilterPlan? _plan;

    // What the pictures of its steps have drawn, until the passes read them.
    private UnsafeList<LightSurface?> _picturesOfPlan = new();

    // The pixels that the pictures of steps have in the complete frame, for one filter after the other, and what decides the pages of the planes in them. A backdrop
    // in such a picture can read all of them.
    private UnsafeList<(Rect32 Pixels, RectF64 PlaneTarget)> _allPixelsOfPictures = new();

    // Draws what is in the layers with steps, one after the other.
    private CellRenderer? _inner;

    /// <summary>Gets the inner renderer used for blurs and plane pages, if created.</summary>
    internal CellRenderer? Inner => _inner;

    // The pixels of the layer around the next item, or of the target.
    private Rect32 _cut;

    /// <summary>The finished pictures of blurs and of graphs.</summary>
    public UnsafeList<CellBlur> Blurs = new();

    /// <summary>Independent small blurred layers deferred for parallel execution.</summary>
    internal ReadOnlySpan<PendingBlur> PendingBlurs => _pendingBlurs.AsSpan();

    /// <summary>The filter steps referenced by <see cref="PendingBlurs"/>.</summary>
    internal ReadOnlySpan<FilterStep> PendingSteps => _pendingSteps.AsSpan();

    /// <summary>Gets whether there was no place for the picture of a blur. In a smaller part of the frame, there can be one.</summary>
    public bool LacksMemory { get; private set; }

    // Counts the pixels that a filter reads in a complete frame, so that each part of one leaves out the same ones. Large tables count more of them.
    private bool TryTakePixels(Rect32 pixels, long morePixels, int copiesBelow = 0)
    {
        var count = (long)((double)pixels.Width * pixels.Height * (1 + (double)copiesBelow / CopiesPerBlur)) + morePixels;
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

    // Draws what is in a layer and its steps, and adds an item that shows the last picture. Returns false if there is no room for it. Then the whole layer must
    // be left out: a mode such as DestinationIn would take a layer without pixels for a transparent one. The area has all pixels in the clip around the layer.
    private bool TryAddSteps(in PictureContent content, in CellLayer layer, bool isLeftOut, in Matrix3x2F64 transform, Rect32 pixels, Rect32 area, out bool hasBlur)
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
        if (!TryFindSteps(content, layer, matrix, pixels.Offset(back), area.Offset(back), out var first, out hasBlur))
        {
            hasBlur = false;
            return true;
        }

        // Some graphs read nothing of the content. Then it is not drawn at all.
        var readsContent = !first.Pixels.IsEmpty;
        var planeTarget = GetPlaneTarget(content, layer, matrix);
        var options = readsContent ? GetOptions(content, layer, matrix, transform, first, planeTarget) : default;
        if (!TryTakePixels(readsContent ? options.Cut : _plan!.LastStep.Pixels, layer.Steps.HasGraph ? _plan!.MorePixels : 0))
        {
            return false;
        }
        var firstPicture = _allPixelsOfPictures.Count;
        if (!_isCounting && layer.Steps.HasGraph && !TryCountPictures(content.GetFilterGraph(layer.Steps, out _), planeTarget, GetMixing(layer)))
        {
            return false;
        }
        _reducedBy |= layer.Steps.HasGraph && _plan!.Halvings > 0 ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None;

        // The content can show what is below the layer. This is not drawn yet, so the content has to wait. If there is no room for the backdrop, the layer has none.
        var (backdrop, isWaiting) = (new CellBackdrop { Pixels = pixels, WaitingLayer = -1 }, false);
        if (readsContent && _below is { } below && content.Commands is [{ Kind: PictureCommandKind.BackdropOfLayer } command, ..])
        {
            var (halvings, reach) = ((first.HalvingsX, first.HalvingsY), GetReachOfContent(content, layer, transform));
            backdrop = below with { IsOfLayer = true, WaitingLayer = _waitingLayers.Count, Halvings = halvings, Reach = reach, View = GetViewOfContent(options.Blurs.View.WithoutHalvings(halvings), below.View, reach) };
            SetGraph(ref backdrop, content, command, pixels);
            isWaiting = TryGetNeededPixels(ref backdrop, content, planeTarget);
        }
        _below = null;
        if (_isCounting)
        {
            if (backdrop.WaitingLayer < 0) // The others are counted with their backdrops
            {
                CountSteps(content, layer, matrix, pixels, area);
            }
            return true;
        }
        options.MaxBlurredPixels = _blurredPixelsLeft;
        var visible = Rect32.Intersect(backdrop.Pixels, _view);
        var isVisible = !isLeftOut && !visible.IsEmpty && HasPlace() && TryFindSteps(content, layer, matrix, visible.Offset(back), Rect32.Intersect(area, _view).Offset(back), out first, out _);
        var hasRoom = true;
        var picture = default(CellBlur);
        var isDeferred = false;
        if (isVisible && !isWaiting)
        {
            if (CanDeferBlur(content, layer, first) && _shared.Surfaces.TryRent(_steps[0].Pixels) is { } target)
            {
                isDeferred = true;
                picture = new(_steps[0], target);
                _pendingBlurs.Add(new()
                {
                    Owner = content.Owner,
                    LayerIndex = layer.Index,
                    Options = options,
                    FirstStep = _pendingSteps.Count,
                    StepCount = _steps.Count,
                    Target = target,
                });
                PictureLayers.Append(ref _pendingSteps, _steps.AsSpan());
                // Only shapes, with no clips or inner layers. TryTakePixels already counted this blur.
                CommandsLeft -= content.Commands.Length;
            }
            else
            {
                hasRoom = TryDrawSteps(content, layer, options, first, firstPicture, default, out picture);
                LacksMemory |= !hasRoom;
            }
        }
        else if (readsContent)
        {
            DrawContent(content, options, null, default); // Its commands and its clips still count
        }
        if (readsContent && !isDeferred)
        {
            (CommandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner!.Frame.CommandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
        }
        isWaiting &= isVisible;
        if (isWaiting)
        {
            _waitingLayers.Add(new(layer, options, area, firstPicture));
            AddPicture(backdrop, content, default);
        }
        else if (picture.Surface is not null)
        {
            Blurs.Add(picture);
        }
        if (isWaiting || picture.Surface is not null)
        {
            _paints.Add(new GpuFilter { Flags = (uint)GpuPaintKind.FilteredLayer, Texture = (uint)(Blurs.Count - 1) });
            AddPixels(new() { Kind = CellItemKind.Rect, Color = new(0, 0, 0, 1), Paint = _paints.Paints.Length, HasBackdrop = layer.HasBackdrop }, pixels, Everything);
            ref var added = ref Items.UnsafeGetRefAt(Items.Count - 1);
            added.Pixels = Rect32.Intersect(added.Pixels, visible);
        }
        return hasRoom;
    }

    // How far the content of a layer reads what is below it, for the pixels of the finished layer. A backdrop in the content can read the whole layer.
    private Size32 GetReachOfContent(in PictureContent content, in CellLayer layer, in Matrix3x2F64 transform)
        => (content.Effects & PictureEffects.HasBlurredBackdrop) != 0 ? new(MaxReach, MaxReach) : content.GetReach(layer.Steps, layer.InnerBounds, layer.ClipReach, content.Effects, transform, _options.BlurQuality);

    // What a backdrop has to give to the content of a layer. The reach can be more than what the content needs in its pixels, so its size counts, up to all of them.
    private static FilterView GetViewOfContent(FilterView content, FilterView layer, Size32 reach)
        => content with { Size = new(Math.Min(content.Pixels.Width, layer.Size.Width + 2 * reach.Width), Math.Min(content.Pixels.Height, layer.Size.Height + 2 * reach.Height)) };

    // Draws the content of a layer, and its steps. There is no picture if nothing can be seen. Returns false if there is no room for one.
    private bool TryDrawSteps(in PictureContent content, in CellLayer layer, in CellFrameOptions options, in FilterStep first, int firstPicture, in CellBlur below, out CellBlur picture)
    {
        picture = default;
        var surface = first.Pixels.IsEmpty ? null : _shared.Surfaces.TryRent(first.Pixels);
        var hasContent = !options.Cut.IsEmpty && DrawContent(content, options, surface, below);
        if (surface is null && !first.Pixels.IsEmpty)
        {
            return false;
        }
        if (surface is not null && !hasContent)
        {
            // A step can still make a color itself.
            _shared.Surfaces.Return(surface);
            surface = null;
            if (!layer.Steps.HasGraph || !_plan!.TryLeaveOutContent(content.GetFilterGraph(layer.Steps, out var numbers), numbers))
            {
                return true;
            }
        }
        surface = layer.Steps.HasGraph ? TryDrawPasses(content.GetFilterGraph(layer.Steps, out _), surface, firstPicture, GetMixing(layer)) : _shared.TryBlur(_steps.AsSpan(), surface!);
        picture = new(layer.Steps.HasGraph ? _plan!.LastStep : _steps[0], surface);
        return surface is not null;
    }

    // Counts what the pictures of the steps have in them, for all pixels of the plan, and remembers these. Returns false if there is no room for something. Then
    // nothing of the filter is drawn, and what is drawn later needs no limits.
    private bool TryCountPictures(FilterGraph graph, RectF64 planeTarget, ColorMixing mixing)
    {
        if (graph.Pictures.IsEmpty)
        {
            return true;
        }
        for (var i = 1; i < _plan!.Passes.Length; i++)
        {
            var step = _plan.GetStep(i);
            if (step.Kind != FilterStepKind.Picture)
            {
                continue;
            }
            _allPixelsOfPictures.Add((step.Pixels, planeTarget));
            if (step.Pixels.IsEmpty)
            {
                continue;
            }
            var options = GetOptionsOfPicture(step, planeTarget, mixing);
            if (!TryTakePixels(options.Cut, 0))
            {
                return false;
            }
            options.MaxBlurredPixels = _blurredPixelsLeft;
            DrawContent(GetPicture(graph, _plan.Passes[i]), options, null, default);
            (CommandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner!.Frame.CommandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
            if (CommandsLeft <= 0)
            {
                AddLimit(RenderLimitKinds.Shapes); // Nothing that is only counted says it
            }
            if (CommandsLeft <= 0 || _inner.Result.OmittedBy != RenderLimitKinds.None)
            {
                return false;
            }
        }
        return true;
    }

    // Draws the pictures of the steps, and then the passes, which read them and the content. Returns null if there is no room for one of them. The index is the one
    // of the first picture in the list of their pixels.
    private LightSurface? TryDrawPasses(FilterGraph graph, LightSurface? surface, int index, ColorMixing mixing)
    {
        var hasRoom = true;
        for (var i = 1; !graph.Pictures.IsEmpty && i < _plan!.Passes.Length; i++)
        {
            var step = _plan.GetStep(i);
            if (step.Kind != FilterStepKind.Picture)
            {
                continue;
            }
            var picture = step.Pixels.IsEmpty || !hasRoom ? null : _shared.Surfaces.TryRent(step.Pixels);
            _picturesOfPlan.Add(picture);
            if (picture is not null)
            {
                var (pixels, planeTarget) = _allPixelsOfPictures[index];
                DrawContent(GetPicture(graph, _plan.Passes[i]), GetOptionsOfPicture(step with { Pixels = pixels }, planeTarget, mixing), picture, default);
            }
            index++;
            hasRoom &= picture is not null || step.Pixels.IsEmpty;
        }
        if (hasRoom)
        {
            surface = _shared.TryDraw(_plan!, surface, _picturesOfPlan.AsSpan());
        }
        else
        {
            foreach (var picture in _picturesOfPlan.AsSpan())
            {
                Return(picture);
            }
            Return(surface);
            surface = null;
        }
        _picturesOfPlan.Clear();
        return surface;

        void Return(LightSurface? surface)
        {
            if (surface is not null)
            {
                _shared.Surfaces.Return(surface);
            }
        }
    }

    private static PictureContent GetPicture(FilterGraph graph, in FilterPass pass) => ((PictureFilter)graph.Nodes[pass.Node].Step).Picture.Content;

    // Draws the content of a layer with steps into a picture. Without one, it only counts. Returns whether there is something in it.
    private bool DrawContent(in PictureContent content, CellFrameOptions options, LightSurface? surface, in CellBlur below)
    {
        _inner ??= new(_limits.GetInner(), _shared);
        options.IsLeftOut = surface is null;
        (_inner.Result, _inner.Frame.PictureBelow) = (default, below);
        var hasContent = surface is null
            ? _inner.Draw(content, options, new(0, 0, 1, 1), default)
            : _inner.Draw(content, options, surface.Pixels.Offset(options.Way), new(surface, options.Way));
        (_itemLimits, _reducedBy) = (_itemLimits | _inner.Result.OmittedBy, _reducedBy | _inner.Result.ReducedBy);
        ClearInner(); // Its pictures can be used again
        return hasContent;
    }

    // Finds the steps for some pixels, and the first one, which is the content. It has no pixels if a graph reads nothing of it. A backdrop in the content can see
    // more pixels than are visible. Returns false if nothing can be seen.
    private bool TryFindSteps(in PictureContent content, in CellLayer layer, in Matrix3x2F64 matrix, Rect32 visible, Rect32 seen, out FilterStep first, out bool hasBlur)
    {
        bool isVisible;
        if (layer.Steps.HasGraph)
        {
            _plan ??= new();
            var (graph, mixing) = (content.GetFilterGraph(layer.Steps, out var numbers), GetMixing(layer));
            var canTurn = content.Commands is not [{ Kind: PictureCommandKind.BackdropOfLayer }, ..];
            isVisible = _plan.TryBuild(graph, numbers, layer.InnerBounds, layer.ClipReach, content.Effects, visible, seen, matrix, canTurn, _options.Blurs, mixing.BlendSpace, mixing.IsClipped, _options.BlurQuality);
            _shared.AddListSize(_plan.ListSize);
            (first, hasBlur) = (_plan.FirstStep, _plan.HasBlur);
            return isVisible;
        }
        _steps.Clear();
        var isFast = layer.Steps.BlurQuality.IsFast(_options.BlurQuality);
        isVisible = BlurPlan.TryAddSteps(layer.InnerBounds, layer.ClipReach, matrix, content.Effects, visible, BlurEllipse.Create(layer.Steps.Deviation, matrix), _options.Blurs, ref _steps, isFast);
        (first, hasBlur) = (isVisible ? _steps[_steps.Count - 1] : default, _steps.Count > 1);
        return isVisible;
    }

    // How the content of a layer with steps is drawn: into the pixels of the first one, which can be larger than the ones of the target.
    private CellFrameOptions GetOptions(in PictureContent content, in CellLayer layer, Matrix3x2F64 matrix, in Matrix3x2F64 transform, in FilterStep step, RectF64 planeTarget)
    {
        var view = layer.Steps.HasGraph ? _plan!.ContentView : BlurPlan.GetContentView(_options.Blurs.View, layer.Steps.GetReach(transform, _options.BlurQuality), step);
        matrix = layer.Steps.HasGraph ? _plan!.ContentMatrix : matrix;
        var options = GetOptions(matrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -step.HalvingsX), Math.ScaleB(1, -step.HalvingsY)), step, view, planeTarget);
        (options.Mixing, options.BlendSpaceBelow) = (GetMixing(layer), _options.BlendSpace);
        if (layer.IsSeamless)
        {
            options.SeamlessBounds = content.Effects.GetPixels(layer.ClipReach.GetPixels(layer.InnerBounds, options.Matrix));
            options.MaxLayers++; // The frame counts its seamless layer itself
        }
        return options;
    }

    // How the colors in a layer are mixed: in its content and in its steps.
    private ColorMixing GetMixing(in CellLayer layer) => layer.BlendSpace is { } space ? _options.Mixing.GetInLayer(space) : _options.Mixing;

    // How the picture of a step in the plan is drawn.
    private CellFrameOptions GetOptionsOfPicture(in FilterStep step, RectF64 planeTarget, ColorMixing mixing)
    {
        var options = GetOptions(_plan!.Matrix, step, _plan.ContentView, planeTarget);
        options.Mixing = mixing;
        options.HasSharpEdges = false; // A finished picture keeps its own edges
        return options;
    }

    // What decides the pages of the planes in a layer and in the pictures of its steps: all pixels of the target that can read them. The ones of a step do not,
    // because regions and parts of a frame cut them. VulkanRenderer.PreparePlanes has the same. It is empty without a plane.
    private RectF64 GetPlaneTarget(in PictureContent content, in CellLayer layer, in Matrix3x2F64 matrix)
    {
        var effects = layer.Steps.HasGraph ? content.Effects | content.GetFilterGraph(layer.Steps, out _).EffectsOfPictures : content.Effects;
        if ((effects & PictureEffects.HasPlanes) == 0)
        {
            return default;
        }
        var reach = content.GetReach(layer.Steps, layer.InnerBounds, layer.ClipReach, content.Effects, matrix, _options.BlurQuality);
        var all = PlaneTarget.Inflate(new InsetsF64(reach.Width, reach.Height));
        return layer.Steps.HasGraph && _plan!.UnscaledTurnBack is { IsIdentity: false } turnBack ? turnBack.TransformBounds(all).Inflate(FilterPlan.PixelsOfTurn) : all;
    }

    // The same for a plane that is in no layer with steps, without the way of the frame.
    private RectF64 PlaneTarget => (_options.PlaneTarget.IsEmpty ? _options.Visible : _options.PlaneTarget).Offset(new(-_options.Way.Width, -_options.Way.Height));

    // The matrix moves what is drawn to the pixels of the step. The target of planes has the pixels before its halvings.
    private CellFrameOptions GetOptions(in Matrix3x2F64 matrix, in FilterStep step, FilterView view, RectF64 planeTarget)
    {
        // It begins in the first cell. In the target, the smaller copies begin at the same pixels wherever the layer is.
        var all = step.Pixels;
        var way = new Size32(-(all.Left & -TileSize), -(all.Top & -TileSize));
        return _options with
        {
            Matrix = matrix * Matrix3x2F64.CreateTranslation(way.Width, way.Height),
            Visible = new(0, 0, all.Right + way.Width, all.Bottom + way.Height),
            PlaneTarget = (Matrix3x2F64.CreateScale(Math.ScaleB(1, -step.HalvingsX), Math.ScaleB(1, -step.HalvingsY)) * Matrix3x2F64.CreateTranslation(way.Width, way.Height)).TransformBounds(planeTarget),
            Cut = all.Offset(way),
            Way = way,
            DitheredBits = 0, // Only the last target gets a pattern
            Text = _options.Text with { Look = _options.Text.Look with { Order = SubpixelOrder.None } },
            SeamlessBounds = null,
            HasSharpEdges = _isSharp,
            Blurs = _options.Blurs with { View = view },
            MaxCommands = CommandsLeft,
            MaxClips = _clipsLeft,
            MaxLayers = _options.MaxLayers - _layerCount - 1,
        };
    }

    private static bool HasBackdrop(in PictureContent content) => (content.Effects & PictureEffects.HasBackdrop) != 0;

    private void ClearInner()
    {
        if (_inner is { Frame: var frame })
        {
            frame.Clear();
            FieldHelper.Clear(ref frame.PictureBelow);
        }
    }

    private bool CanDeferBlur(in PictureContent content, in CellLayer layer, in FilterStep first)
    {
        // Only defer when a frame already has another blurred layer, so single-blur frames stay on the normal LightSurfaces path.
        if (!_canDeferBlurs || Blurs.Count == 0 || layer.Index < 0 || layer.Steps.HasGraph || layer.IsSeamless || layer.BlendMode.ReachesOut() || _steps.Count < 2)
        {
            return false;
        }
        // Even a clip that no command uses counts against the frame's limit.
        if (content.Effects != PictureEffects.None || !content.Clips.IsEmpty || content.Commands.Length is 0 or > MaxDeferredCommands || CommandsLeft < content.Commands.Length)
        {
            return false;
        }
        foreach (ref readonly var command in content.Commands)
        {
            if (command.Clip != 0 || command.HasSource || command.Kind is not (PictureCommandKind.Rect or PictureCommandKind.UniformRoundedRect
                or PictureCommandKind.RoundedRect or PictureCommandKind.Ellipse or PictureCommandKind.Line or PictureCommandKind.Path or PictureCommandKind.PathCopy))
            {
                return false;
            }
        }
        // The worker has private scratch, but each pair of passes must still fit as it would on one thread.
        foreach (ref readonly var step in _steps.AsSpan())
        {
            if (step.Pixels.IsEmpty || (long)step.Pixels.Width * step.Pixels.Height > MaxDeferredBlurPixels)
            {
                return false;
            }
        }
        Cancellation?.Check();
        var (most, _) = CountPictures(hasGraph: false, first.Pixels);
        return _shared.Surfaces.UsedPixels + most <= _shared.Surfaces.MaxUsedPixels;
    }

    private void ClearBlurs()
    {
        foreach (ref readonly var blur in Blurs.AsSpan())
        {
            if (blur.Surface is { } surface && surface != PictureBelow.Surface)
            {
                _shared.Surfaces.Return(surface);
            }
        }
        Blurs.Clear();
        _pendingBlurs.Clear();
        _pendingSteps.Clear();
        _allPixelsOfPictures.Clear();
        _picturesOfPlan.Clear(); // Only an exception left something in it
        ClearBackdrops();
        LacksMemory = false;
    }
}

/// <summary>An independent small blurred layer queued for parallel rendering and blurring.</summary>
internal struct PendingBlur
{
    public Picture? Owner;
    public int LayerIndex;
    public CellFrameOptions Options;
    public int FirstStep;
    public int StepCount;
    public LightSurface Target;
}
