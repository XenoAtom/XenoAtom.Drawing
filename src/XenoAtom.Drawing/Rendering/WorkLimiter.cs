// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// Cuts the pictures that cost more than their limit: see <see cref="PictureRecorder.Draw(Picture, in Matrix3x2F64, long)"/>. It comes before anything else in a
/// frame looks at a picture, and both renderers only see what is left. So they need no limit in their loops, and the same commands are missing in both.
/// </summary>
/// <remarks>
/// <para>
/// First it asks what a picture costs with everything visible, which the picture knows. Then it asks what the part costs that can be seen, with blocks of commands that
/// the picture knows too. Both can only say that all of it surely fits. If they do not, it looks at the commands one by one, in the order in which they are drawn. The
/// first one that does not fit and all after it are left out. It only pays for a whole block if nobody sees any of it, because then the price is exactly the same. So
/// the cut is at the same place in each frame, whatever a picture already knows.
/// </para>
/// <para>
/// It looks at the whole target, also if a frame only draws an area of it, so that a cut never moves because of the area.
/// </para>
/// <para>
/// A cut picture has the lists of its source, and only what is different is in lists of its own: see <see cref="PictureCuts"/>. They are used again in the next frame.
/// </para>
/// </remarks>
internal sealed partial class WorkLimiter
{
    // How many commands it looks at to find the limits in a content that has none itself. A renderer does not draw so many. To begin with another content, or to cut
    // a picture, takes as long as to look at some more.
    private const long MaxVisits = 1 << 24;
    private const long VisitsOfContent = 32;
    private const long VisitsOfCut = 256;

    // What costs less than this part of a limit is not measured exactly at the edges of the window.
    private const double PartOfSmall = 1.0 / 4096;

    // Sums of the same prices in another order are not exactly the same. What fits with this margin fits in any order.
    private const double SurelyFits = 1 - 1.0 / (1 << 20);

    // Instead of the index of a layer, for commands of a space that are not in a plane. The picture has no blocks for them.
    private const int RunOfSpace = -2;

    // A little more than a renderer moves a glyph or an edge, so that it never sees what counts as hidden here.
    private const double Room = 4;

    // Without a GPU, a target ends with a whole cell of 16 pixels. A renderer looks into the pictures and layers that are there, although nobody sees them.
    private const double RestOfCell = 15;

    private readonly List<Picture> _pictures = [];
    private readonly List<PictureLayers> _layers = [];
    private int _pictureCount;
    private int _layersCount;

    // What is different in the contents around the current command, and how many shapes their clips have.
    private UnsafeList<Change> _changes = new();
    private UnsafeList<byte> _clipShapes = new();

    // Each picture with a limit pays once for an image, whether one around it does or not. So its cut does not depend on what is around it.
    private UnsafeHashSet<(long Image, double Headroom, int Payer)> _images = new();
    private UnsafeHashSet<(ImagePattern Pattern, int Payer)> _patterns = new();
    private int _payer;
    private int _payerCount;

    /// <summary>Whether it looks at the commands one by one, also if a picture surely fits. The result is the same, only slower: tests compare both.</summary>
    public bool IsExact { get; init; }

    private FrameSlots? _slots;
    private PictureEffects _effects;
    private bool _isLimited;
    private bool _isEstimate;
    private double _left;
    private double _small;
    private long _visitsLeft;

    /// <summary>Gets what is left of a content after all limits in it.</summary>
    /// <param name="content">What a renderer draws. It has <see cref="PictureEffects.HasLimits"/>.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="size">The size of the whole target.</param>
    /// <param name="slots">What the slots show in this frame.</param>
    /// <returns>The same content if everything fits. Otherwise one that is only there until <see cref="Clear"/>.</returns>
    public PictureContent Limit(in PictureContent content, in Matrix3x2F64 matrix, Size32 size, FrameSlots slots)
    {
        PictureLayers? overlay = null;
        var rest = Find(content, matrix, size, slots, ref overlay);
        if (!rest.IsChanged)
        {
            return _effects == PictureEffects.None ? content : content with { Effects = content.Effects | _effects };
        }
        var first = TakeCommands(content, ref rest, ref overlay);
        return PictureCut.Apply(content, null, overlay, first, rest.CommandCount, rest.ClipCount) with { Effects = content.Effects | _effects };
    }

