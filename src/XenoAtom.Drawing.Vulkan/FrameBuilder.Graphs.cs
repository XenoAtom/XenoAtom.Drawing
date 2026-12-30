// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The graphs of filters. Each pass of a FilterPlan is a result of the layer plan, because several others can read it. The last one is shown as the last step
// of a blur, so no shader of a shape knows more because of the graphs.
internal sealed partial class FrameBuilder
{
    // One for each filter with a graph that is open: what is in a layer can have another one.
    private UnsafeList<FilterPlan> _plans = new();
    private int _planCount;
    private long _openPlanSize;
    private long _graphListSize;

    // For the first command of a layer with a backdrop.
    private LayerBelow _below;

    // The pixels of the passes in a whole frame.
    private UnsafeList<Rect32> _allPixels = new();

    // Where the pictures of their passes are.
    private UnsafeList<PassPlace> _passes = new();

    // Draws the graph of a layer. The matrix moves the layer to the pixels of the target, not to the ones of the page. Says whether the content is empty.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGraph(in PictureContent content, in PictureLayer layer, in LayerUse use, Rect32 visible, in FilterLimits limits, in Matrix3x2F64 matrix, int clip, out bool isEmpty)
    {
        isEmpty = true;
        var graph = content.GetFilterGraph(layer.Style.Filter, out var numbers);
        var (effects, canTurn, back) = (layer.Style.Effects, !content.TryGetBackdropOfLayer(layer, out _), new Size32(-_way.Width, -_way.Height));
        var (plan, firstPass, openPlanSize) = (BeginPlan(), _passes.Count, _openPlanSize);
        var around = _clips[clip].Pixels;
        _allPixels.Clear();
        if (visible != use.Pixels && plan.TryBuild(graph, numbers, layer.Bounds, layer.ClipReach, effects, use.Pixels.Offset(back), around.Offset(back), matrix, canTurn, limits, BlendSpace, IsClipped, _blurQuality))
        {
            KeepAllPixels(plan);
        }
        if (plan.TryBuild(graph, numbers, layer.Bounds, layer.ClipReach, effects, visible.Offset(back), GetVisible(around).Offset(back), matrix, canTurn, limits, BlendSpace, IsClipped, _blurQuality))
        {
            SetAllPixels(plan);
            AddPlacesOfPasses(plan);
            AddPasses(content, layer, use, plan, graph, numbers, firstPass, clip, out isEmpty);
            RemovePlacesOfPasses(firstPass, openPlanSize);
        }
        _planCount--;
    }

    // A part of a frame has the same passes as the whole one, with fewer pixels.
    private void KeepAllPixels(FilterPlan plan)
    {
        foreach (ref readonly var pass in plan.Passes)
        {
            _allPixels.Add(pass.Step.Pixels);
        }
    }

    // What is drawn with shapes must not depend on the part.
    private void SetAllPixels(FilterPlan plan)
    {
        for (var i = 0; i < _allPixels.Count; i++)
        {
            ref var pass = ref plan.Passes[i];
            pass.Step.AllPixels = pass.Step.Kind is FilterStepKind.Content or FilterStepKind.Picture ? _allPixels[i] : default;
        }
    }

    private FilterPlan BeginPlan()
    {
        if (_planCount == _plans.Count)
        {
            _plans.Add(new());
        }
        return _plans[_planCount++];
    }

    private void AddPlacesOfPasses(FilterPlan plan)
    {
        for (var i = 0; i < plan.Passes.Length; i++)
        {
            _passes.Add(default);
        }
        _openPlanSize += plan.ListSize;
        _graphListSize = Math.Max(_graphListSize, _openPlanSize + (long)Unsafe.SizeOf<PassPlace>() * _passes.Count);
    }

    private void RemovePlacesOfPasses(int firstPass, long openPlanSize)
    {
        _openPlanSize = openPlanSize;
        _passes.AsSpan()[firstPass..].Clear();
        _passes.UnsafeSetCount(firstPass);
    }

