// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Finds the images that a frame can show: all of them, or only those whose pixels can change or are not there yet, which have <see cref="ImageSource.IsLive"/>.</summary>
/// <remarks>
/// It uses the bounds of clips and shapes, so it can also find an image that lies just beside the pixels that are visible, but it never misses one. It has no
/// state and allocates nothing, so a visitor can begin another search. <see cref="LiveImageFinder"/> finds the live images that nobody can see too.
/// </remarks>
internal static class VisibleImageFinder
{
    /// <summary>
    /// How many commands it looks at, at most. Pictures can draw each other, so a small picture can have a huge number of them. A renderer does not draw more either.
    /// </summary>
    public const int MaxVisits = CellFrame.MaxCommands;

    // As in BackdropArea: a thread can have too little stack. A layer that is only moved does not count: a renderer draws what is in it as if there was no layer.
    private const int MaxDepth = 128;

    /// <summary>Gives the images to a visitor, in the order in which they are drawn. The same one can come several times.</summary>
    /// <param name="content">What is drawn. What it draws of a picture image is this image, and not the ones in it.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="visible">The pixels that can be seen.</param>
    /// <param name="visitor">What gets the images.</param>
    /// <param name="findsAll">Whether to find all images, or only the live ones.</param>
    /// <param name="visitsLeft">How many commands it may still look at, which begins with <see cref="MaxVisits"/>.</param>
    /// <returns>
    /// <c>false</c> if the visitor did not get all of them: the commands left are fewer than 0 if this takes too long, and otherwise something is too deep for the
    /// stack of the thread.
    /// </returns>
    public static bool TryFind(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, IVisibleImageVisitor visitor, bool findsAll, ref int visitsLeft)
        => TryFind(content, matrix, visible, visible, visitor, findsAll, ref visitsLeft);

    /// <summary>
    /// Gives the images to a visitor, using <paramref name="target"/> (the unclipped target bounds) to plan plane pages identically to the renderers
    /// while still culling against <paramref name="visible"/>.
    /// </summary>
    public static bool TryFind(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, RectF64 target, IVisibleImageVisitor visitor, bool findsAll, ref int visitsLeft, FrameCancellation? cancellation = null)
    {
        var search = new Search { VisitsLeft = visitsLeft, Cancellation = cancellation };
        var isDone = TryFind(content, matrix, visible, target, visitor, findsAll, 0, ref search);
        visitsLeft = search.IsTooLong ? -1 : search.VisitsLeft;
        return isDone && !search.IsTooDeep && !search.IsTooLong;
    }

    private struct Search
    {
        public int VisitsLeft;
        public FrameCancellation? Cancellation;

        /// <summary>Whether something was too deep for the stack. A renderer leaves out the same, and draws what comes after it.</summary>
        public bool IsTooDeep;

        /// <summary>Whether a picture with a limit had more commands than its part of the visits. What comes after it is found all the same.</summary>
        public bool IsTooLong;
    }

