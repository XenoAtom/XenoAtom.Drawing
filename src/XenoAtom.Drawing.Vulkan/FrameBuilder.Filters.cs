// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The filters of layers. Each step of a blur is a layer around the one before it, which is all that it draws. So the plan gives them pages and passes
// as it does for all layers, and the steps of many blurs share them. The last step is the draw that shows a layer. FrameBuilder.Graphs.cs has the graphs,
// where several passes can read the same picture.
internal sealed partial class FrameBuilder
{
    // The steps of the filters that are open: each one from the last step to the content, and then the ones in this content.
    private UnsafeList<FilterStep> _steps = new();

    // Where each of these steps is, at the same index.
    private UnsafeList<FilterPlace> _places = new();

    // The pixels of a page are the ones of the target, or 2^n times as large, and moved by this much. Paints and the smaller copies of a blur begin at the
    // pixels of the target, so that it does not matter where the layer around them has its place.
    private Size32 _way;

    // The same for the paints. It is another one only if a filter moves its content so far that a float has no place for the pixels of the target.
    private Size32 _wayOfPaints;

    // What can be visible in what is drawn now, whatever clip there is.
    private FilterView _view;

    private readonly int _maxLength = (int)Math.Min(device?.Adapter.Limits.MaxRenderTargetSize ?? MinMaxLength, int.MaxValue);

    // The length that a texture can have on all devices.
    private const int MinMaxLength = FilterPlan.MinMaxLength;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddFilteredLayer(in PictureContent content, in PictureLayer layer, float opacity, in Matrix3x2F64 transform, int clip)
    {
        var (mode, area) = (layer.Style.BlendMode, _clips[clip].Pixels);
        var pixels = GetPixelsOfLayer(content.GetBoundsInPixels(layer, transform), layer.Style.Effects, clip);
        var visible = GetVisible(pixels);
        var isEmpty = true;
        if (!visible.IsEmpty && opacity >= Paint.MinAlpha)
        {
            var limits = GetLimits(_view);
            var use = new LayerUse { Opacity = opacity, Mode = mode, Group = Layers.AddGroup(), Mixing = Mixing, Pixels = pixels, Area = mode.ReachesOut() ? area : pixels };
            ChangeMixing(use.Mixing.GetInLayer(layer.Style));
            if (layer.Style.Filter.HasGraph)
            {
                AddGraph(content, layer, use, visible, limits, GetMatrixInTarget(transform), clip, out isEmpty);
            }
            else
            {
                AddBlur(content, layer, use, visible, limits, GetMatrixInTarget(transform), clip, out isEmpty);
            }
            ChangeMixing(use.Mixing);
        }
        if (isEmpty && mode.ReachesOut())
        {
            AddTransparent(mode, area, clip);
        }
    }

    private FilterLimits GetLimits(FilterView view) => new(view, Math.Max(2L * Layers.TargetSize.Width * Layers.TargetSize.Height, FilterPlan.MinMaxPixels), _maxLength);

    // Draws the short form of a filter, which also counts as a blur without one. The matrix moves the layer to the pixels of the target, not to the ones of
    // the page. Says whether the content is empty.
    private void AddBlur(in PictureContent content, in PictureLayer layer, in LayerUse use, Rect32 visible, in FilterLimits limits, in Matrix3x2F64 matrix, int clip, out bool isEmpty)
    {
        isEmpty = true;
        var (firstStep, back) = (_steps.Count, new Size32(-_way.Width, -_way.Height));
        var (effects, ellipse) = (layer.Style.Effects, BlurEllipse.Create(layer.Style.Filter.Deviation, matrix));
        var isFast = layer.Style.Filter.BlurQuality.IsFast(_blurQuality);
        var allPixels = default(Rect32);
        if (visible != use.Pixels && BlurPlan.TryAddSteps(layer.Bounds, layer.ClipReach, matrix, effects, use.Pixels.Offset(back), ellipse, limits, ref _steps, isFast))
        {
            allPixels = _steps[_steps.Count - 1].Pixels;
            _steps.UnsafeSetCount(firstStep);
        }
        if (BlurPlan.TryAddSteps(layer.Bounds, layer.ClipReach, matrix, effects, visible.Offset(back), ellipse, limits, ref _steps, isFast))
        {
            _steps.UnsafeGetRefAt(_steps.Count - 1).AllPixels = allPixels;
            AddPlaces();
            AddSteps(content, layer, use, firstStep, matrix, clip, out isEmpty);
            RemoveSteps(firstStep);
        }
    }

    // Gives the steps that were added their places, which are found when they begin.
    private void AddPlaces()
    {
        while (_places.Count < _steps.Count)
        {
            _places.Add(default);
        }
    }