    // Draws the graph for what lies below a layer, and shows it in this layer, or over what it has read if there is no layer.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdropWithGraph(in PictureContent content, in PictureCommand command, in LayerBelow below, Rect32 pixels, int clip)
    {
        // The pixels of the layer can be larger than the ones below it. If it has steps, more of it is needed than the target shows.
        var graph = content.GetFilterGraph(content.GetBackdrop(command.Shape), out var numbers);
        var (visible, (halvingsX, halvingsY), back) = (GetVisible(pixels).Offset(new(-_way.Width, -_way.Height)), below.Halvings, new Size32(-below.Way.Width, -below.Way.Height));
        visible = new(visible.Left << halvingsX, visible.Top << halvingsY, visible.Right << halvingsX, visible.Bottom << halvingsY);
        var area = FilterPlan.GetAreaOfBackdrop(below.Matrix.TransformBounds(content.GetRect(command.Shape)));
        var limits = GetLimits(_view.WithoutHalvings(below.Halvings));
        var (plan, firstPass, openPlanSize, planeToTarget) = (BeginPlan(), _passes.Count, _openPlanSize, _planeToTarget);
        var mixing = Mixing;
        _planeToTarget = below.PlaneToTarget;
        ChangeMixing(below.Mixing);
        _allPixels.Clear();
        if (!graph.Pictures.IsEmpty && plan.TryBuildBackdrop(graph, numbers, area, below.Drawn.Offset(back), area, below.Halvings, below.Matrix, limits, BlendSpace, IsClipped, _blurQuality))
        {
            KeepAllPixels(plan);
        }
        if (TryEndSamples(below) && plan.TryBuildBackdrop(graph, numbers, area, below.Drawn.Offset(back), visible, below.Halvings, below.Matrix, limits, BlendSpace, IsClipped, _blurQuality)
            && TryFinishBelow(plan, graph, numbers, below, out var needsCopy) && TryReserveSteps(plan.Passes.Length - (needsCopy ? 0 : 1), plan.Passes.Length))
        {
            _reducedBy |= plan.Halvings > 0 ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None;
            SetAllPixels(plan);
            AddPlacesOfPasses(plan);
            if (plan.ReadsContent)
            {
                _passes[firstPass] = new() { Place = new() { Page = Layers.GetPage(below.Level), Way = below.Way }, Result = ~below.Level };
            }
            var use = new LayerUse { Opacity = 1, Mode = BlendMode.SourceOver, Group = Layers.AddGroup(), Mixing = mixing, Pixels = pixels, Area = pixels };
            if ((!needsCopy || TryCopyBelow(plan.Passes[0].Step, below, plan.Passes.Length, use.Group, out _passes.UnsafeGetRefAt(firstPass))) && TryDrawPasses(plan, graph, numbers, firstPass, use.Group, out _))
            {
                ref readonly var result = ref _passes.UnsafeGetRefAt(firstPass + plan.Result);
                var step = plan.LastStep;
                (step.HalvingsX, step.HalvingsY) = (step.HalvingsX - halvingsX, step.HalvingsY - halvingsY);
                ReadPass(result);
                AddLastStep(content, default, use, step, result.Place, plan.HasBlur, clip);
            }
            RemovePlacesOfPasses(firstPass, openPlanSize);
        }
        _planeToTarget = planeToTarget;
        ChangeMixing(mixing);
        _planCount--;
    }

    // Finishes what lies below a layer, if its graph reads it. Returns false if nothing can be seen, or if there is no room.
    private bool TryFinishBelow(FilterPlan plan, FilterGraph graph, ReadOnlySpan<double> numbers, in LayerBelow below, out bool needsCopy)
    {
        needsCopy = false;
        if (!plan.ReadsContent)
        {
            return true;
        }
        var isFinished = TryFinishBelow(plan.Passes[0].Step.Pixels, below, readsBetween: true, out var isEmpty, out needsCopy);
        return isEmpty ? plan.TryLeaveOutContent(graph, numbers) : isFinished;
    }