    /// <summary>
    /// The same for a picture that is drawn as an image. A renderer can have fewer pixels for it, but the price is always the one of the pixels that the image has.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="slots">What the slots show in this frame.</param>
    public Picture Limit(PictureImage image, FrameSlots slots)
    {
        var picture = image.Picture;
        if ((picture.Effects & PictureEffects.HasLimits) == 0)
        {
            return picture;
        }
        PictureLayers? overlay = null;
        var content = picture.Content;
        var rest = Find(content, image.GetMatrix(image.PixelSize), image.PixelSize, slots, ref overlay);
        if (!rest.IsChanged && _effects == PictureEffects.None)
        {
            return picture;
        }
        var first = TakeCommands(content, ref rest, ref overlay);
        return CreatePicture(picture, overlay, first, rest, _effects);
    }

    /// <summary>Forgets the cut pictures, after the frame that draws them.</summary>
    public void Clear()
    {
        for (; _pictureCount > 0; _pictureCount--)
        {
            _pictures[_pictureCount - 1].EndCut();
        }
        for (; _layersCount > 0; _layersCount--)
        {
            _layers[_layersCount - 1].EndCut();
        }
        _patterns.Clear(); // Or it would keep them alive
        _slots = null;
    }

    private Rest Find(in PictureContent content, in Matrix3x2F64 matrix, Size32 size, FrameSlots slots, ref PictureLayers? overlay)
    {
        _changes.Clear();
        _clipShapes.Clear();
        _images.Clear();
        _patterns.Clear();
        (_slots, _effects, _isLimited, _isEstimate, _left, _small, _visitsLeft) = (slots, PictureEffects.None, false, false, double.PositiveInfinity, double.PositiveInfinity, MaxVisits);
        (_payer, _payerCount) = (0, 0);
        (_part, _hasBackdrops) = (new((double)size.Width / PartsPerSide, (double)size.Height / PartsPerSide), false);
        _look = WorkPrices.ItemInRow * (_part.Height / CellSize + 2); // A part can begin and end in the middle of a row of cells
        var all = new RectF64(0, 0, size.Width, size.Height);
        return matrix.IsFinite ? WalkAlone(content, -1, new(matrix, all, all), Modes.Cuts, ref overlay) : Rest.GetAll(content, 0);
    }

    // Looks at the commands of a picture or of a layer, and says what is left of them. The changes are in the list until TakeCommands gets them.
    private Rest Walk(in PictureContent content, int layer, in Space space, Modes modes, ref PictureLayers? overlay)
    {
        var rest = Rest.GetAll(content, _changes.Count);
        var isPaid = (modes & Modes.Pays) != 0;
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack() || (!_isLimited && (_visitsLeft -= content.Commands.Length + VisitsOfContent) < 0))
        {
            // It is as if the first command did not fit
            _effects |= (modes & Modes.Cuts) == 0 ? PictureEffects.None : _isLimited || _visitsLeft >= 0 ? PictureEffects.LacksPicture : PictureEffects.IsCut;
            (rest.CommandCount, rest.ClipCount, rest.IsChanged, rest.Reason) = (0, 0, true, _isLimited ? Reasons.Limit : Reasons.OwnLimit);
            return rest;
        }