    private void RemoveSteps(int firstStep)
    {
        Debug.Assert(_places.Count == _steps.Count);
        _steps.UnsafeSetCount(firstStep);
        _places.UnsafeSetCount(firstStep);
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
        var begun = BeginSteps(firstStep, count, NeedsDepth(content.GetContent(layer, isClosed: true), layer.Style.IsSeamless));
        var isVisible = false;
        if (begun == count)
        {
            var first = _steps[_steps.Count - 1];
            AddContentOfSteps(content, layer, first, _places[_steps.Count - 1], transform, BlurPlan.GetContentView(_view, layer.Style.Filter.GetReach(transform, _blurQuality), first), Matrix3x2F64.Identity);
            isEmpty = !Layers.HasDraws(Draws.Count);
            isVisible = !isEmpty && HasPlaceForSteps(count);
        }
        FinishSteps(content, layer.Style.Filter, use, firstStep, begun, isVisible, hasSlowChanges: count > 1 || (layer.Style.Effects & PictureEffects.HasSlowChanges) != 0, clip);
    }

    // Draws what is in the layer into the picture of the first step, which can have larger pixels than the target. The view says which can be visible.
    private void AddContentOfSteps(in PictureContent content, in PictureLayer layer, in FilterStep step, in FilterPlace place, in Matrix3x2F64 transform, FilterView view, in Matrix3x2F64 turn)
    {
        var matrix = transform * Matrix3x2F64.CreateScale(Math.ScaleB(1, -step.HalvingsX), Math.ScaleB(1, -step.HalvingsY)) * Matrix3x2F64.CreateTranslation(place.Way.Width, place.Way.Height);
        _below.Halvings = (step.HalvingsX, step.HalvingsY);
        var planeToTarget = _planeToTarget;
        if ((layer.Style.Effects & PictureEffects.HasPlanes) != 0)
        {
            _planeToTarget = GetPlaneToTarget(step.HalvingsX, step.HalvingsY, turn);
        }
        AddContent(content.GetContent(layer, isClosed: true), layer.Style.IsSeamless ? layer.GetContentInPixels(matrix) : null, isSeamless: false, isWhole: true, hasDepth: place.Page.HasDepth, matrix, place.Way, view, place.Clip);
        _planeToTarget = planeToTarget;
    }