    // Draws the passes, if there is a place for all of them, and shows the last one.
    private void AddPasses(in PictureContent content, in PictureLayer layer, in LayerUse use, FilterPlan plan, FilterGraph graph, ReadOnlySpan<double> numbers, int firstPass, int clip, out bool isEmpty)
    {
        isEmpty = false;
        var count = plan.Passes.Length;
        if (!TryReserveSteps(count - 1, count))
        {
            return;
        }
        _reducedBy |= plan.Halvings > 0 ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None;
        if (plan.ReadsContent)
        {
            if (!TryBeginPass(plan, 0, firstPass, NeedsDepth(content.GetContent(layer, isClosed: true), layer.Style.IsSeamless)))
            {
                return;
            }
            AddContentOfSteps(content, layer, plan.FirstStep, _passes[firstPass].Place, plan.ContentMatrix, plan.ContentView, plan.UnscaledTurn);
            var hasContent = Layers.HasDraws(Draws.Count);
            _passes[firstPass].Result = Layers.EndResult(Draws.Count);
            isEmpty = !hasContent && !plan.TryLeaveOutContent(graph, numbers); // A step can still make a color itself
        }
        if (!isEmpty && TryDrawPasses(plan, graph, numbers, firstPass, use.Group, out isEmpty) && (use.Mode == BlendMode.SourceOver || TryBeginBlending(use.Mode, use.Area, Layers.Level)))
        {
            ref readonly var result = ref _passes.UnsafeGetRefAt(firstPass + plan.Result);
            ReadPass(result);
            var hasSlowChanges = plan.HasBlur || (layer.Style.Effects & PictureEffects.HasSlowChanges) != 0;
            AddLastStep(content, layer.Style.Filter, use, plan.LastStep, result.Place, hasSlowChanges, clip);
        }
    }

    // Draws the pictures that steps have, each one into a page of its own. What is in them has paints too, so they come before all other passes. The ones that
    // have nothing in their pixels are left out: nobody can read a page without draws.
    private bool TryDrawPictures(FilterPlan plan, FilterGraph graph, ReadOnlySpan<double> numbers, int firstPass, out bool isEmpty)
    {
        isEmpty = false;
        var (hasAll, planeToTarget, isSharp) = (true, _planeToTarget, _isSharp);
        _isSharp = false; // A finished picture keeps its own edges
        if ((graph.EffectsOfPictures & PictureEffects.HasPlanes) != 0)
        {
            _planeToTarget = GetPlaneToTarget(plan.Halvings, plan.Halvings, plan.UnscaledTurn);
        }
        for (var i = 1; i < plan.Passes.Length; i++)
        {
            ref readonly var pass = ref plan.Passes[i];
            if (pass.Step.Kind != FilterStepKind.Picture || pass.Step.Pixels.IsEmpty)
            {
                continue;
            }
            if (!TryBeginPass(plan, i, firstPass, hasDepth: true))
            {
                (_planeToTarget, _isSharp) = (planeToTarget, isSharp);
                return false;
            }
            var (place, picture) = (_passes[firstPass + i].Place, ((PictureFilter)graph.Nodes[pass.Node].Step).Picture);
            AddContent(picture.Content, seamlessBounds: null, isSeamless: false, isWhole: true, hasDepth: place.Page.HasDepth, plan.Matrix * Matrix3x2F64.CreateTranslation(place.Way.Width, place.Way.Height), place.Way, plan.ContentView, place.Clip);
            if (!Layers.HasDraws(Draws.Count))
            {
                plan.LeaveOutPicture(i);
                hasAll = false;
            }
            _passes[firstPass + i].Result = Layers.EndResult(Draws.Count);
        }
        (_planeToTarget, _isSharp) = (planeToTarget, isSharp);
        isEmpty = !hasAll && !plan.TryChangePixels(graph, numbers);
        return !isEmpty;
    }

    // Draws all passes after the first one, which is there already. Returns false if there is no place for one, or if nothing can be seen.
    private bool TryDrawPasses(FilterPlan plan, FilterGraph graph, ReadOnlySpan<double> numbers, int firstPass, int group, out bool isEmpty)
    {
        isEmpty = false;

        // Each one has a paint for each of its two pictures.
        var count = plan.Passes.Length;
        if (!graph.Pictures.IsEmpty && !TryDrawPictures(plan, graph, numbers, firstPass, out isEmpty))
        {
            return false;
        }
        if (!HasPlaceForSteps(2 * count, blurs: count, plan.Program.Length))
        {
            return false;
        }
        for (var i = 1; i < count; i++)
        {
            if (plan.Passes[i].Step is { Pixels.IsEmpty: true } or { Kind: FilterStepKind.Picture })
            {
                continue; // Nobody sees something in it, or it is there already
            }
            if (!TryBeginPass(plan, i, firstPass, hasDepth: false))
            {
                return false;
            }
            AddPass(plan, i, firstPass, group);
            _passes[firstPass + i].Result = Layers.EndResult(Draws.Count);
        }
        return true;
    }