    // Returns false if this takes too long. It stays on the stack for each level, so what calculates is in methods that return before the next one: see CellFrame.Add.
    private static bool TryFind(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, RectF64 target, IVisibleImageVisitor visitor, bool findsAll, int depth, ref Search search)
    {
        if (!(findsAll ? content.HasImages : content.HasLiveImages) || visible.IsEmpty)
        {
            return true;
        }
        if (depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            search.IsTooDeep = true;
            return true;
        }
        foreach (ref readonly var command in content.Commands)
        {
            if ((search.VisitsLeft & (FrameCancellation.Interval - 1)) == 0)
            {
                search.Cancellation?.Check();
            }
            if (--search.VisitsLeft < 0)
            {
                return false;
            }
            if (content.GetGraphWithPictures(command) is { } graph && !TryFindInFilter(content, command, graph, matrix, visible, target, visitor, findsAll, depth, ref search))
            {
                return false;
            }
            if (command.Kind.HasCommands())
            {
                var (inner, innerTarget) = (visible, target);
                if (!TryGetPlace(content, command, matrix, ref inner, ref innerTarget, out var transform))
                {
                    continue;
                }
                bool isComplete;
                if (command.Kind == PictureCommandKind.Picture)
                {
                    var picture = content.GetPicture(command).Content;
                    isComplete = command.MaxWork > 0
                        ? TryFindInLimited(picture, transform, inner, target, visitor, findsAll, depth + 1, ref search)
                        : TryFind(picture, transform, inner, target, visitor, findsAll, depth + 1, ref search);
                }
                else if (command.Kind == PictureCommandKind.Layer)
                {
                    isComplete = TryFind(content.GetContent(content.GetLayer(command)), transform, inner, innerTarget, visitor, findsAll,
                        content.CanBeOnlyMoved(command) ? depth : depth + 1, ref search);
                }
                else if (command.Kind == PictureCommandKind.Plane)
                {
                    isComplete = TryFindInPlane(content, command, transform, inner, target, visitor, findsAll, depth + 1, ref search);
                }
                else
                {
                    isComplete = TryFindInSpace(content, command, transform, inner, target, visitor, findsAll, depth + 1, ref search);
                }
                if (!isComplete)
                {
                    return false;
                }
            }
            else if (command.HasSource && FrameSlots.GetImage(content, command) is { } image && (findsAll || image.IsLive)
                && CanSee(content, command, matrix, visible))
            {
                visitor.Visit(image, content, command, matrix);
            }
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CanSee(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, RectF64 visible)
        => !RectF64.Intersect(content.GetBoundsInPixels(command, matrix), content.GetVisible(command, matrix, visible)).IsEmpty;

    // Finds the matrix of what is in a command, what can be seen of it, and for a layer its target. Returns false for a picture that nobody sees.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryGetPlace(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, ref RectF64 visible, ref RectF64 target, out Matrix3x2F64 transform)
    {
        transform = content.GetTransform(command.Transform) * matrix;
        visible = content.GetVisible(command, matrix, visible);
        if (command.Kind == PictureCommandKind.Picture)
        {
            return !RectF64.Intersect(content.GetBoundsInPixels(command, matrix), visible).IsEmpty;
        }
        if (command.Kind == PictureCommandKind.Layer)
        {
            ref readonly var layer = ref content.GetLayer(command);
            var reach = content.GetReach(layer, transform, blurQuality: null);
            target = target.Inflate(new InsetsF64(reach.Width, reach.Height));
            visible = GetVisibleInLayer(content, layer, layer.Style.Effects, transform, visible, reach);
        }
        return true;
    }

    // A picture with a limit leaves visits for what comes after it.
    private static bool TryFindInLimited(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, RectF64 target, IVisibleImageVisitor visitor, bool findsAll, int depth, ref Search search)
    {
        var reserve = PictureReserve.Take(ref search.VisitsLeft);
        var isComplete = TryFind(content, matrix, visible, target, visitor, findsAll, depth, ref search); // It can set IsTooLong too
        search.IsTooLong |= !isComplete;
        search.VisitsLeft = Math.Max(search.VisitsLeft, 0) + reserve;
        return true;
    }

    // The pictures that the steps of a filter draw are in the space of its layer.
    private static bool TryFindInFilter(
        in PictureContent content, in PictureCommand command, FilterGraph graph, in Matrix3x2F64 matrix, RectF64 visible, RectF64 target, IVisibleImageVisitor visitor, bool findsAll, int depth, ref Search search)
    {
        var transform = content.GetTransform(command.Transform) * matrix;
        foreach (var picture in graph.Pictures)
        {
            var seen = GetVisibleInFilter(content, command, graph, picture, matrix, visible, target, out var reach);
            if (!TryFind(picture.Content, transform, seen, target.Inflate(new InsetsF64(reach.Width, reach.Height)), visitor, findsAll, depth + 1, ref search))
            {
                return false;
            }
        }
        return true;
    }

    // Images inside a plane are drawn into the plane's page, which is planned against the unclipped target (plus enclosing layer reach),
    // matching both renderers. Once the plane itself is visible, its full page is searched so backdrops inside it never miss a PictureImage.
    private static bool TryFindInPlane(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, RectF64 visible, RectF64 target, IVisibleImageVisitor visitor, bool findsAll, int depth, ref Search search)
    {
        if (visible.IsEmpty || target.IsEmpty)
        {
            return true;
        }
        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);
        var finiteTarget = RectF64.Intersect(target, new RectF64(-1e9, -1e9, 1e9, 1e9));
        var combined = plane.Transform * (Matrix4x4F64)transform;
        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryPlanPage(layer.Bounds, layer.ClipReach, combined, plane.Options.Scale, finiteTarget, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, targetVerts, out var vertCount, out var pagePlan))
        {
            return true;
        }
        var polyBounds = PlaneMath.ComputePolygonBounds(targetVerts[..vertCount]);
        if (RectF64.Intersect(polyBounds, visible).IsEmpty)
        {
            return true;
        }
        var pageRect = new RectF64(0, 0, pagePlan.PageWidth, pagePlan.PageHeight);
        return TryFind(content.GetContent(layer), pagePlan.ContentToPage, pageRect, pageRect, visitor, findsAll, depth, ref search);
    }

