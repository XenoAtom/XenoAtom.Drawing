// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// The backdrops. The steps are the ones of a layer with a filter, but the first one reads the page into which the last one is drawn. So what is there
// must be finished before, and the plan interrupts its segment.
internal sealed partial class FrameBuilder
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdrop(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var bounds = RectF64.Intersect(transform.TransformBounds(content.GetRect(command.Shape)), _clips[clip].Rect);
        var pixels = bounds.IsEmpty ? default : GetVisible(bounds.RoundOut());
        if (pixels.IsEmpty)
        {
            return;
        }
        var filter = content.GetBackdrop(command.Shape);
        if (filter.HasGraph)
        {
            AddBackdropWithGraph(content, command, GetBelow(transform), bounds.RoundOut(), clip);
            ContinueSeamless();
            return;
        }
        var firstStep = _steps.Count;
        var back = new Size32(-_way.Width, -_way.Height);
        BlurPlan.AddStepsOfBackdrop(pixels.Offset(back), BlurEllipse.Create(filter.Deviation, transform), _cut.Offset(back), ref _steps);
        AddPlaces();
        if (TryFinishBelow(_steps[_steps.Count - 1].Pixels.Offset(_way), Layers.Level, out _))
        {
            AddStepsOfBackdrop(content, filter, pixels, firstStep, clip);
            ContinueSeamless(); // If there was no room for the steps, no draw has ended the interruption
        }
        RemoveSteps(firstStep);
    }

    // Not inlined, so that other commands do not need its place on the stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdropOfLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var bounds = RectF64.Intersect(transform.TransformBounds(content.GetRect(command.Shape)), _clips[clip].Rect);
        if (!bounds.IsEmpty)
        {
            AddBackdropWithGraph(content, command, _below, bounds.RoundOut(), clip);
        }
    }

    private void ContinueSeamless()
    {
        if (_isSeamless && !Layers.IsSeamless(Layers.Level))
        {
            Layers.ContinueSeamless(Draws.Count);
        }
    }

    private static bool HasBackdrop(PictureEffects effects) => (effects & PictureEffects.HasBackdrop) != 0;

    // The pixels of a layer in a clip. A layer ends where its content ends, but a backdrop repeats the last pixels only where the clip cuts it. So one
    // that has a backdrop gets a transparent pixel on each other side. The page cuts even a slanted shadow at these bounds;
    // PictureComparer accounts for moving that cut when another shape changes the size of the layer.
    private Rect32 GetPixelsOfLayer(RectF64 bounds, PictureEffects effects, int clip)
    {
        bounds = RectF64.Intersect(bounds, _clips[clip].Rect);
        if (bounds.IsEmpty)
        {
            return default;
        }
        var pixels = bounds.RoundOut();
        return HasBackdrop(effects) ? Rect32.Intersect(pixels.Inflate(1), _clips[clip].Pixels) : pixels;
    }

    // Finishes what is below some pixels. Several backdrops beside each other read the same page. Returns false if there is nothing, or no room.
    private bool TryFinishBelow(Rect32 pixels, int level, out bool isEmpty)
    {
        var isDrawn = IsDrawn(pixels, level);
        isEmpty = !isDrawn && !Layers.HasDrawsBefore(level);
        return !isEmpty && (!(isDrawn || Layers.IsSeamless(level)) || Layers.TryInterrupt(level, Draws.Count));
    }

    private void AddStepsOfBackdrop(in PictureContent content, in PictureLayerFilter filter, Rect32 pixels, int firstStep, int clip)
    {
        // What it reads has a page already. Each other step is a draw, and the last one is the one of the command.
        var (level, count) = (Layers.Level, _steps.Count - firstStep - 1);
        if (!TryReserveSteps(count, count))
        {
            return;
        }
        var use = new LayerUse { Opacity = 1, Mode = BlendMode.Source, Group = Layers.AddGroup(), Pixels = pixels, Area = pixels };
        var begun = BeginSteps(firstStep, count);
        var isVisible = begun == count && HasPlaceForSteps(count + 1);
        if (isVisible)
        {
            Layers.ReadBelow(level);
            (_places[firstStep + count].Page, _places[firstStep + count].Way) = (Layers.GetPage(level), _way);
            var last = firstStep + count;
            AddStep(_steps[last - 1], _places[last - 1], _steps[last], _places[last], use.Group);
        }
        FinishSteps(content, filter, use, firstStep, begun, isVisible, hasSlowChanges: filter.Deviation > 0, clip);
    }
}
