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

    // Where the pictures of their passes are.
    private UnsafeList<PassPlace> _passes = new();

    // Draws the graph of a layer. The matrix moves the layer to the pixels of the target, not to the ones of the page. Says whether the content is empty.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGraph(in PictureContent content, in PictureLayer layer, in LayerUse use, Rect32 visible, in FilterLimits limits, in Matrix3x2F64 matrix, int clip, out bool isEmpty)
    {
        isEmpty = true;
        var graph = content.GetFilterGraph(layer.Style.Filter, out var numbers);
        var (inner, hasMargin, back) = (matrix.TransformBounds(layer.Bounds), HasBackdrop(layer.Style.Effects), new Size32(-_way.Width, -_way.Height));
        if (_planCount == _plans.Count)
        {
            _plans.Add(new());
        }
        var (plan, firstPass) = (_plans[_planCount++], _passes.Count);
        var allPixels = default(Rect32);
        if (visible != use.Pixels && plan.TryBuild(graph, numbers, inner, hasMargin, use.Pixels.Offset(back), matrix, limits, IsEncoded, _isClipped))
        {
            allPixels = plan.Passes[0].Step.Pixels;
        }
        if (plan.TryBuild(graph, numbers, inner, hasMargin, visible.Offset(back), matrix, limits, IsEncoded, _isClipped))
        {
            plan.Passes[0].Step.AllPixels = allPixels;
            for (var i = 0; i < plan.Passes.Length; i++)
            {
                _passes.Add(default);
            }
            _openPlanSize += plan.ListSize;
            _graphListSize = Math.Max(_graphListSize, _openPlanSize + (long)Unsafe.SizeOf<PassPlace>() * _passes.Count);
            AddPasses(content, layer, use, plan, firstPass, matrix, clip, out isEmpty);
            _openPlanSize -= plan.ListSize;
            _passes.AsSpan()[firstPass..].Clear();
            _passes.UnsafeSetCount(firstPass);
        }
        _planCount--;
    }

    // Draws the passes, if there is a place for all of them, and shows the last one.
    private void AddPasses(in PictureContent content, in PictureLayer layer, in LayerUse use, FilterPlan plan, int firstPass, in Matrix3x2F64 transform, int clip, out bool isEmpty)
    {
        isEmpty = false;
        var count = plan.Passes.Length;
        if (!TryReserveSteps(count - 1, count) || !TryBeginPass(plan, 0, firstPass))
        {
            return;
        }
        _reducedBy |= plan.Halvings > 0 ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None;
        AddContentOfSteps(content, layer, plan.FirstStep, _passes[firstPass].Place, transform, plan.ContentView);
        isEmpty = !Layers.HasDraws(Draws.Count);

        // Each pass has a paint for each of its two pictures.
        var isVisible = !isEmpty && HasPlaceForSteps(2 * count, blurs: count, plan.Program.Length);
        _passes[firstPass].Result = Layers.EndResult(Draws.Count);
        for (var i = 1; i < count && isVisible; i++)
        {
            if (plan.Passes[i].Step.Pixels.IsEmpty)
            {
                continue; // Nobody sees something in it
            }
            isVisible = TryBeginPass(plan, i, firstPass);
            if (isVisible)
            {
                AddPass(plan, i, firstPass, use.Group);
                _passes[firstPass + i].Result = Layers.EndResult(Draws.Count);
            }
        }
        if (isVisible && (use.Mode == BlendMode.SourceOver || TryBeginBlending(use.Mode, use.Area, Layers.Level)))
        {
            ref readonly var result = ref _passes.UnsafeGetRefAt(firstPass + plan.Result);
            Layers.Read(result.Result);
            var hasSlowChanges = plan.HasBlur || (layer.Style.Effects & PictureEffects.HasSlowChanges) != 0;
            AddLastStep(content, layer.Style.Filter, use, plan.LastStep, result.Place, hasSlowChanges, clip);
        }
    }

    private bool TryBeginPass(FilterPlan plan, int index, int firstPass)
    {
        ref readonly var pass = ref plan.Passes[index];
        ref var place = ref _passes.UnsafeGetRefAt(firstPass + index).Place;
        Span<int> sources = stackalloc int[2];
        var count = 0;
        AddSource(pass.First, sources);
        AddSource(pass.Second, sources);
        if (!Layers.TryBeginResult(GetSize(pass.Step), Draws.Count, isSeamless: false, sources[..count], out place.Page, out var topLeft))
        {
            return false;
        }
        SetPlace(pass.Step, topLeft, ref place);
        return true;

        void AddSource(FilterRead read, Span<int> sources)
        {
            if (HasPicture(plan, read))
            {
                sources[count++] = _passes[firstPass + read.Pass].Result;
            }
        }
    }

    // A pass can read one in which nobody sees something. Its program knows this.
    private static bool HasPicture(FilterPlan plan, FilterRead read) => read.Pass >= 0 && !plan.Passes[read.Pass].Step.Pixels.IsEmpty;

    // The only draw of a pass.
    private void AddPass(FilterPlan plan, int index, int firstPass, int group)
    {
        ref readonly var pass = ref plan.Passes[index];
        var place = _passes[firstPass + index].Place;
        if (pass.Step.Kind != FilterStepKind.Points)
        {
            ref readonly var before = ref _passes.UnsafeGetRefAt(firstPass + pass.First.Pass);
            Layers.Read(before.Result);
            AddStep(pass.Step, place, plan.Passes[pass.First.Pass].Step, before.Place, group);
            return;
        }

        // Its paint has the program and the first picture, and the next one the second picture.
        LayerPage? firstPage = null, secondPage = null;
        var (first, second) = (Create(pass.First, ref firstPage), Create(pass.Second, ref secondPage));
        (first.FirstStop, first.Count) = ((uint)Paints.AddProgram(plan.Program.Slice(pass.FirstItem, pass.ItemCount)), (uint)pass.ItemCount);
        var paint = Paints.Add(first);
        Paints.Add(second);
        if (firstPage is not null)
        {
            AddPage(Draws.Count, firstPage, paint);
        }
        AddDrawOfStep(pass.Step, place, paint, BlendWay.FilterProgram, secondPage, group);

        GpuFilter Create(FilterRead read, ref LayerPage? page)
        {
            if (!HasPicture(plan, read))
            {
                return new() { Flags = (uint)GpuPaintKind.FilteredLayer };
            }
            ref readonly var source = ref _passes.UnsafeGetRefAt(firstPass + read.Pass);
            ref readonly var step = ref plan.Passes[read.Pass].Step;
            Layers.Read(source.Result);
            page = source.Place.Page;
            page.HasFilter = true;
            var filter = CreateFilter(step, source.Place.Way, step.HalvingsX, step.HalvingsY, place.Way);
            filter.Offset -= new Vector2((float)(read.ShiftX * filter.Scale.X), (float)(read.ShiftY * filter.Scale.Y));
            filter.Step = new(IsMixed(read.ShiftX, step.HalvingsX) ? 1 : 0, IsMixed(read.ShiftY, step.HalvingsY) ? 1 : 0);
            return filter;
        }

        static bool IsMixed(double shift, int halvings) => halvings > 0 || shift != Math.Floor(shift);
    }

    /// <summary>The picture of a pass: its place, and what stands for it in <see cref="Layers"/>.</summary>
    private struct PassPlace
    {
        public FilterPlace Place;
        public int Result;
    }
}
