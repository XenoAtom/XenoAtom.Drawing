// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The backdrops. The steps are the ones of a layer with a filter, but the first one reads the page into which the last one is drawn. So what is there
// must be finished before, and the plan interrupts its segment. In open layers, the first one reads a copy: what is below the outermost of them, and what
// each of them has until now over it.
internal sealed partial class FrameBuilder
{
    // The layers with LayerOptions.IsOpenToBackdrops around what is drawn now. The ones that follow each other without another layer between them belong together.
    private UnsafeList<OpenLayer> _openLayers = new();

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
        var (firstStep, below) = (_steps.Count, GetBelow(transform));
        BlurPlan.AddStepsOfBackdrop(pixels.Offset(-_way), BlurEllipse.Create(filter.Deviation, transform), below.Drawn.Offset(-below.Way), ref _steps);
        AddPlaces();
        if (TryFinishBelow(_steps[_steps.Count - 1].Pixels, below, readsBetween: _steps[_steps.Count - 2].Kind != FilterStepKind.Copy, out _, out var needsCopy))
        {
            AddStepsOfBackdrop(content, filter, below, needsCopy, pixels, firstStep, clip);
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
    // that has a backdrop gets a transparent pixel on each other side.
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

    // What is drawn next can be a backdrop, or a layer with one. This remembers what lies below it.
    private LayerBelow GetBelow(in Matrix3x2F64 transform)
    {
        var count = _openLayers.Count;
        var below = new LayerBelow { Level = Layers.Level, Way = _way, View = _view, Drawn = _cut, Matrix = GetMatrixInTarget(transform), FirstOpen = count, EndOpen = count };
        while (below.FirstOpen > 0 && _openLayers.UnsafeGetRefAt(below.FirstOpen - 1) is var open && open.Level == below.Level)
        {
            (below.Level, below.Way, below.View, below.Drawn, below.FirstOpen) = (open.Level - 1, open.WayBelow, open.ViewBelow, open.DrawnBelow, below.FirstOpen - 1);
        }
        return below;
    }

    // Finishes the pixels that a backdrop reads, in all layers that have some of them. Returns false if there is nothing, or no room. The first step reads a
    // copy if there are open layers, or if it reads between the pixels of a frame whose format has no linear filtering.
    private bool TryFinishBelow(Rect32 pixels, in LayerBelow below, bool readsBetween, out bool isEmpty, out bool needsCopy)
    {
        var isFinished = TryFinishBelow(pixels.Offset(below.Way), below.Level, out isEmpty);
        needsCopy = readsBetween && !isEmpty && below.Level == 0 && Layers.FramePage.Target is { } target && target.Texture.Format != LayerTargets.Format;
        foreach (ref readonly var open in GetOpenLayers(below))
        {
            if (!open.HasSomeOf(pixels))
            {
                continue;
            }
            var isFinishedHere = TryFinishBelow(pixels.Offset(open.Way), open.Level, out var isEmptyHere);
            if (!isEmptyHere)
            {
                isFinished = isFinishedHere && (isEmpty || isFinished);
                (isEmpty, needsCopy) = (false, true);
            }
        }
        return isFinished;
    }

    private ReadOnlySpan<OpenLayer> GetOpenLayers(in LayerBelow below) => _openLayers.AsSpan()[below.FirstOpen..below.EndOpen];

    // Copies the pixels that a step reads into a result of its own, with whole pixels. They are finished, and there are some. Returns false if there is no room.
    private bool TryCopyBelow(in FilterStep step, in LayerBelow below, int group, out PassPlace copy)
    {
        copy = default;
        var open = GetOpenLayers(below);
        if (!HasPlaceForSteps(1 + open.Length) || !HasPlaceForOpenLayers(open) || !Layers.TryBeginResult(GetSize(step), Draws.Count, isSeamless: false, [], out copy.Place.Page, out var topLeft))
        {
            return false;
        }
        SetPlace(step, topLeft, ref copy.Place);
        if (Layers.HasDrawsBefore(below.Level))
        {
            Layers.ReadBelow(below.Level);
            AddStep(step with { Kind = FilterStepKind.Copy }, copy.Place, step, new() { Page = Layers.GetPage(below.Level), Way = below.Way }, group);
        }
        for (var i = below.FirstOpen; i < below.EndOpen; i++)
        {
            AddOpenLayer(_openLayers[i], step.Pixels, copy.Place);
        }
        copy.Result = Layers.EndResult(Draws.Count);
        return true;
    }

    // Each one is a draw with a clip that is moved: the clip itself, and the one for what is inside of all tiles.
    private bool HasPlaceForOpenLayers(ReadOnlySpan<OpenLayer> layers)
    {
        var (shapeCount, hasDraws) = (0L, true);
        foreach (ref readonly var layer in layers)
        {
            shapeCount += 2 * _clips[layer.Clip].ShapeCount;
            hasDraws = hasDraws && TryReserveDraws(layer.Clip);
        }
        if (hasDraws && _clips.Count + 2 * layers.Length < _maxClips && Shapes.Count + shapeCount <= _maxShapes)
        {
            return true;
        }
        AddLimit(RenderLimitKinds.Shapes);
        return false;
    }

    // Draws what an open layer has until now, as if it ended here.
    private void AddOpenLayer(in OpenLayer layer, Rect32 pixels, in FilterPlace place)
    {
        if (!layer.HasSomeOf(pixels) || !Layers.HasDrawsBefore(layer.Level))
        {
            return;
        }
        Layers.ReadBelow(layer.Level);
        var (move, way) = (place.Way - layer.WayBelow, layer.Way - place.Way);
        var drawn = pixels.Offset(place.Way);
        var clip = MoveClip(layer.Clip, move, drawn);
        var index = Paints.Add(ImagePaints.AsPaint(new() { Offset = new(way.Width, way.Height), Flags = (uint)GpuPaintKind.Layer | (uint)(Paints.Target & ~GpuPaintTarget.Dithered) << 16 }));
        Images.Add(Draws.Count, Layers.GetPage(layer.Level), index, 1);
        drawn = Rect32.Intersect(layer.Pixels.Offset(move), drawn);
        AddSolid(new(0, 0, drawn.Width, drawn.Height), drawn.TopLeft, AddDraw(new(index, 0, 0, -1), drawn.TopLeft, clip), isOpaque: false, clip);
    }

    // Finishes what is below some pixels. Several backdrops beside each other read the same page. Returns false if there is nothing, or no room.
    private bool TryFinishBelow(Rect32 pixels, int level, out bool isEmpty)
    {
        var isDrawn = IsDrawn(pixels, level);
        isEmpty = !isDrawn && !Layers.HasDrawsBefore(level);
        return !isEmpty && (!(isDrawn || Layers.IsSeamless(level)) || Layers.TryInterrupt(level, Draws.Count));
    }

    private void AddStepsOfBackdrop(in PictureContent content, in PictureLayerFilter filter, in LayerBelow below, bool needsCopy, Rect32 pixels, int firstStep, int clip)
    {
        // What it reads has a page already, if it is no copy. Each other step is a draw, and the last one is the one of the command.
        var (count, copyCount) = (_steps.Count - firstStep - 1, needsCopy ? 1 : 0);
        if (!TryReserveSteps(count + copyCount, count + copyCount))
        {
            return;
        }
        var use = new LayerUse { Opacity = 1, Mode = BlendMode.Source, Group = Layers.AddGroup(), Pixels = pixels, Area = pixels };
        var last = firstStep + count;
        var source = new PassPlace { Place = new() { Page = Layers.GetPage(below.Level), Way = below.Way }, Result = ~below.Level };
        if (needsCopy && !TryCopyBelow(_steps[last], below, use.Group, out source))
        {
            return;
        }
        var begun = BeginSteps(firstStep, count);
        var isVisible = begun == count && HasPlaceForSteps(count + 1);
        if (isVisible)
        {
            ReadPass(source);
            _places[last] = source.Place;
            AddStep(_steps[last - 1], _places[last - 1], _steps[last], _places[last], use.Group);
        }
        FinishSteps(content, filter, use, firstStep, begun, isVisible, hasSlowChanges: filter.Deviation > 0, clip);
    }

    /// <summary>What lies below a backdrop: the target, or the innermost layer around it that is not open.</summary>
    private struct LayerBelow
    {
        /// <summary>How many layers are around what is below.</summary>
        public int Level;

        /// <summary>How far its pixels are moved in its page, and how many of them can be visible.</summary>
        public Size32 Way;
        public Size32 View;

        /// <summary>The pixels in its page that belong to it.</summary>
        public Rect32 Drawn;

        /// <summary>Moves the layer to these pixels, without the way in the page.</summary>
        public Matrix3x2F64 Matrix;

        /// <summary>How often the columns and the rows of the layer are halved.</summary>
        public (int X, int Y) Halvings;

        /// <summary>The open layers that it also sees: the first one, which is drawn over the target or the layer, and the one after the last.</summary>
        public int FirstOpen;
        public int EndOpen;
    }

    /// <summary>A layer that has begun, and in which a backdrop also sees what is below the layer.</summary>
    private struct OpenLayer
    {
        /// <summary>How many layers are around what is in it.</summary>
        public int Level;

        /// <summary>How far its pixels are moved in its page.</summary>
        public Size32 Way;

        /// <summary>Its pixels in the page of what is below it, and the clip around it there.</summary>
        public Rect32 Pixels;
        public int Clip;

        /// <summary>What <see cref="LayerBelow"/> has for what is below it.</summary>
        public Size32 WayBelow;
        public Size32 ViewBelow;
        public Rect32 DrawnBelow;

        /// <summary>Gets whether it has one of some pixels, which are not moved.</summary>
        public readonly bool HasSomeOf(Rect32 pixels) => Pixels.IntersectsWith(pixels.Offset(WayBelow));
    }
}