    private static bool TryFindInSpace(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, RectF64 visible, RectF64 target, IVisibleImageVisitor visitor, bool findsAll, int depth, ref Search search)
    {
        if (visible.IsEmpty || target.IsEmpty)
        {
            return true;
        }
        ref readonly var space = ref content.GetSpace(command);
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var spaceContent = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);
        var maySplit = children.Length > 1;
        var finiteTarget = RectF64.Intersect(target, new RectF64(-1e9, -1e9, 1e9, 1e9));
        for (var i = 0; i < children.Length; i++)
        {
            ref readonly var child = ref children[i];
            if (child.IsExplicitPlane)
            {
                ref readonly var childCmd = ref spaceContent.Commands[child.FirstCommand];
                var childVisible = spaceContent.GetVisible(childCmd, transform, visible);
                if (!childVisible.IsEmpty)
                {
                    ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                    ref readonly var planeLayer = ref spaceContent.GetPlaneLayer(plane);
                    if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(plane.Transform * (Matrix4x4F64)transform, out var flat2D))
                    {
                        var planeVisible = childVisible;
                        if (maySplit && (planeLayer.Style.Effects & PictureEffects.HasBackdrop) != 0)
                        {
                            var rawBox = planeLayer.GetContentInPixels(flat2D).Inflate(1);
                            if (RectF64.Intersect(rawBox, childVisible).IsEmpty)
                            {
                                continue;
                            }
                            planeVisible = RectF64.Intersect(rawBox, finiteTarget);
                        }
                        if (!TryFind(spaceContent.GetContent(planeLayer), flat2D, planeVisible, target, visitor, findsAll, depth, ref search))
                        {
                            return false;
                        }
                        continue;
                    }
                }
                if (!TryFindInPlane(spaceContent, childCmd, transform, childVisible, target, visitor, findsAll, depth, ref search))
                {
                    return false;
                }
            }
            else
            {
                var rawBox = child.Effects.GetPixels(child.ClipReach.GetPixels(child.Bounds, transform)).Inflate(1);
                if (RectF64.Intersect(rawBox, visible).IsEmpty)
                {
                    continue;
                }
                var runVisible = maySplit && (child.Effects & PictureEffects.HasBackdrop) != 0 ? RectF64.Intersect(rawBox, finiteTarget) : visible;
                if (!TryFind(content.GetSpaceChildContent(space, child), transform, runVisible, target, visitor, findsAll, depth, ref search))
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Gets the pixels of a picture in the filter of a layer or of a backdrop that are needed for some pixels. A backdrop in the picture can read what is beside the area
    /// of the filter.
    /// </summary>
    /// <param name="content">The picture or the layer that has the command.</param>
    /// <param name="command">The command with the filter.</param>
    /// <param name="graph">The filter.</param>
    /// <param name="picture">The picture that one of its steps draws.</param>
    /// <param name="matrix">Moves the content to pixels.</param>
    /// <param name="visible">The pixels that are needed of all that it draws.</param>
    /// <param name="target">The pixels of the whole target that can read something of it.</param>
    /// <param name="reach">How far the filter reads.</param>
    /// <param name="blurQuality">The frame quality, or <see langword="null"/> to cover both qualities before a frame is known.</param>
    public static RectF64 GetVisibleInFilter(in PictureContent content, in PictureCommand command, FilterGraph graph, Picture picture, in Matrix3x2F64 matrix, RectF64 visible, RectF64 target, out Size32 reach, BlurQuality? blurQuality = null)
    {
        var transform = content.GetTransform(command.Transform) * matrix;
        visible = content.GetVisible(command, matrix, visible);
        if (command.Kind == PictureCommandKind.Layer)
        {
            ref readonly var layer = ref content.GetLayer(command);
            reach = content.GetReach(layer, transform, blurQuality);
            return GetVisibleInLayer(content, layer, picture.Effects, transform, visible, reach);
        }
        reach = content.GetReachOfBackdrop(command, transform, blurQuality);
        visible = RectF64.Intersect(visible, content.GetBoundsInPixels(command, matrix));
        return Inflate(!visible.IsEmpty && FilterPlan.NeedsAll(graph, picture.Effects, isBackdrop: true) ? target : visible, reach);
    }

    /// <summary>
    /// Gets the pixels of the content of a layer, or of a picture in its filter, that are needed for some pixels. The filter brings the colors of what is beside these
    /// into them, and a region in it does not end what a backdrop reads.
    /// </summary>
    /// <param name="content">The picture or the layer that has the layer.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="effects">What is in its content, or in the picture.</param>
    /// <param name="transform">Moves the layer to pixels.</param>
    /// <param name="visible">The pixels that are needed of all that it draws.</param>
    /// <param name="reach">How far the filter reads.</param>
    public static RectF64 GetVisibleInLayer(in PictureContent content, in PictureLayer layer, PictureEffects effects, in Matrix3x2F64 transform, RectF64 visible, SizeF64 reach)
    {
        var style = layer.Style;
        var needsAll = style.Filter.HasGraph && FilterPlan.NeedsAll(content.GetFilterGraph(style.Filter, out _), effects, isBackdrop: false);
        return Inflate(needsAll ? visible : RectF64.Intersect(visible, content.GetBoundsInPixels(layer, transform).Inflate(1)), reach);
    }

    private static RectF64 Inflate(RectF64 pixels, SizeF64 reach)
        => pixels.IsEmpty ? default : new(pixels.Left - reach.Width, pixels.Top - reach.Height, pixels.Right + reach.Width, pixels.Bottom + reach.Height);
}

/// <summary>Gets the images that <see cref="VisibleImageFinder"/> finds.</summary>
internal interface IVisibleImageVisitor
{
    /// <summary>Does something with an image that can be visible.</summary>
    /// <param name="image">The image. It can be a slot.</param>
    /// <param name="content">The picture or the layer that draws it.</param>
    /// <param name="command">The command that draws it, as an image or in a pattern.</param>
    /// <param name="matrix">Moves the picture to pixels. The command can have a matrix of its own before it.</param>
    void Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix);
}
