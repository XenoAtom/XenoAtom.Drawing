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
        var (filter, firstStep) = (content.GetBackdrop(command.Shape), _steps.Count);
        var back = new Size32(-_way.Width, -_way.Height);
        // The frame can have a format without linear filtering. Copy its pixels with texelFetch before any blur or halving.
        var needsCopy = Layers.Level == 0 && Layers.FramePage.Target is { } target && target.Texture.Format != LayerTargets.Format;
        BlurPlan.AddStepsOfBackdrop(pixels.Offset(back), BlurEllipse.Create(filter.Deviation, transform), _cut.Offset(back), ref _steps, needsCopy);
        AddPlaces();
        if (TryFinishBelow(_steps[_steps.Count - 1].Pixels.Offset(_way)))
        {
            AddStepsOfBackdrop(content, filter, pixels, firstStep, clip);
            if (_isSeamless && !Layers.IsSeamless(Layers.Level))
            {
                // There was no room for the steps, so no draw has ended the interruption.
                Layers.ContinueSeamless(Draws.Count);
            }
        }
        RemoveSteps(firstStep);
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

    // Finishes what is below some pixels. Several backdrops beside each other read the same page. Returns false if there is nothing.
    private bool TryFinishBelow(Rect32 pixels)
    {
        var level = Layers.Level;
        var isDrawn = IsDrawn(pixels, level);
        return (isDrawn || Layers.HasDrawsBefore(level)) && (!(isDrawn || Layers.IsSeamless(level)) || Layers.TryInterrupt(level, Draws.Count));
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
