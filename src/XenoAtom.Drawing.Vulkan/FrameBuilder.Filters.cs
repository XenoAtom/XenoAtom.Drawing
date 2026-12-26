// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The filters of layers. Each step of a blur is a layer around the one before it, which is all that it draws. So the plan gives them pages and passes
// as it does for all layers, and the steps of many blurs share them. The last step is the draw that shows a layer.
internal sealed partial class FrameBuilder
{
    // The steps of the filters that are open: each one from the last step to the content, and then the ones in this content.
    private UnsafeList<FilterStep> _steps = new();

    // The pixels of a page are the ones of the target, or 2^n times as large, and moved by this much. Paints and the smaller copies of a blur begin at the
    // pixels of the target, so that it does not matter where the layer around them has its place.
    private Size32 _way;

    // How many pixels can be visible in what is drawn now, whatever clip there is.
    private Size32 _view;

    private readonly int _maxLength = (int)Math.Min(device?.Adapter.Limits.MaxRenderTargetSize ?? MinMaxLength, int.MaxValue);

    // The length that a texture can have on all devices.
    private const int MinMaxLength = 4096;

    // The least number of pixels that the content of a filter may have, however small the target is.
    private const long MinMaxPixels = 1 << 20;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddFilteredLayer(in PictureContent content, in PictureLayer layer, float opacity, in Matrix3x2F64 transform, int clip)
    {
        var (mode, filter, area) = (layer.Style.BlendMode, layer.Style.Filter, _clips[clip].Pixels);
        var bounds = RectF64.Intersect(transform.TransformBounds(layer.OuterBounds), _clips[clip].Rect);
        var pixels = bounds.IsEmpty ? default : bounds.RoundOut();
        var visible = GetVisible(pixels);
        var (firstStep, isEmpty) = (_steps.Count, true);
        if (!visible.IsEmpty && opacity >= Paint.MinAlpha)
        {
            var (matrix, target, back) = (GetMatrixInTarget(transform), Layers.TargetSize, new Size32(-_way.Width, -_way.Height));
            var limits = new FilterLimits(_view, Math.Max(2L * target.Width * target.Height, MinMaxPixels), _maxLength);
            var (inner, hasMargin, deviations) = (matrix.TransformBounds(layer.Bounds), HasBackdrop(layer.Style.Effects), BlurFormula.GetDeviations(filter.Deviation, matrix));
            var allPixels = default(Rect32);
            if (visible != pixels && BlurPlan.TryAddSteps(inner, hasMargin, pixels.Offset(back), deviations, limits, ref _steps))
            {
                allPixels = _steps[_steps.Count - 1].Pixels;
                _steps.UnsafeSetCount(firstStep);
            }
            if (BlurPlan.TryAddSteps(inner, hasMargin, visible.Offset(back), deviations, limits, ref _steps))
            {
                _steps.UnsafeGetRefAt(_steps.Count - 1).AllPixels = allPixels;
                var use = new LayerUse { Opacity = opacity, Mode = mode, Group = Layers.AddGroup(), Pixels = pixels, Area = mode.ReachesOut() ? area : pixels };
                AddSteps(content, layer, use, firstStep, matrix, clip, out isEmpty);
                _steps.UnsafeSetCount(firstStep);
            }
        }
        if (isEmpty && mode.ReachesOut())
        {
            AddTransparent(mode, area, clip);
        }
    }

    // Draws the steps of a layer, if there is a place for all of them. Says also whether its content is empty, which some modes must know.
    private void AddSteps(in PictureContent content, in PictureLayer layer, in LayerUse use, int firstStep, in Matrix3x2F64 transform, int clip, out bool isEmpty)
    {
        isEmpty = false;

        // Each step is a draw, and the last one is the one of the command.
        var count = _steps.Count - firstStep;
        if (!TryReserveSteps(count - 1, count))
        {
            return;
        }
        var begun = BeginSteps(firstStep, count);
        var isVisible = false;
        if (begun == count)
        {
            var step = _steps[_steps.Count - 1];
            var matrix = transform * Matrix3x2F64.CreateScale(Math.ScaleB(1, -step.HalvingsX), Math.ScaleB(1, -step.HalvingsY)) * Matrix3x2F64.CreateTranslation(step.Way.Width, step.Way.Height);
            var reach = layer.Style.Filter.GetReach(transform);
            var view = new Size32(Halve(_view.Width + 2 * reach.Width, step.HalvingsX), Halve(_view.Height + 2 * reach.Height, step.HalvingsY));
            AddContent(content.GetContent(layer), layer.Style.IsSeamless ? layer.Bounds : null, isSeamless: false, isWhole: true, matrix, step.Way, view, step.Clip);
            isEmpty = !Layers.HasDraws(Draws.Count);
            isVisible = !isEmpty && HasPlaceForSteps(count);
        }
        FinishSteps(content, layer.Style.Filter, use, firstStep, begun, isVisible, hasSlowChanges: count > 1 || (layer.Style.Effects & PictureEffects.HasSlowChanges) != 0, clip);

        static int Halve(int length, int halvings) => ((length - 1) >> halvings) + 1;
    }

    private bool TryReserveSteps(int draws, int clips)
    {
        if (_commandsLeft < draws || _clips.Count > _maxClips - clips)
        {
            return false;
        }
        _commandsLeft -= draws;
        return true;
    }

    private bool HasPlaceForSteps(int count) => Paints.HasPlaceForFilter(count) && Math.Max(Instances.Count, Solids.Count) <= _maxInstances - MaxInstancesPerFormula - count;

