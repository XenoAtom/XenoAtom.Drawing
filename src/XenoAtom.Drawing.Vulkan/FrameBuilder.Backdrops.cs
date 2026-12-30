// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The backdrops. The steps are the ones of a layer with a filter, but the first one reads the page into which the last one is drawn. So what is there
// must be finished before, and the plan interrupts its segment. In open layers, the first one reads a copy: what is below the outermost of them, and over it
// what they have until now, each one in its clip.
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
        var isFast = filter.BlurQuality.IsFast(_blurQuality);
        BlurPlan.AddStepsOfBackdrop(pixels.Offset(-_way), BlurEllipse.Create(filter.Deviation, transform), below.Drawn.Offset(-below.Way), ref _steps, isFast, _maxLength);
        AddPlaces();
        if (TryEndSamples(below) && !_steps[firstStep].Pixels.IsEmpty
            && TryFinishBelow(_steps[_steps.Count - 1].Pixels, below, readsBetween: _steps[_steps.Count - 2].Kind != FilterStepKind.Copy, out _, out var needsCopy))
        {
            AddStepsOfBackdrop(content, filter, below, needsCopy, pixels, firstStep, clip);
        }
        ContinueSeamless(); // Also if there was no room for the steps, and no draw has ended the interruption
        RemoveSteps(firstStep);
    }

    // Not inlined, so that other commands do not need its place on the stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdropOfLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var bounds = RectF64.Intersect(transform.TransformBounds(content.GetRect(command.Shape)), _clips[clip].Rect);
        if (!bounds.IsEmpty)
        {
            var below = _below; // A picture that a step draws can have layers with backdrops
            AddBackdropWithGraph(content, command, below, bounds.RoundOut(), clip);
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
        var below = new LayerBelow { Level = Layers.Level, Way = _way, Drawn = _cut, Matrix = GetMatrixInTarget(transform), PlaneToTarget = _planeToTarget, Mixing = Mixing, FirstOpen = count, EndOpen = count };
        while (below.FirstOpen > 0 && _openLayers.UnsafeGetRefAt(below.FirstOpen - 1) is var open && open.Level == below.Level)
        {
            (below.Level, below.Way, below.Drawn, below.FirstOpen) = (open.Level - 1, open.WayBelow, open.DrawnBelow, below.FirstOpen - 1);
        }
        return below;
    }

    // Each backdrop in a seamless layer ends its samples. Such a layer is always drawn whole, but what is below an open one is not: a part of a frame can have a
    // backdrop there that reads nothing. The samples must still end, or the edges of the layer would not be the ones of the whole frame.
    private bool TryEndSamples(in LayerBelow below)
    {
        foreach (ref readonly var open in GetOpenLayers(below))
        {
            if (Layers.IsSeamless(open.Level) && IsDrawn(open.Pixels.Offset(open.Way - open.WayBelow), open.Level) && !Layers.TryInterrupt(open.Level, Draws.Count))
            {
                return false;
            }
        }
        return true;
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

    // Copies the pixels that a step reads into a result of its own, with whole pixels. They are finished, and there are some. The copy is one of the steps, and
    // each of them gets a clip. Returns false if there is no room.
    private bool TryCopyBelow(in FilterStep step, in LayerBelow below, int stepCount, int group, out PassPlace copy)
    {
        copy = default;
        if (!TryReserveOpenLayers(GetOpenLayers(below), stepCount) || !Layers.TryBeginResult(GetSize(step), Draws.Count, isSeamless: false, [], out copy.Place.Page, out var topLeft, hasDepth: false))
        {
            return false;
        }
        SetPlace(step, topLeft, ref copy.Place);
        if (Layers.HasDrawsBefore(below.Level))
        {
            Layers.ReadBelow(below.Level, Draws.Count);
            AddStep(step with { Kind = FilterStepKind.Copy }, copy.Place, step, new() { Page = Layers.GetPage(below.Level), Way = below.Way }, group);
        }
        var isWhole = TryAddOpenLayers(below.FirstOpen, below.EndOpen, step.Pixels, copy.Place.Way);
        copy.Result = Layers.EndResult(Draws.Count);
        return isWhole;
    }

    // Each open layer is up to two draws: its pixels, and all that is in it if its clip cuts this. A clip with tiles needs one more. The clip is moved, with the
    // one for what is inside of all tiles, and the pixels can have one too.
    private bool TryReserveOpenLayers(ReadOnlySpan<OpenLayer> layers, int stepCount)
    {
        var (drawCount, clipCount, shapeCount) = (0, stepCount, 0L);
        foreach (ref readonly var layer in layers)
        {
            drawCount += HasTiles(layer.Clip) ? 3 : 2;
            clipCount += 3;
            shapeCount += 2 * _clips[layer.Clip].ShapeCount;
        }
        if (_commandsLeft < drawCount || _clips.Count > _maxClips - clipCount || Shapes.Count > _maxShapes - shapeCount || !HasPlaceForSteps(1 + 2 * layers.Length))
        {
            AddLimit(RenderLimitKinds.Shapes);
            return false;
        }
        _commandsLeft -= drawCount;
        return true;
    }

    // Draws what some open layers have until now, as if they ended here: the first one, and in it the others. The way moves the pixels to the place where they
    // go. Returns false if there is no room.
    private bool TryAddOpenLayers(int index, int end, Rect32 pixels, Size32 way)
    {
        for (; index < end && _openLayers.UnsafeGetRefAt(index).HasSomeOf(pixels); index++)
        {
            var layer = _openLayers.UnsafeGetRefAt(index);
            var (clip, drawn) = (_clips[layer.Clip], Rect32.Intersect(layer.Pixels, pixels.Offset(layer.WayBelow)));
            var isCut = clip.TileClip != 0 || !clip.Solid.Contains(drawn);
            if (isCut && HasDrawsInOpenLayers(index + 1, end))
            {
                // The clip cuts the pixels of all these layers together
                return TryAddLayerOfOpenLayers(index, end, drawn, way);
            }
            if (!Layers.HasDrawsBefore(layer.Level))
            {
                continue;
            }
            if (!HasPlaceForLayer())
            {
                return false;
            }
            Layers.ReadBelow(layer.Level, Draws.Count);
            var move = way - layer.WayBelow;
            AddPixelsOfPage(Layers.GetPage(layer.Level), layer.Way - way, drawn.Offset(move), MoveClip(layer.Clip, move, drawn.Offset(move)));
        }
        return true;
    }

    private bool HasDrawsInOpenLayers(int index, int end)
    {
        while (index < end && !Layers.HasDrawsBefore(_openLayers.UnsafeGetRefAt(index).Level))
        {
            index++;
        }
        return index < end;
    }

    // As TryAddOpenLayers, but the clip of the first one cuts all of them. The drawn pixels are the ones in the page of what is below it.
    private bool TryAddLayerOfOpenLayers(int index, int end, Rect32 drawn, Size32 way)
    {
        var layer = _openLayers.UnsafeGetRefAt(index);
        if (!HasPlaceForLayer() || !Layers.TryBeginLayer(new(drawn.Width, drawn.Height), Draws.Count, isSeamless: false, out var page, out var topLeft, hasDepth: false))
        {
            return false;
        }
        var place = new Rect32(topLeft.X, topLeft.Y, topLeft.X + drawn.Width, topLeft.Y + drawn.Height);
        var wayOfLayer = new Size32(topLeft.X - drawn.Left, topLeft.Y - drawn.Top) + layer.WayBelow;
        if (Layers.HasDrawsBefore(layer.Level))
        {
            Layers.ReadBelow(layer.Level, Draws.Count);
            AddPixelsOfPage(Layers.GetPage(layer.Level), layer.Way - wayOfLayer, place, AddClipOfLayer(place, place));
        }
        var isWhole = TryAddOpenLayers(index + 1, end, drawn.Offset(-layer.WayBelow), wayOfLayer);
        var hasDraws = Layers.HasDraws(Draws.Count);
        Layers.EndLayer(Draws.Count);
        if (!isWhole || !hasDraws || !HasPlaceForLayer())
        {
            return isWhole && !hasDraws;
        }
        var move = way - layer.WayBelow;
        AddPixelsOfPage(page, wayOfLayer - way, drawn.Offset(move), MoveClip(layer.Clip, move, drawn.Offset(move)));
        return true;
    }

    // Draws some pixels of a page as they are. The way goes from the pixels that are drawn to the ones of the page.
    private void AddPixelsOfPage(LayerPage page, Size32 way, Rect32 drawn, int clip)
    {
        var index = Paints.Add(ImagePaints.AsPaint(new() { Offset = new(way.Width, way.Height), Flags = (uint)GpuPaintKind.Layer | (uint)(Paints.Target & ~GpuPaintTarget.Dithered) << 16 }));
        Images.Add(Draws.Count, page, index, 1);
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
        var use = new LayerUse { Opacity = 1, Mode = BlendMode.Source, Group = Layers.AddGroup(), Mixing = Mixing, Pixels = pixels, Area = pixels };
        var last = firstStep + count;
        var source = new PassPlace { Place = new() { Page = Layers.GetPage(below.Level), Way = below.Way }, Result = ~below.Level };
        if (needsCopy && !TryCopyBelow(_steps[last], below, count + 1, use.Group, out source))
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

        /// <summary>How far its pixels are moved in its page.</summary>
        public Size32 Way;

        /// <summary>The pixels in its page that belong to it.</summary>
        public Rect32 Drawn;

        /// <summary>Moves the layer to these pixels, without the way in the page.</summary>
        public Matrix3x2F64 Matrix;

        /// <summary>Moves these pixels to the ones for which planes were prepared.</summary>
        public Matrix3x2F64 PlaneToTarget;

        /// <summary>How they are mixed.</summary>
        public ColorMixing Mixing;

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
        public Rect32 DrawnBelow;

        /// <summary>Gets whether it has one of some pixels, which are not moved.</summary>
        public readonly bool HasSomeOf(Rect32 pixels) => Pixels.IntersectsWith(pixels.Offset(WayBelow));
    }
}