        var firstShape = _clipShapes.Count;
        var blocks = isPaid && !IsExact && layer != RunOfSpace ? PictureWork.Get(content.Owner!).GetBlocks(content, layer, isOnlyForNextFrames: !_isEstimate) : null;
        var (clipsPaid, clipsUsed) = (0, 0);
        var commands = content.Commands;
        for (var i = 0; i < commands.Length; i++)
        {
            if (blocks is not null && i % WorkBlocks.Length == 0 && TryPayBlock(content, blocks[i], commands.Slice(i, Math.Min(WorkBlocks.Length, commands.Length - i)), space, ref clipsPaid))
            {
                clipsUsed = Math.Max(clipsUsed, blocks[i].ClipCount);
                i += WorkBlocks.Length - 1;
                continue;
            }

            ref readonly var command = ref commands[i];
            if (!isPaid && !HasLimit(content, command))
            {
                continue;
            }
            var isStopped = isPaid && command.Clip > clipsPaid && !TryPayClips(content, command.Clip, space, ref clipsPaid);
            if (isPaid && !isStopped)
            {
                for (var clip = _clipShapes.Count - firstShape; clip < command.Clip; clip++)
                {
                    _clipShapes.Add(CommandWork.GetClipShapes(content, clip, _clipShapes.AsSpan()[firstShape..]));
                }
            }
            if (isPaid && !isStopped && CommandWork.IsShape(command))
            {
                // Most commands need no more than this
                if (TryPayShape(content, command, command.Clip == 0 ? 0 : _clipShapes[firstShape + command.Clip - 1], space))
                {
                    clipsUsed = Math.Max(clipsUsed, command.Clip);
                    continue;
                }
                isStopped = true;
            }
            var changed = command;
            var step = isStopped ? Step.Stop : Take(content, command, firstShape, space, modes, ref overlay, ref changed);
            if (step == Step.Keep)
            {
                clipsUsed = Math.Max(clipsUsed, command.Clip);
                continue;
            }

            rest.IsChanged = true;
            if (step is Step.Change or Step.Remove or Step.ChangeAndStop)
            {
                clipsUsed = Math.Max(clipsUsed, command.Clip);
                _changes.Add(new(i, step != Step.Remove, changed));
                _effects |= step == Step.Remove ? PictureEffects.IsCut : PictureEffects.None; // A changed one can only lack clips that nobody uses
            }
            if (step is Step.Change or Step.Remove)
            {
                continue;
            }
            _effects |= (modes & Modes.Cuts) != 0 ? PictureEffects.IsCut : PictureEffects.None;
            (rest.CommandCount, rest.ClipCount) = (step == Step.ChangeAndStop ? i + 1 : i, clipsUsed);
            rest.Reason = step == Step.StopByOwnLimit ? Reasons.OwnLimit : Reasons.Limit;
            _clipShapes.UnsafeSetCount(firstShape);
            return rest;
        }
        if (isPaid && !TryPayClips(content, content.Clips.Length, space, ref clipsPaid))
        {
            // Nobody sees the clips that are left, but a renderer would look at them
            (rest.ClipCount, rest.IsChanged) = (clipsUsed, true);
            if ((modes & Modes.Cuts) == 0)
            {
                rest.Reason = Reasons.Limit;
            }
        }
        _clipShapes.UnsafeSetCount(firstShape);
        return rest;
    }

    // Whether a renderer can look into something at a place
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsNear(RectF64 bounds, RectF64 visible)
        => !RectF64.Intersect(new(bounds.Left - RestOfCell, bounds.Top - RestOfCell, bounds.Right, bounds.Bottom), visible).IsEmpty;

    // Whether there can be a limit in something whose price nobody asks for.
    private static bool HasLimit(in PictureContent content, in PictureCommand command)
    {
        const PictureEffects limits = PictureEffects.HasLimits;
        switch (command.Kind)
        {
            case PictureCommandKind.Picture:
                return command.MaxWork > 0 || (content.GetPicture(command).Effects & limits) != 0;
            case PictureCommandKind.Layer:
                return (content.GetLayer(command).Style.Effects & limits) != 0 || HasLimitInFilter(content, command);
            case PictureCommandKind.Plane:
                return (content.GetPlaneLayer(content.GetPlane(command)).Style.Effects & limits) != 0;
            case PictureCommandKind.Space:
                return (content.GetSpaceLayer(content.GetSpace(command)).Style.Effects & limits) != 0;
            case PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                return HasLimitInFilter(content, command);
            default:
                return false;
        }

        static bool HasLimitInFilter(in PictureContent content, in PictureCommand command)
            => content.GetGraphWithPictures(command) is { } graph && (graph.EffectsOfPictures & limits) != 0;
    }

    private Step Take(in PictureContent content, in PictureCommand command, int firstShape, in Space space, Modes modes, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        var isPaid = (modes & Modes.Pays) != 0;
        if (isPaid && command.Kind == PictureCommandKind.Space && !TryPay(content.GetSpace(command).ChildCount * WorkPrices.HiddenCommand))
        {
            return Step.Stop; // Only all its planes say where a space is
        }
        var visible = content.GetVisible(command, space.Matrix, space.Visible);
        var bounds = content.GetBoundsInPixels(command, space.Matrix).Inflate(Room);
        var seen = RectF64.Intersect(bounds, visible);
        if (seen.IsEmpty && !(command.Kind is PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space && IsNear(bounds, visible)))
        {
            return TryPay(WorkPrices.HiddenCommand) ? Step.Keep : Step.Stop;
        }
        var inner = new Space(content.GetTransform(command.Transform) * space.Matrix, visible, space.Target);
        switch (command.Kind)
        {
            case PictureCommandKind.Picture:
                return TakePicture(content, command, inner, seen, visible.Contains(bounds), modes, ref overlay, ref changed);
            case PictureCommandKind.Layer:
                return TakeLayer(content, command, space, inner, modes, ref overlay, ref changed);
            case PictureCommandKind.Plane:
                return TakePlane(content, command, inner, modes, ref overlay, ref changed);
            case PictureCommandKind.Space:
                return TakeSpace(content, command, inner, RectF64.Intersect(bounds, inner.Target), modes);
        }

        if (isPaid)
        {
            if (_hasBackdrops && command.Kind is PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer && !TryPayBelow(content, command, inner.Matrix, space, seen))
            {
                return Step.Stop;
            }
            var shapes = command.Clip == 0 ? 0 : _clipShapes[firstShape + command.Clip - 1];
            if (!TryPayCommand(content, command, inner.Matrix, shapes, space, seen, visible.Contains(bounds)) || (command.HasSource && !TryPayImage(content, command, inner.Matrix)))
            {
                return Step.Stop;
            }
        }
        return content.GetGraphWithPictures(command) is { } graph ? TakePicturesOfFilter(content, command, graph, space, inner.Matrix, modes) : Step.Keep;
    }

    private Step TakePicture(in PictureContent content, in PictureCommand command, in Space inner, RectF64 seen, bool isComplete, Modes modes, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        var picture = content.GetPicture(command);
        if (command.MaxWork > 0)
        {
            return TakeLimited(picture, command, inner, seen, modes, content, ref overlay, ref changed);
        }
        var hasLimits = (picture.Effects & PictureEffects.HasLimits) != 0;
        if ((modes & Modes.Pays) != 0)
        {
            var price = WorkPrices.Command + PictureWork.Get(picture).Total.Transform(inner.Matrix).Total;
            if (!hasLimits && (price <= _small || (isComplete && !picture.HasImages)) && price <= _left && TryPaintAll(seen, price) && TryPay(price))
            {
                return Step.Keep;
            }
            if (!TryPay(WorkPrices.Command))
            {
                return Step.Stop;
            }
        }
        PictureLayers? innerOverlay = null;
        var rest = Walk(picture.Content, -1, inner, modes, ref innerOverlay);
        return ReplacePicture(picture, rest, rest.Reason, modes, innerOverlay, content, command, ref overlay, ref changed);
    }

    // A picture with a limit. It gets the smaller one of its own limit and of what is left of the one around it.
    private Step TakeLimited(Picture picture, in PictureCommand command, in Space inner, RectF64 seen, Modes modes, in PictureContent content, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        var isPaid = (modes & Modes.Pays) != 0;
        if (isPaid && !TryPay(WorkPrices.LimitedPicture))
        {
            return Step.Stop;
        }
        var price = PictureWork.Get(picture).Total.Transform(inner.Matrix).Total;
        if (_isEstimate)
        {
            return TryPay(price < command.MaxWork ? price : command.MaxWork) ? Step.Keep : Step.Stop;
        }

        var (left, small, isLimited, payer, hasBackdrops) = (_left, _small, _isLimited, _payer, _hasBackdrops);
        var limit = Math.Min(left, command.MaxWork);
        (_isLimited, _small) = (true, Math.Min(small, command.MaxWork * PartOfSmall));
        Rest rest;
        PictureLayers? innerOverlay = null;
        var isCounted = isPaid || _hasBackdrops; // Then others need to know what it paints, and find the same one by one
        if (((isCounted || !IsExact) && !HasCounted(picture.Effects, isPaid: false) && price <= limit * SurelyFits && TryPaintAll(seen, price))
            || (!isCounted && !IsExact && IsSureToFit(picture, inner, limit)))
        {
            // Another one in it can still have a smaller limit. For an image, nobody has to know: the price is not larger with it.
            (_left, _hasBackdrops) = (double.PositiveInfinity, false);
            rest = (picture.Effects & PictureEffects.HasLimits) != 0 && (modes & (Modes.Cuts | Modes.IsStrict)) != 0
                ? Walk(picture.Content, -1, inner, modes & ~Modes.Pays, ref innerOverlay)
                : Rest.GetAll(picture.Content, _changes.Count);
        }
        else
        {
            (_left, _payer) = (limit, ++_payerCount);
            rest = Walk(picture.Content, -1, inner, modes | Modes.Pays, ref innerOverlay);
            price = limit - _left;
        }
        (_left, _small, _isLimited, _payer, _hasBackdrops) = (isPaid ? left - price : left, small, isLimited, payer, hasBackdrops);

        // If the limit around it is the smaller one, nothing after this picture fits either
        var reason = rest.Reason == Reasons.Limit && command.MaxWork <= left ? Reasons.OwnLimit : rest.Reason;
        return ReplacePicture(picture, rest, reason, modes, innerOverlay, content, command, ref overlay, ref changed);
    }

    // Whether what can be seen of a picture fits. This is quick for a long page, and never says yes if its commands do not fit one by one. If the picture is in another
    // one that pays for it, nobody asks: the other one needs the price of the commands.
    private bool IsSureToFit(Picture picture, in Space space, double limit)
    {
        PictureLayers? overlay = null;
        (_left, _payer, _isEstimate) = (limit * SurelyFits, ++_payerCount, true);
        var rest = Walk(picture.Content, -1, space, Modes.Pays, ref overlay);
        _isEstimate = false;
        return rest.Reason == Reasons.None;
    }

    private Step ReplacePicture(
        Picture picture, Rest rest, Reasons reason, Modes modes, PictureLayers? innerOverlay, in PictureContent content, in PictureCommand command, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        if ((modes & Modes.Cuts) == 0)
        {
            return GetStepOfWhole(reason, modes);
        }
        if (!rest.IsChanged)
        {
            return Step.Keep;
        }
        var first = TakeCommands(picture.Content, ref rest, ref innerOverlay);
        if (rest.CommandCount == 0)
        {
            return reason == Reasons.Limit ? Step.Stop : Step.Remove;
        }
        var pictures = GetCuts(content, ref overlay);
        changed = command.WithCut(~pictures.Pictures.Count);
        pictures.Pictures.Add(CreatePicture(picture, innerOverlay, first, rest, PictureEffects.None));
        return reason == Reasons.Limit ? Step.ChangeAndStop : Step.Change;
    }

    // Without cuts, something is complete or missing. An image is complete with a picture in it that is cut by its own limit, because the image is cut later. For a
    // filter, there is no later.
    private static Step GetStepOfWhole(Reasons reason, Modes modes) => reason switch
    {
        Reasons.Limit => Step.Stop,
        Reasons.OwnLimit when (modes & Modes.IsStrict) != 0 => Step.StopByOwnLimit,
        _ => Step.Keep,
    };

    private Step TakeLayer(in PictureContent content, in PictureCommand command, in Space space, in Space inner, Modes modes, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        ref readonly var layer = ref content.GetLayer(command);
        var (style, isPaid) = (layer.Style, (modes & Modes.Pays) != 0);
        var reach = (SizeF64)content.GetReach(layer, inner.Matrix);
        var around = new Space(inner.Matrix, VisibleImageFinder.GetVisibleInLayer(content, layer, style.Effects, inner.Matrix, inner.Visible), inner.Target.Inflate(new InsetsF64(reach.Width, reach.Height)));
        var seen = default(RectF64);
        if (isPaid)
        {
            var isMoved = content.IsOnlyMoved(command);
            seen = style.BlendMode.ReachesOut()
                ? inner.Visible // It changes all of them, whatever is in the layer
                : RectF64.Intersect(around.Visible, content.GetBoundsInPixels(layer, inner.Matrix).Inflate(Room + Math.Max(reach.Width, reach.Height)));
            var price = CommandWork.GetLayer(content, command).Transform(inner.Matrix).Total;
            price = isMoved ? price : GetSmaller(price, CommandWork.GetLayerAlone(content, style) + WorkPrices.GetArea(seen, WorkPrices.GetLayerPixel(content, style)).Total);
            if (!TryPay(price))
            {
                return Step.Stop;
            }
            if (_hasBackdrops)
            {
                Paint(seen, WorkPrices.GetModePixel(style.BlendMode), price);
            }
        }
        if (content.GetGraphWithPictures(command) is { } graph && TakePicturesOfFilter(content, command, graph, space, inner.Matrix, modes) is not Step.Keep and var step)
        {
            return step;
        }

        var layerContent = content.GetContent(layer);
        if (isPaid && (content.Effects & PictureEffects.HasLimits) == 0 && !content.HasImages && around.Visible.Contains(layer.GetContentInPixels(inner.Matrix))
            && PictureWork.Get(content.Owner!).GetLayer(command.Shape).Transform(inner.Matrix).Total is var priceOfContent && priceOfContent <= _left
            && TryPaintAll(seen, priceOfContent) && TryPay(priceOfContent))
        {
            return Step.Keep;
        }

        // Such a layer is a mask for what is below: with a part of it, it would hide something else. So it is complete or missing.
        if (!style.HasSharpEdges && style.BlendMode.ReachesOut() && (modes & Modes.Cuts) != 0)
        {
            return TakeWhole(layerContent, command.Shape, around, modes);
        }

        var rest = style.IsOpen || style.HasSharpEdges ? Walk(layerContent, command.Shape, around, modes, ref overlay) : WalkAlone(layerContent, command.Shape, around, modes, ref overlay);
        return ReplaceLayer(layer, layerContent, rest, modes, content, command, ref overlay, ref changed);
    }

    private Step ReplaceLayer(
        in PictureLayer layer, in PictureContent layerContent, Rest rest, Modes modes, in PictureContent content, in PictureCommand command, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        if ((modes & Modes.Cuts) == 0)
        {
            return GetStepOfWhole(rest.Reason, modes);
        }
        if (!rest.IsChanged)
        {
            return Step.Keep;
        }
        var first = TakeCommands(layerContent, ref rest, ref overlay);
        if (rest.CommandCount == 0)
        {
            return rest.Reason == Reasons.Limit ? Step.Stop : Step.Remove;
        }
        var cuts = GetCuts(content, ref overlay);
        var index = ~cuts.Layers.Count;
        cuts.Layers.Add(new(layer.Bounds, first < 0 ? first : layer.FirstCommand, rest.CommandCount, layer.FirstClip, rest.ClipCount, layer.ClipReach, layer.Style));
        if (command.Kind == PictureCommandKind.Plane)
        {
            ref readonly var plane = ref content.GetPlane(command);
            cuts.Planes.Add(plane with { LayerIndex = index });
            index = ~(cuts.Planes.Count - 1);
        }
        changed = command.WithCut(index);
        return rest.Reason == Reasons.Limit ? Step.ChangeAndStop : Step.Change;
    }

    private Step TakePlane(in PictureContent content, in PictureCommand command, in Space inner, Modes modes, ref PictureLayers? overlay, ref PictureCommand changed)
    {
        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);
        var (price, page, combined) = (WorkPrices.Group, inner, plane.Transform * (Matrix4x4F64)inner.Matrix);
        if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(combined, out var matrix, out var isBack))
        {
            if (plane.Options.IsBackHidden && isBack)
            {
                return TryPay(WorkPrices.HiddenCommand) ? Step.Keep : Step.Stop;
            }
            page = inner with { Matrix = matrix };
        }
        else
        {
            (page, price) = GetPage(layer, plane.Options, combined, inner);
            if (price == 0)
            {
                return TryPay(WorkPrices.HiddenCommand) ? Step.Keep : Step.Stop;
            }
        }
        if ((modes & Modes.Pays) != 0 && !TryPay(price))
        {
            return Step.Stop;
        }
        var planeContent = content.GetContent(layer);
        var rest = WalkAlone(planeContent, plane.LayerIndex, page, modes, ref overlay);
        return ReplaceLayer(layer, planeContent, rest, modes, content, command, ref overlay, ref changed);
    }

    // The planes of a space hide each other, and the ones that cross are cut. So a space is complete or missing. The price of each plane is the one with a page, although
    // a flat one that crosses no other needs none.
    private Step TakeSpace(in PictureContent content, in PictureCommand command, in Space inner, RectF64 bounds, Modes modes)
    {
        ref readonly var space = ref content.GetSpace(command);
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var planes = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);
        var isPaid = (modes & Modes.Pays) != 0;
        if (isPaid && !TryPayGroupsOfSpace(planes, children.Length, inner, bounds.Width * bounds.Height * WorkPrices.GetLayerPixel(content, spaceLayer.Style)))
        {
            return Step.Stop;
        }
        var all = inner with { Visible = inner.Target };
        foreach (ref readonly var child in children)
        {
            if (!isPaid && (child.Effects & PictureEffects.HasLimits) == 0)
            {
                continue;
            }
            PictureContent childContent;
            (Space Space, double Price) page;
            var index = RunOfSpace;
            if (child.IsExplicitPlane)
            {
                ref readonly var plane = ref planes.GetPlane(planes.Commands[child.FirstCommand]);
                ref readonly var layer = ref planes.GetPlaneLayer(plane);
                var matrix = plane.Transform * (Matrix4x4F64)inner.Matrix;
                page = plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(matrix, out var flat, out _)
                    ? GetFlatPage(layer.GetContentInPixels(flat), flat, all)
                    : GetPage(layer, plane.Options with { IsBackHidden = false }, matrix, all);
                childContent = planes.GetContent(layer);
                index = plane.LayerIndex;
            }
            else
            {
                page = GetFlatPage(child.Effects.GetPixels(child.ClipReach.GetPixels(child.Bounds, inner.Matrix)), inner.Matrix, all);
                childContent = content.GetSpaceChildContent(space, child);
            }
            if (page.Price == 0)
            {
                continue;
            }
            if (isPaid && !TryPay(page.Price))
            {
                return Step.Stop;
            }
            if (TakeWhole(childContent, index, page.Space, modes) is not Step.Keep and var step)
            {
                return step;
            }
        }
        return Step.Keep;
    }

    // The pictures that a filter draws are a part of it. So the layer or the backdrop is complete or missing.
    private Step TakePicturesOfFilter(in PictureContent content, in PictureCommand command, FilterGraph graph, in Space space, in Matrix3x2F64 matrix, Modes modes)
    {
        foreach (var picture in graph.Pictures)
        {
            if ((modes & Modes.Pays) == 0 && (picture.Effects & PictureEffects.HasLimits) == 0)
            {
                continue;
            }
            var visible = VisibleImageFinder.GetVisibleInFilter(content, command, graph, picture, space.Matrix, space.Visible, space.Target, out var reach);
            var inner = new Space(matrix, visible, space.Target.Inflate(new InsetsF64(reach.Width, reach.Height)));
            if (TakeWhole(picture.Content, -1, inner, modes) is not Step.Keep and var step)
            {
                return step;
            }
        }
        return Step.Keep;
    }

    // Something that is complete or missing. If it is missing because of a limit in it, what comes after it is still drawn.
    private Step TakeWhole(in PictureContent content, int layer, in Space space, Modes modes)
    {
        PictureLayers? overlay = null;
        var rest = WalkAlone(content, layer, space, (modes & Modes.Pays) | Modes.IsStrict, ref overlay);
        switch (rest.Reason)
        {
            case Reasons.None:
                return Step.Keep;
            case Reasons.OwnLimit:
                return (modes & Modes.Cuts) != 0 ? Step.Remove : (modes & Modes.IsStrict) != 0 ? Step.StopByOwnLimit : Step.Keep;
            default:
                return Step.Stop;
        }
    }

    // Gets the commands that are left. If one of them is replaced, they are in the cuts.
    private int TakeCommands(in PictureContent content, ref Rest rest, ref PictureLayers? overlay)
    {
        if (_changes.Count == rest.FirstChange)
        {
            return 0;
        }
        ref var commands = ref GetCuts(content, ref overlay).Commands;
        var (first, next) = (commands.Count, 0);
        foreach (ref readonly var change in _changes.AsSpan()[rest.FirstChange..])
        {
            PictureLayers.Append(ref commands, content.Commands[next..change.Index]);
            if (change.IsKept)
            {
                commands.Add(change.Command);
            }
            next = change.Index + 1;
        }
        PictureLayers.Append(ref commands, content.Commands[next..Math.Max(next, rest.CommandCount)]);
        _changes.UnsafeSetCount(rest.FirstChange);
        rest.CommandCount = commands.Count - first;
        return ~first;
    }

    private PictureCuts GetCuts(in PictureContent content, ref PictureLayers? overlay)
    {
        if (overlay is null)
        {
            if (_layersCount == _layers.Count)
            {
                _layers.Add(new());
            }
            overlay = _layers[_layersCount++];
            overlay.BeginCut(content.Layers);
        }
        return overlay.Cuts!;
    }

    private Picture CreatePicture(Picture source, PictureLayers? overlay, int first, in Rest rest, PictureEffects effects)
    {
        if (_pictureCount == _pictures.Count)
        {
            _pictures.Add(Picture.CreateCut());
        }
        _visitsLeft -= _isLimited ? 0 : VisitsOfCut; // In a picture with a limit, WorkPrices.LimitedPicture has paid for it
        var picture = _pictures[_pictureCount++];
        picture.SetCut(source, overlay, first, rest.CommandCount, rest.ClipCount, effects);
        return picture;
    }

    [Flags]
    private enum Modes
    {
        None = 0,

        /// <summary>Each command has to pay. Otherwise, only the limits in a content are found.</summary>
        Pays = 1,

        /// <summary>What does not fit is left out. Otherwise, the content is complete or missing.</summary>
        Cuts = 2,

        /// <summary>Also a limit in it makes it missing.</summary>
        IsStrict = 4,
    }

    private enum Step
    {
        Keep,

        /// <summary>The command is replaced by one that draws less.</summary>
        Change,

        /// <summary>The same, and the ones after it are left out.</summary>
        ChangeAndStop,

        /// <summary>The command is left out alone.</summary>
        Remove,

        /// <summary>The command and all after it are left out.</summary>
        Stop,

        /// <summary>A content that is complete or missing is missing, because of a limit in it.</summary>
        StopByOwnLimit,
    }

    /// <summary>Why a content is not complete.</summary>
    private enum Reasons
    {
        None,

        /// <summary>A limit in it. Something can still be drawn after it.</summary>
        OwnLimit,

        /// <summary>The limit around it.</summary>
        Limit,
    }

    /// <summary>Where a content is.</summary>
    /// <param name="Matrix">Moves it to pixels.</param>
    /// <param name="Visible">The pixels that can be seen of it.</param>
    /// <param name="Target">The pixels of the whole target that can read something of it, for the page of a plane.</param>
    private readonly record struct Space(Matrix3x2F64 Matrix, RectF64 Visible, RectF64 Target);

    private readonly record struct Change(int Index, bool IsKept, PictureCommand Command);

    /// <summary>What is left of a content.</summary>
    private struct Rest
    {
        public int CommandCount;
        public int ClipCount;
        public int FirstChange;
        public bool IsChanged;
        public Reasons Reason;

        public static Rest GetAll(in PictureContent content, int firstChange) => new() { CommandCount = content.Commands.Length, ClipCount = content.Clips.Length, FirstChange = firstChange };
    }
}