    private bool TryReserveSteps(int draws, int clips)
    {
        if (_commandsLeft < draws || _clips.Count > _maxClips - clips)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return false;
        }
        _commandsLeft -= draws;
        return true;
    }

    private bool HasPlaceForSteps(int count) => HasPlaceForSteps(count, blurs: 1, itemCount: 0);

    // With the paints of all passes, their blurs and the items of their programs.
    private bool HasPlaceForSteps(int count, int blurs, int itemCount)
    {
        if (Paints.HasPlaceForFilter(count, blurs, itemCount) && Math.Max(Instances.Count, Solids.Count) <= _maxInstances - MaxInstancesPerFormula - count)
        {
            return true;
        }
        AddLimit(RenderLimitKinds.Shapes);
        return false;
    }

    // Begins the layers of some steps, each one in the one before it. Returns how many have a place.
    private int BeginSteps(int firstStep, int count, bool contentHasDepth = false)
    {
        var begun = 0;
        while (begun < count && TryBeginStep(_steps[firstStep + begun], ref _places.UnsafeGetRefAt(firstStep + begun), contentHasDepth && _steps[firstStep + begun].Kind == FilterStepKind.Content))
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
                AddStep(_steps[firstStep + i - 1], _places[firstStep + i - 1], _steps[firstStep + i], _places[firstStep + i], use.Group);
            }
        }
        if (begun > 0)
        {
            isVisible = isVisible && (use.Mode == BlendMode.SourceOver || TryBeginBlending(use.Mode, use.Area, Layers.Level - 1));
            Layers.EndLayer(Draws.Count);
        }
        if (isVisible)
        {
            AddLastStep(content, filter, use, _steps[firstStep], _places[firstStep], hasSlowChanges, clip);
        }
    }

    private bool TryBeginStep(in FilterStep step, ref FilterPlace place, bool hasDepth = false)
    {
        if (!Layers.TryBeginLayer(GetSize(step), Draws.Count, isSeamless: false, out place.Page, out var topLeft, hasDepth))
        {
            return false;
        }
        SetPlace(step, topLeft, ref place);
        return true;
    }

    // Nothing is read beyond a step that repeats its edge, so it has no border.
    private static int GetBorder(in FilterStep step) => step.RepeatsEdge ? 0 : BlurPlan.Border;

    private static Size32 GetSize(in FilterStep step) => new(step.Pixels.Width + 2 * GetBorder(step), step.Pixels.Height + 2 * GetBorder(step));

    private void SetPlace(in FilterStep step, Point32 topLeft, ref FilterPlace place)
    {
        var (border, pixels) = (GetBorder(step), step.Pixels);
        place.Way = new(topLeft.X + border - pixels.Left, topLeft.Y + border - pixels.Top);
        place.Clip = AddClipOfLayer(Rect32.Union(pixels, step.AllPixels).Offset(place.Way), pixels.Offset(place.Way));
    }

    // Draws a step from the one before it.
    private void AddStep(in FilterStep step, in FilterPlace place, in FilterStep before, in FilterPlace placeBefore, int group)
    {
        var (first, count) = step.Kind switch
        {
            FilterStepKind.Copy => default,
            FilterStepKind.Halve when step.IsFast => default,
            FilterStepKind.Halve => Paints.AddTapsToHalve(),
            _ => Paints.AddTaps(step),
        };
        var filter = CreateFilter(before, placeBefore.Way, before.HalvingsX - step.HalvingsX, before.HalvingsY - step.HalvingsY, place.Way);
        filter.Step = step.Kind switch
        {
            FilterStepKind.BlurRows or FilterStepKind.BlurColumns when step.Blur.Slope != 0 => Vector2.One,
            FilterStepKind.BlurRows => Vector2.UnitX,
            FilterStepKind.BlurColumns => Vector2.UnitY,
            _ => new(filter.Scale.X - 1, filter.Scale.Y - 1),
        };
        (filter.FirstStop, filter.Count) = ((uint)first, (uint)count);
        var paint = Paints.Add(filter);
        AddPage(Draws.Count, placeBefore.Page, paint);
        AddDrawOfStep(step, place, paint, BlendWay.Filter, second: null, group);
    }

    // Fills the pixels of a step with its paint.
    private void AddDrawOfStep(in FilterStep step, in FilterPlace place, int paint, BlendWay way, LayerPage? second, int group)
    {
        var (draw, pixels) = (Draws.Count, step.Pixels.Offset(place.Way));
        AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, AddDraw(new(paint, 0, 0, -1), pixels.TopLeft, place.Clip), isOpaque: false, place.Clip);
        Layers.AddUse(new() { Mode = BlendMode.SourceOver, Way = way, FirstDraw = draw, EndDraw = Draws.Count, Pixels = pixels, Group = group, Second = second });
    }

    // Shows the finished layer. Its colors are changed to the ones of what is around it, so it never has to read that.
    private void AddLastStep(in PictureContent content, in PictureLayerFilter filter, in LayerUse use, in FilterStep before, in FilterPlace placeBefore, bool hasSlowChanges, int clip)
    {
        var mixing = Mixing;
        ChangeMixing(use.Mixing);
        var target = GetPaintTarget(use.Mode);
        if (!hasSlowChanges)
        {
            target &= ~GpuPaintTarget.Dithered;
        }
        var result = CreateFilter(before, placeBefore.Way, before.HalvingsX, before.HalvingsY, _way - _wayOfPaints);
        result.Step = new(before.HalvingsX > 0 ? 1 : 0, before.HalvingsY > 0 ? 1 : 0);
        result.Flags = GpuPaint.CreateFlags(GpuPaintKind.FilteredLayer, GradientSpread.Pad, target);
        if (before.IsFast && (before.HalvingsX > 0 || before.HalvingsY > 0))
        {
            result.Count |= (uint)GpuFilterColors.FastBlur;
        }
        var index = Paints.AddLastStep(result, filter.Matrix > 0 ? content.GetColorMatrix(filter) : null, filter.IsLuminanceMask, filter.Color is { } color ? GetValues(color) : null, use.Mixing.GetConversionFrom(mixing.BlendSpace));
        if (Paints.IsFull)
        {
            _commandsLeft = 0; // This was the last one that has a place
        }
        AddPage(Draws.Count, placeBefore.Page, index);
        AddFinishedLayer(use, GetVisible(use.Pixels), new(index, _wayOfPaints.Width, _wayOfPaints.Height, -use.Opacity), isEffect: true, clip);
        ChangeMixing(mixing);
    }

    // Says which page a draw reads.
    private void AddPage(int draw, LayerPage page, int filter)
    {
        Images.Add(draw, page, filter, 1);
        page.HasFilter = true;
    }

    // How a draw reads a step. Its place is moved in its own page, and 2^n of its pixels are one of the step, or 2^-n if they are larger. Both ways can be so long
    // that a shader has no exact numbers for them, but not for what is left of them.
    private static GpuFilter CreateFilter(in FilterStep before, Size32 wayBefore, int halvingsX, int halvingsY, SizeF64 way)
    {
        var (scaleX, scaleY) = (Math.ScaleB(1, -halvingsX), Math.ScaleB(1, -halvingsY));
        var (limits, border) = (before.Pixels.Offset(wayBefore), before.RepeatsEdge ? 0.5f : -0.5f);
        return new()
        {
            Scale = new((float)scaleX, (float)scaleY),
            Offset = new((float)(wayBefore.Width - way.Width * scaleX), (float)(wayBefore.Height - way.Height * scaleY)),
            Limits = new(limits.Left + border, limits.Top + border, limits.Right - border, limits.Bottom - border),
            Flags = (uint)GpuPaintKind.FilteredLayer,
        };
    }

    /// <summary>Where the picture of a step is: the page of a layer, how far its pixels are moved there, and a clip around them.</summary>
    private struct FilterPlace
    {
        public LayerPage Page;
        public Size32 Way;
        public int Clip;
    }
}