    // Begins the layers of some steps, each one in the one before it. Returns how many have a place.
    private int BeginSteps(int firstStep, int count)
    {
        var begun = 0;
        while (begun < count && TryBeginStep(ref _steps.UnsafeGetRefAt(firstStep + begun)))
        {
            begun++;
        }
        return begun;
    }

    // Ends the layers of the steps that have begun. Each one is drawn from the one in it, and the first one is shown.
    private void FinishSteps(in PictureContent content, in PictureLayerFilter filter, in LayerUse use, int firstStep, int begun, bool isVisible, bool hasSlowChanges, int clip)
    {
        for (var i = begun - 1; i > 0; i--)
        {
            Layers.EndLayer(Draws.Count);
            if (isVisible)
            {
                AddStep(_steps[firstStep + i - 1], _steps[firstStep + i], use.Group);
            }
        }
        if (begun > 0)
        {
            isVisible = isVisible && (use.Mode == BlendMode.SourceOver || TryBeginBlending(use.Mode, use.Area, Layers.Level - 1));
            Layers.EndLayer(Draws.Count);
        }
        if (isVisible)
        {
            AddLastStep(content, filter, use, _steps[firstStep], hasSlowChanges, clip);
        }
    }

    private bool TryBeginStep(ref FilterStep step)
    {
        const int border = BlurPlan.Border;
        var pixels = step.Pixels;
        if (!Layers.TryBeginLayer(new(pixels.Width + 2 * border, pixels.Height + 2 * border), Draws.Count, hasSamples: false, out step.Page, out var place))
        {
            return false;
        }
        step.Way = new(place.X + border - pixels.Left, place.Y + border - pixels.Top);
        step.Clip = AddClipOfLayer(Rect32.Union(pixels, step.AllPixels).Offset(step.Way), pixels.Offset(step.Way));
        return true;
    }

    // Draws a step from the one before it.
    private void AddStep(in FilterStep step, in FilterStep before, int group)
    {
        var (first, count) = step.Kind switch
        {
            FilterStepKind.Copy => default,
            FilterStepKind.Halve => Paints.AddTapsToHalve(),
            _ => Paints.AddTaps(step.Variance),
        };
        var filter = CreateFilter(before, before.HalvingsX - step.HalvingsX, before.HalvingsY - step.HalvingsY, step.Way);
        filter.Step = step.Kind switch
        {
            FilterStepKind.BlurRows => Vector2.UnitX,
            FilterStepKind.BlurColumns => Vector2.UnitY,
            _ => new(filter.Scale.X - 1, filter.Scale.Y - 1),
        };
        (filter.FirstStop, filter.Count) = ((uint)first, (uint)count);
        var (draw, index, pixels) = (Draws.Count, Paints.Add(filter), step.Pixels.Offset(step.Way));
        AddPage(draw, before, index);
        AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, AddDraw(new(index, 0, 0, -1), pixels.TopLeft, step.Clip), isOpaque: false, step.Clip);
        Layers.AddUse(new() { Mode = BlendMode.SourceOver, Way = BlendWay.Filter, FirstDraw = draw, EndDraw = Draws.Count, Pixels = pixels, Group = group });
    }

    // Shows the finished layer.
    private void AddLastStep(in PictureContent content, in PictureLayerFilter filter, in LayerUse use, in FilterStep before, bool hasSlowChanges, int clip)
    {
        var target = GetPaintTarget(use.Mode);
        if (!hasSlowChanges)
        {
            target &= ~GpuPaintTarget.Dithered;
        }
        var result = CreateFilter(before, before.HalvingsX, before.HalvingsY, way: default);
        result.Step = new(before.HalvingsX > 0 ? 1 : 0, before.HalvingsY > 0 ? 1 : 0);
        result.Flags = GpuPaint.CreateFlags(GpuPaintKind.FilteredLayer, GradientSpread.Pad, GpuPaintSpace.Linear, target);
        var index = Paints.AddLastStep(result, filter.Matrix > 0 ? content.GetColorMatrix(filter) : null, filter.Color is { } color ? GetValues(color) : null);
        if (Paints.IsFull)
        {
            _commandsLeft = 0; // This was the last one that has a place
        }
        AddPage(Draws.Count, before, index);
        AddFinishedLayer(use, GetVisible(use.Pixels), new(index, _way.Width, _way.Height, -use.Opacity), isEffect: true, clip);
    }

    // Says which page a draw reads.
    private void AddPage(int draw, in FilterStep before, int filter)
    {
        Images.Add(draw, before.Page, filter, 1);
        before.Page.HasFilter = true;
    }

    // How a draw reads a step. Its place is moved in its own page, and 2^n of its pixels are one of the step, or 2^-n if they are larger.
    private static GpuFilter CreateFilter(in FilterStep before, int halvingsX, int halvingsY, Size32 way)
    {
        var (scaleX, scaleY) = (MathF.ScaleB(1, -halvingsX), MathF.ScaleB(1, -halvingsY));
        var (limits, border) = (before.Pixels.Offset(before.Way), before.RepeatsEdge ? 0.5f : -0.5f);
        return new()
        {
            Scale = new(scaleX, scaleY),
            Offset = new(before.Way.Width - way.Width * scaleX, before.Way.Height - way.Height * scaleY),
            Limits = new(limits.Left + border, limits.Top + border, limits.Right - border, limits.Bottom - border),
        };
    }
}