    // Says that the next draw reads a pass.
    private void ReadPass(in PassPlace pass)
    {
        if (pass.Result < 0)
        {
            Layers.ReadBelow(~pass.Result, Draws.Count);
        }
        else
        {
            Layers.Read(pass.Result, Draws.Count);
        }
    }

    private bool TryBeginPass(FilterPlan plan, int index, int firstPass, bool hasDepth)
    {
        ref readonly var pass = ref plan.Passes[index];
        ref var place = ref _passes.UnsafeGetRefAt(firstPass + index).Place;
        Span<int> sources = stackalloc int[2];
        var count = 0;
        AddSource(pass.First, sources);
        AddSource(pass.Second, sources);
        if (!Layers.TryBeginResult(GetSize(pass.Step), Draws.Count, isSeamless: false, sources[..count], out place.Page, out var topLeft, pass.Reads, hasDepth))
        {
            return false;
        }
        SetPlace(pass.Step, topLeft, ref place);
        return true;

        void AddSource(FilterRead read, Span<int> sources)
        {
            if (HasPicture(plan, read) && _passes[firstPass + read.Pass].Result is >= 0 and var result)
            {
                sources[count++] = result;
            }
        }
    }

    // A pass can read one in which nobody sees something. Its program knows this.
    private static bool HasPicture(FilterPlan plan, FilterRead read) => read.Pass >= 0 && !plan.Passes[read.Pass].Step.Pixels.IsEmpty;

    // The only draw of a pass.
    private void AddPass(FilterPlan plan, int index, int firstPass, int group)
    {
        ref readonly var pass = ref plan.Passes[index];
        var (place, wayOfTile) = (_passes[firstPass + index].Place, pass.WayOfTile);
        if (pass.Step.Kind != FilterStepKind.Points)
        {
            ref readonly var before = ref _passes.UnsafeGetRefAt(firstPass + pass.First.Pass);
            ReadPass(before);
            AddStep(pass.Step, place, plan.Passes[pass.First.Pass].Step, before.Place, group);
            return;
        }

        // Its paint has the program and the first picture, and the next one the second picture.
        LayerPage? firstPage = null, secondPage = null;
        var (first, second) = (Create(pass.First, ref firstPage), Create(pass.Second, ref secondPage));
        first.Step = pass.IsTurned ? Vector2.One : first.Step;
        (first.FirstStop, first.Count) = ((uint)Paints.AddProgram(plan.Program.Slice(pass.FirstItem, pass.ItemCount)), (uint)pass.ItemCount);
        FilterPlan.MoveProgram(Paints.Stops.AsSpan().Slice((int)first.FirstStop, pass.ItemCount), pass.Step.Pixels, place.Way);
        var paint = Paints.Add(first);
        Paints.Add(second);
        if (firstPage is not null)
        {
            AddPage(Draws.Count, firstPage, paint);
        }
        AddDrawOfStep(pass.Step, place, paint, pass.HasNeighbors ? BlendWay.FilterNeighbors : BlendWay.FilterProgram, secondPage, group);

        GpuFilter Create(FilterRead read, ref LayerPage? page)
        {
            if (!HasPicture(plan, read))
            {
                return new() { Flags = (uint)GpuPaintKind.FilteredLayer };
            }
            ref readonly var source = ref _passes.UnsafeGetRefAt(firstPass + read.Pass);
            ref readonly var step = ref plan.Passes[read.Pass].Step;
            ReadPass(source);
            page = source.Place.Page;
            page.HasFilter = true;
            var way = place.Way + wayOfTile;
            var filter = CreateFilter(step, source.Place.Way, step.HalvingsX, step.HalvingsY, new(way.Width + read.ShiftX, way.Height + read.ShiftY));
            filter.Step = new(IsMixed(read.ShiftX, step.HalvingsX) ? 1 : 0, IsMixed(read.ShiftY, step.HalvingsY) ? 1 : 0);
            if (step.IsFast && (step.HalvingsX > 0 || step.HalvingsY > 0))
            {
                filter.Reserved0 = (uint)GpuFilterColors.FastBlur;
            }
            return filter;
        }

        static bool IsMixed(double shift, int halvings) => halvings > 0 || shift != Math.Floor(shift);
    }

    /// <summary>The picture of a pass: its place, and what stands for it in <see cref="Layers"/>.</summary>
    private struct PassPlace
    {
        public FilterPlace Place;

        /// <summary>The result, or the complement of a level if this is what lies below a layer.</summary>
        public int Result;
    }
}
