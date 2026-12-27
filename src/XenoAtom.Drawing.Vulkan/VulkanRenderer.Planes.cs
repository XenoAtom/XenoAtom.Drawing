// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// Planes with perspective and 3D spaces. Visible plane pages are rasterized once into pooled mipmapped textures before the main frame builds.
public sealed partial class VulkanRenderer
{
    private readonly PlaneTargets _planeTargets;
    private readonly PreparedPlaneTable _preparedPlanes = new();
    private readonly PlaneSpace _planeSpace = new();
    private int _nextPlaneTargetId;
    private Shader[]? _planeShaders;
    private Shader[]? _seamlessPlaneShaders;

    /// <summary>Gets how many plane pages the last frame rasterized.</summary>
    internal int PlaneDraws { get; private set; }

    /// <summary>Gets how many visible planes failed exact page lookup in the last frame (must be 0).</summary>
    internal int MissedPlanes => _preparedPlanes.MissedPlanes;

    private Shader[] GetPlaneShaders()
        => _planeShaders ??=
        [
            _shapeShaders[0],
            _objects.Add(_device.CreateShader(new ShaderDescription(
                ShaderStages.Fragment,
                _imageArray.IsArray ? CompiledShaders.Shaders.PlaneWithImages_frag : CompiledShaders.Shaders.PlaneWithImage_frag))),
        ];

    private Shader[] GetSeamlessPlaneShaders()
        => _seamlessPlaneShaders ??=
        [
            _seamlessShaders[0],
            _objects.Add(_device.CreateShader(new ShaderDescription(
                ShaderStages.Fragment,
                _imageArray.IsArray ? CompiledShaders.Shaders.SeamlessPlaneWithImages_frag : CompiledShaders.Shaders.SeamlessPlaneWithImage_frag))),
        ];

    private Pipelines GetSeamlessPlanePipeline(OutputDescription output)
    {
        if (!_seamlessPlanePipelines.TryGetValue(output, out var pipelines))
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var pipeline = _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
                BlendStateDescription.SinglePremultipliedAlphaBlend,
                DepthStencilStateDescription.Disabled,
                RasterizerStateDescription.CullNone,
                PrimitiveTopology.TriangleStrip,
                new ShaderSetDescription([], GetSeamlessPlaneShaders()),
                [_seamlessLayout, _imageArray.Layout],
                output)
            {
                PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)System.Runtime.CompilerServices.Unsafe.SizeOf<GpuConstants>())],
            });
            pipelines = new Pipelines(null, pipeline, HasImages: true);
            _seamlessPlanePipelines.Add(output, pipelines);
        }
        return pipelines;
    }

    private readonly ref struct PlanePrepareContext(
        CommandBuffer commands,
        Framebuffer framebuffer,
        int targetId,
        in RenderOptions options,
        int maxSide,
        bool isClipped)
    {
        public readonly CommandBuffer Commands = commands;
        public readonly Framebuffer Framebuffer = framebuffer;
        public readonly int TargetId = targetId;
        public readonly RenderOptions Options = options;
        public readonly int MaxSide = maxSide;
        public readonly bool IsClipped = isClipped;
    }

    private int PreparePlanes(
        CommandBuffer commands,
        Framebuffer framebuffer,
        in PictureContent content,
        Rect32 view,
        in PixelArea areaToDraw,
        in RenderOptions options,
        bool isClipped,
        ref long pixelsLeft)
    {
        var targetId = ++_nextPlaneTargetId;
        var fullTarget = (RectF64)view;
        var visitsLeft = VisibleImageFinder.MaxVisits;
        var maxSide = Math.Min(_planeTargets.MaxTextureSize, _images.MaxPictureSize);
        var context = new PlanePrepareContext(commands, framebuffer, targetId, options, maxSide, isClipped);
        PreparePlanesInContent(context, content, options.Transform, fullTarget, fullTarget, default, areaToDraw, 0, ref visitsLeft, ref pixelsLeft);
        return targetId;
    }

    private void PreparePlanesInContent(
        in PlanePrepareContext context,
        in PictureContent content,
        in Matrix3x2F64 matrix,
        RectF64 visible,
        RectF64 fullTarget,
        SizeF64 reachAround,
        in PixelArea areaToDraw,
        int depth,
        ref int visitsLeft,
        ref long pixelsLeft)
    {
        if ((content.Effects & PictureEffects.HasPlanes) == 0 || visible.IsEmpty || !matrix.IsFinite)
        {
            return;
        }
        if (depth >= LayerPlan.MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            _preparedPlanes.OmittedBy |= RenderLimitKinds.Nesting;
            return;
        }

        foreach (ref readonly var command in content.Commands)
        {
            if (--visitsLeft < 0)
            {
                _preparedPlanes.OmittedBy |= RenderLimitKinds.Shapes;
                return;
            }
            if (command.Kind is not (PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space))
            {
                continue;
            }

            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            var innerVisible = content.GetVisible(command, matrix, visible);
            if (innerVisible.IsEmpty)
            {
                continue;
            }

            if (command.Kind == PictureCommandKind.Picture)
            {
                var pic = (Picture)content.Objects[command.Shape];
                if ((pic.Effects & PictureEffects.HasPlanes) != 0)
                {
                    PreparePlanesInContent(context, pic.Content, transform, innerVisible, fullTarget, reachAround, areaToDraw, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
            }
            else if (command.Kind == PictureCommandKind.Layer)
            {
                ref readonly var layer = ref content.GetLayer(command);
                if ((layer.Style.Effects & PictureEffects.HasPlanes) != 0)
                {
                    var layerVisible = RectF64.Intersect(innerVisible, content.GetBoundsInPixels(layer, transform).Inflate(1));
                    SizeF64 reach = content.GetReach(layer, transform);
                    var innerTarget = fullTarget;
                    var innerReach = reachAround;
                    if (reach != default)
                    {
                        if (!layerVisible.IsEmpty)
                        {
                            layerVisible = new(layerVisible.Left - reach.Width, layerVisible.Top - reach.Height, layerVisible.Right + reach.Width, layerVisible.Bottom + reach.Height);
                        }
                        innerTarget = new(fullTarget.Left - reach.Width, fullTarget.Top - reach.Height, fullTarget.Right + reach.Width, fullTarget.Bottom + reach.Height);
                        innerReach = new(reachAround.Width + reach.Width, reachAround.Height + reach.Height);
                    }
                    // A seamless layer whose samples are interrupted by a plane is drawn as a whole when touched by the area.
                    var innerArea = areaToDraw;
                    if (layer.Style.Effects.InterruptsSamples(layer.Style.IsSeamless) && !layerVisible.IsEmpty)
                    {
                        var seamlessBounds = new RectF64(
                            layerVisible.Left - innerReach.Width - 1,
                            layerVisible.Top - innerReach.Height - 1,
                            layerVisible.Right + innerReach.Width + 1,
                            layerVisible.Bottom + innerReach.Height + 1);
                        if (TouchesArea(seamlessBounds.RoundOut(), areaToDraw))
                        {
                            innerArea = PixelArea.Everything;
                        }
                    }
                    PreparePlanesInContent(context, content.GetContent(layer), transform, layerVisible, innerTarget, innerReach, innerArea, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
            }
            else if (command.Kind == PictureCommandKind.Plane)
            {
                PrepareOnePlane(context, content, command, transform, innerVisible, fullTarget, reachAround, areaToDraw, depth, ref visitsLeft, ref pixelsLeft);
            }
            else
            {
                PrepareOneSpace(context, content, command, transform, innerVisible, fullTarget, reachAround, areaToDraw, depth, ref visitsLeft, ref pixelsLeft);
            }
        }
    }

    private void PrepareOnePlane(
        in PlanePrepareContext context,
        in PictureContent content,
        in PictureCommand command,
        in Matrix3x2F64 transform,
        RectF64 visible,
        RectF64 fullTarget,
        SizeF64 reachAround,
        in PixelArea areaToDraw,
        int depth,
        ref int visitsLeft,
        ref long pixelsLeft)
    {
        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);
        var combined = plane.Transform * (Matrix4x4F64)transform;

        // Non-perspective planes without Scale draw directly as isolated sharp layers (no page rasterized).
        if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(combined, out var flat2D, out var isBackFacing))
        {
            if (!plane.Options.IsBackHidden || !isBackFacing)
            {
                var flatContent = content.GetContent(layer);
                if ((flatContent.Effects & PictureEffects.HasPlanes) != 0)
                {
                    var flatVisible = RectF64.Intersect(visible, layer.GetContentInPixels(flat2D).Inflate(1));
                    PreparePlanesInContent(context, flatContent, flat2D, flatVisible, fullTarget, reachAround, areaToDraw, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
            }
            return;
        }

        var hasExisting = _preparedPlanes.TryFindExact(context.TargetId, content.Layers, command.Shape, transform, out var existingIndex, out var existing);
        var planTarget = hasExisting ? RectF64.Union(existing.FullTarget, fullTarget) : fullTarget;
        if (hasExisting && !existing.IsSkippedByArea && planTarget == existing.FullTarget)
        {
            return;
        }

        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryPlanPage(
            layer.Bounds, layer.ClipReach, combined, plane.Options, planTarget,
            context.MaxSide, PlaneMath.MaxPagePixels,
            targetVerts, out var vertCount, out var pagePlan))
        {
            return;
        }

        var polyBounds = PlaneMath.ComputePolygonBounds(targetVerts[..vertCount]);
        if (RectF64.Intersect(polyBounds, visible).IsEmpty)
        {
            return;
        }

        var touchedBounds = new RectF64(
            polyBounds.Left - reachAround.Width - 1,
            polyBounds.Top - reachAround.Height - 1,
            polyBounds.Right + reachAround.Width + 1,
            polyBounds.Bottom + reachAround.Height + 1);
        var touchesArea = TouchesArea(touchedBounds.RoundOut(), areaToDraw);

        if (hasExisting && existing.IsSkippedByArea && !touchesArea && planTarget == existing.FullTarget)
        {
            return;
        }

        var needsDraw = touchesArea || (hasExisting && !existing.IsSkippedByArea);
        if (hasExisting)
        {
            // Refund prior budget charge before re-evaluating with the union target / drawn state.
            pixelsLeft += existing.ChargedPixels;
        }

        var budgetStart = pixelsLeft;
        var pageSize = new Size32(pagePlan.PageWidth, pagePlan.PageHeight);
        var contentSize = new Size32(pagePlan.ContentWidth, pagePlan.ContentHeight);
        var planeContent = content.GetContent(layer);
        var result = RasterizePlanePage(
            context, planeContent, pageSize, contentSize, pagePlan.ContentToPage,
            pagePlan.MaxLevel + 1, pagePlan.IsScaleReduced, isClipped: false, needsDraw, depth,
            ref visitsLeft, ref pixelsLeft, out var planePage);
        StorePrepared(hasExisting, existingIndex, context.TargetId, content.Layers, command.Shape, transform,
            new PreparedPlane(pagePlan, planePage, result, planTarget, budgetStart - pixelsLeft, IsSkippedByArea: !needsDraw && planePage is null && result.IsComplete));
    }

    private void PrepareOneSpace(
        in PlanePrepareContext context,
        in PictureContent content,
        in PictureCommand command,
        in Matrix3x2F64 transform,
        RectF64 visible,
        RectF64 fullTarget,
        SizeF64 reachAround,
        in PixelArea areaToDraw,
        int depth,
        ref int visitsLeft,
        ref long pixelsLeft)
    {
        ref readonly var space = ref content.GetSpace(command);
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var spaceContent = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);
        if (children.IsEmpty)
        {
            return;
        }

        var hasExisting = _preparedPlanes.TryFindExactSpace(context.TargetId, content.Layers, command.Shape, transform, out var existingIndex, out var existing);
        var planTarget = hasExisting ? RectF64.Union(existing.FullTarget, fullTarget) : fullTarget;

        var spaceBounds = content.GetSpaceBoundsInPixels(space, transform);
        if (RectF64.Intersect(spaceBounds, visible).IsEmpty)
        {
            return;
        }

        var spaceTouched = new RectF64(
            spaceBounds.Left - reachAround.Width - 1,
            spaceBounds.Top - reachAround.Height - 1,
            spaceBounds.Right + reachAround.Width + 1,
            spaceBounds.Bottom + reachAround.Height + 1);
        var touchesSpaceArea = TouchesArea(spaceTouched.RoundOut(), areaToDraw);

        // Fast path: reuse existing PlaneSpace build when planTarget is unchanged, only rasterizing any children
        // newly exposed by this occurrence's clip or drawn area (so same picture drawn under two clips never drops a child).
        if (hasExisting && planTarget == existing.FullTarget)
        {
            if (!touchesSpaceArea)
            {
                return;
            }
            var charged = existing.ChargedPixels;
            for (var i = 0; i < existing.ChildCount; i++)
            {
                var childState = _preparedPlanes.SpaceChildren[existing.FirstChild + i];
                if (!childState.HasPieces)
                {
                    continue;
                }
                ref readonly var child = ref children[i];
                PictureContent childContent;
                if (child.IsExplicitPlane)
                {
                    ref readonly var childCmd = ref spaceContent.Commands[child.FirstCommand];
                    ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                    childContent = spaceContent.GetContent(spaceContent.GetPlaneLayer(plane));
                }
                else
                {
                    childContent = content.GetSpaceChildContent(space, child);
                }

                if (childState.IsConstantW && !childState.IsInSplitGroup)
                {
                    if ((childContent.Effects & PictureEffects.HasPlanes) != 0)
                    {
                        var childClipVisible = child.IsExplicitPlane && childState.Clip != 0
                            ? spaceContent.GetVisible(spaceContent.Commands[child.FirstCommand], transform, visible)
                            : visible;
                        var flatVisible = RectF64.Intersect(childClipVisible, childState.PolyBounds.Inflate(PictureContent.RoomOfGlyphs));
                        PreparePlanesInContent(context, childContent, childState.Flat2D, flatVisible, planTarget, reachAround, areaToDraw, depth + 1, ref visitsLeft, ref pixelsLeft);
                    }
                    continue;
                }

                if (childState.WasNeeded)
                {
                    continue;
                }
                if (childState.IsInSplitGroup && _preparedPlanes.SpaceGroups[existing.FirstGroup + childState.GroupIndex].IsOmittedByBudget)
                {
                    continue;
                }

                var clipVisible = child.IsExplicitPlane && childState.Clip != 0
                    ? spaceContent.GetVisible(spaceContent.Commands[child.FirstCommand], transform, visible).Inflate(PictureContent.RoomOfGlyphs)
                    : visible;
                var clippedBounds = RectF64.Intersect(childState.PolyBounds, clipVisible);
                var touched = clippedBounds.IsEmpty
                    ? default
                    : new RectF64(
                        clippedBounds.Left - reachAround.Width - 1,
                        clippedBounds.Top - reachAround.Height - 1,
                        clippedBounds.Right + reachAround.Width + 1,
                        clippedBounds.Bottom + reachAround.Height + 1);
                if (clippedBounds.IsEmpty || !TouchesArea(touched.RoundOut(), areaToDraw))
                {
                    continue;
                }

                pixelsLeft += childState.ChargedPixels;
                charged -= childState.ChargedPixels;
                var childBudgetStart = pixelsLeft;
                var plan = childState.Plan;
                var pageResult = RasterizePlanePage(
                    context,
                    childContent,
                    new Size32(plan.PageWidth, plan.PageHeight),
                    new Size32(plan.ContentWidth, plan.ContentHeight),
                    plan.ContentToPage,
                    plan.MaxLevel + 1,
                    plan.IsScaleReduced,
                    isClipped: childState.IsConstantW && context.IsClipped,
                    needsDraw: true,
                    depth,
                    ref visitsLeft,
                    ref pixelsLeft,
                    out var planePage);

                childState.Page = planePage;
                childState.Result = pageResult;
                childState.WasNeeded = true;
                childState.ChargedPixels = childBudgetStart - pixelsLeft;
                charged += childState.ChargedPixels;
                _preparedPlanes.SpaceChildren[existing.FirstChild + i] = childState;
            }

            _preparedPlanes.UpdateSpace(existingIndex, existing with
            {
                Visible = RectF64.Union(existing.Visible, visible),
                ChargedPixels = charged,
                IsSkippedByArea = false,
            });
            return;
        }

        var drawSpace = touchesSpaceArea || (hasExisting && !existing.IsSkippedByArea);
        var effectiveVisible = hasExisting ? RectF64.Union(existing.Visible, visible) : visible;
        if (hasExisting)
        {
            pixelsLeft += existing.ChargedPixels;
        }
        var budgetStart = pixelsLeft;

        // Build PlaneSpace once on planTarget (never looking at clips or Area), then copy pieces/vertices/groups into PreparedPlaneTable
        // before any recursive PreparePlanesInContent calls so _planeSpace is never re-entered.
        var firstChild = _preparedPlanes.SpaceChildren.Count;
        _preparedPlanes.SpaceChildren.UnsafeSetCount(firstChild + children.Length);
        _preparedPlanes.SpaceChildren.AsSpan().Slice(firstChild, children.Length).Clear();

        var planTargetInflated = planTarget.RoundOut().Inflate(1);
        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        _planeSpace.Clear();

        for (var i = 0; i < children.Length; i++)
        {
            ref readonly var child = ref children[i];
            if (child.IsExplicitPlane)
            {
                ref readonly var childCmd = ref spaceContent.Commands[child.FirstCommand];
                ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                ref readonly var planeLayer = ref spaceContent.GetPlaneLayer(plane);
                var combined = plane.Transform * (Matrix4x4F64)transform;
                if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(combined, out var flat2D, out var isBackFacing))
                {
                    if (plane.Options.IsBackHidden && isBackFacing)
                    {
                        continue;
                    }
                    if (!flat2D.TryInvert(out var invFlat2D))
                    {
                        continue;
                    }
                    var rawBox = planeLayer.GetContentInPixels(flat2D).RoundOut();
                    if (rawBox.IsEmpty)
                    {
                        continue;
                    }
                    var polyBox = Rect32.Intersect(rawBox.Inflate(1), planTargetInflated);
                    if (polyBox.IsEmpty)
                    {
                        continue;
                    }
                    var pageBox = new Rect32(Math.Max(planTargetInflated.Left, polyBox.Left & -16), Math.Max(planTargetInflated.Top, polyBox.Top & -16), polyBox.Right, polyBox.Bottom);
                    var spaceMatrix = (Matrix4x4F64)invFlat2D * combined;
                    _planeSpace.Add(i, (RectF64)polyBox, spaceMatrix, isBackHidden: false);
                    _preparedPlanes.SpaceChildren[firstChild + i] = new PreparedSpaceChild
                    {
                        IsConstantW = true,
                        Flat2D = flat2D,
                        PageBox = pageBox,
                        Clip = childCmd.Clip,
                        Effects = planeLayer.Style.Effects,
                    };
                }
                else
                {
                    if (!PlaneMath.TryPlanPage(
                        planeLayer.Bounds, planeLayer.ClipReach, combined, plane.Options, planTarget,
                        context.MaxSide, PlaneMath.MaxPagePixels, targetVerts, out _, out var pagePlan))
                    {
                        continue;
                    }
                    _planeSpace.Add(i, pagePlan.ContentBounds, combined, plane.Options.IsBackHidden);
                    _preparedPlanes.SpaceChildren[firstChild + i] = new PreparedSpaceChild
                    {
                        IsConstantW = false,
                        Plan = pagePlan,
                        Clip = childCmd.Clip,
                        Effects = planeLayer.Style.Effects,
                    };
                }
            }
            else
            {
                var contentPixels = child.Effects.GetPixels(child.ClipReach.GetPixels(child.Bounds, transform));
                var rawBox = contentPixels.RoundOut();
                if (rawBox.IsEmpty)
                {
                    continue;
                }
                var polyBox = Rect32.Intersect(rawBox.Inflate(1), planTargetInflated);
                if (polyBox.IsEmpty)
                {
                    continue;
                }
                var pageBox = new Rect32(Math.Max(planTargetInflated.Left, polyBox.Left & -16), Math.Max(planTargetInflated.Top, polyBox.Top & -16), polyBox.Right, polyBox.Bottom);
                _planeSpace.Add(i, (RectF64)polyBox, Matrix4x4F64.Identity, isBackHidden: false);
                _preparedPlanes.SpaceChildren[firstChild + i] = new PreparedSpaceChild
                {
                    IsConstantW = true,
                    Flat2D = transform,
                    PageBox = pageBox,
                    Clip = 0,
                    Effects = child.Effects,
                };
            }
        }

        _planeSpace.Build(planTarget);
        var wasSplitLimited = _planeSpace.WasSplitLimited;
        var builtPieces = _planeSpace.Pieces;
        var builtVerts = _planeSpace.Vertices;

        var vertexOffset = _preparedPlanes.SpaceVertices.Count;
        if (!builtVerts.IsEmpty)
        {
            _preparedPlanes.SpaceVertices.UnsafeSetCount(vertexOffset + builtVerts.Length);
            builtVerts.CopyTo(_preparedPlanes.SpaceVertices.AsSpan()[vertexOffset..]);
        }

        var firstPieceBase = _preparedPlanes.SpacePieces.Count;
        var firstGroup = _preparedPlanes.SpaceGroups.Count;
        var planTargetPixels = planTarget.RoundOut();

        var p = 0;
        var localGroupIndex = 0;
        while (p < builtPieces.Length)
        {
            var groupId = builtPieces[p].GroupId;
            var isSplitGroup = builtPieces[p].IsSplitGroup;
            var groupPieceStart = _preparedPlanes.SpacePieces.Count;
            var groupBounds = default(RectF64);
            var groupEffects = PictureEffects.None;

            while (p < builtPieces.Length && builtPieces[p].GroupId == groupId)
            {
                var piece = builtPieces[p++];
                var adjusted = piece with { VertexStart = piece.VertexStart + vertexOffset };
                _preparedPlanes.SpacePieces.Add(adjusted);

                ref var childState = ref _preparedPlanes.SpaceChildren.UnsafeGetRefAt(firstChild + piece.PlaneId);
                childState.HasPieces = true;
                childState.IsInSplitGroup |= isSplitGroup;
                childState.GroupIndex = localGroupIndex;
                childState.PolyBounds = childState.PolyBounds.IsEmpty ? piece.Bounds : RectF64.Union(childState.PolyBounds, piece.Bounds);
                groupBounds = groupBounds.IsEmpty ? piece.Bounds : RectF64.Union(groupBounds, piece.Bounds);
                groupEffects |= childState.Effects;
            }

            // Charge each split component's full-target pixels once here (independent of Area and FrameBuilder partial skips).
            var componentPixels = Rect32.Intersect(groupBounds.RoundOut(), planTargetPixels);
            var isOmittedByBudget = false;
            if (isSplitGroup)
            {
                var groupPixels = (long)componentPixels.Width * componentPixels.Height;
                if (groupPixels > pixelsLeft)
                {
                    isOmittedByBudget = true;
                }
                else
                {
                    pixelsLeft -= groupPixels;
                }
            }

            _preparedPlanes.SpaceGroups.Add(new PreparedSpaceGroup(
                groupPieceStart,
                _preparedPlanes.SpacePieces.Count - groupPieceStart,
                isSplitGroup,
                componentPixels,
                groupEffects,
                isOmittedByBudget));
            localGroupIndex++;
        }

        var groupCount = _preparedPlanes.SpaceGroups.Count - firstGroup;

        // Rasterize pages for each child that needs one (perspective/Scale planes, plus constant-w planes in split components).
        // Never hold a ref into SpaceChildren across recursive PreparePlanesInContent calls.
        for (var i = 0; i < children.Length; i++)
        {
            var childState = _preparedPlanes.SpaceChildren[firstChild + i];
            if (!childState.HasPieces)
            {
                continue;
            }

            ref readonly var child = ref children[i];
            PictureContent childContent;
            if (child.IsExplicitPlane)
            {
                ref readonly var childCmd = ref spaceContent.Commands[child.FirstCommand];
                ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                childContent = spaceContent.GetContent(spaceContent.GetPlaneLayer(plane));
            }
            else
            {
                childContent = content.GetSpaceChildContent(space, child);
            }

            if (childState.IsConstantW && !childState.IsInSplitGroup)
            {
                // Unsplit constant-w plane draws sharp directly into the current target (no page); prepare any nested planes under context.TargetId.
                if ((childContent.Effects & PictureEffects.HasPlanes) != 0)
                {
                    var childClipVisible = child.IsExplicitPlane && childState.Clip != 0
                        ? spaceContent.GetVisible(spaceContent.Commands[child.FirstCommand], transform, effectiveVisible)
                        : effectiveVisible;
                    var flatVisible = RectF64.Intersect(childClipVisible, childState.PolyBounds.Inflate(PictureContent.RoomOfGlyphs));
                    PreparePlanesInContent(context, childContent, childState.Flat2D, flatVisible, planTarget, reachAround, drawSpace ? areaToDraw : PixelArea.Empty, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
                continue;
            }

            if (childState.IsInSplitGroup && _preparedPlanes.SpaceGroups[firstGroup + childState.GroupIndex].IsOmittedByBudget)
            {
                continue;
            }

            var plan = childState.IsConstantW
                ? PlaneMath.CreateConstantWPagePlan(childState.PageBox, childState.Flat2D, context.MaxSide, PlaneMath.MaxPagePixels)
                : childState.Plan;
            childState.Plan = plan;

            var clipVisible = child.IsExplicitPlane && childState.Clip != 0
                ? spaceContent.GetVisible(spaceContent.Commands[child.FirstCommand], transform, effectiveVisible).Inflate(PictureContent.RoomOfGlyphs)
                : effectiveVisible;
            var clippedBounds = RectF64.Intersect(childState.PolyBounds, clipVisible);
            var touched = clippedBounds.IsEmpty
                ? default
                : new RectF64(
                    clippedBounds.Left - reachAround.Width - 1,
                    clippedBounds.Top - reachAround.Height - 1,
                    clippedBounds.Right + reachAround.Width + 1,
                    clippedBounds.Bottom + reachAround.Height + 1);
            var needsChildDraw = (hasExisting && _preparedPlanes.SpaceChildren[existing.FirstChild + i].WasNeeded)
                || (drawSpace && !clippedBounds.IsEmpty && TouchesArea(touched.RoundOut(), areaToDraw));

            var childBudgetStart = pixelsLeft;
            var pageResult = RasterizePlanePage(
                context,
                childContent,
                new Size32(plan.PageWidth, plan.PageHeight),
                new Size32(plan.ContentWidth, plan.ContentHeight),
                plan.ContentToPage,
                plan.MaxLevel + 1,
                plan.IsScaleReduced,
                isClipped: childState.IsConstantW && context.IsClipped,
                needsChildDraw,
                depth,
                ref visitsLeft,
                ref pixelsLeft,
                out var planePage);

            childState.Page = planePage;
            childState.Result = pageResult;
            childState.WasNeeded = needsChildDraw;
            childState.ChargedPixels = childBudgetStart - pixelsLeft;
            _preparedPlanes.SpaceChildren[firstChild + i] = childState;
        }

        var prepared = new PreparedSpace(
            firstChild,
            children.Length,
            firstGroup,
            groupCount,
            wasSplitLimited,
            planTarget,
            effectiveVisible,
            budgetStart - pixelsLeft,
            IsSkippedByArea: !drawSpace);
        if (hasExisting)
        {
            _preparedPlanes.UpdateSpace(existingIndex, prepared);
        }
        else
        {
            _preparedPlanes.AddSpace(context.TargetId, content.Layers, command.Shape, transform, prepared);
        }
    }

    private RenderResult RasterizePlanePage(
        in PlanePrepareContext context,
        in PictureContent planeContent,
        Size32 pageSize,
        Size32 contentSize,
        in Matrix3x2F64 contentToPage,
        int neededLevels,
        bool isScaleReduced,
        bool isClipped,
        bool needsDraw,
        int depth,
        ref int visitsLeft,
        ref long pixelsLeft,
        out PlaneTexturePage? planePage)
    {
        planePage = null;
        var result = isScaleReduced ? new RenderResult { ReducedBy = RenderLimitKinds.ImageSize } : default;
        if (depth >= LayerPlan.MaxDepth - 1)
        {
            return result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Nesting });
        }

        // Plane page pixels always count against the shared layer pixel budget (independent of Area).
        var pagePixels = (long)pageSize.Width * pageSize.Height;
        if (pagePixels > pixelsLeft)
        {
            return result.Add(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels });
        }
        pixelsLeft -= pagePixels;

        var contentView = new Rect32(Point32.Zero, contentSize);
        var planeOptions = new RenderOptions
        {
            Transform = contentToPage,
            Background = default(Color),
            BlendSpace = context.Options.BlendSpace,
            TextWeightCorrection = context.Options.TextWeightCorrection,
            IsSmallTextFitted = context.Options.IsSmallTextFitted,
            SubpixelOrder = SubpixelOrder.None,
        };

        // In a partial frame, skip drawing pages whose pixels do not touch the drawn area,
        // but still account for nested planes' pixel budgets so later planes see the exact same remaining budget.
        if (!needsDraw)
        {
            if ((planeContent.Effects & PictureEffects.HasPlanes) != 0)
            {
                var skippedTargetId = ++_nextPlaneTargetId;
                var childFullTarget = (RectF64)contentView;
                var childContext = new PlanePrepareContext(context.Commands, context.Framebuffer, skippedTargetId, planeOptions, context.MaxSide, isClipped);
                PreparePlanesInContent(childContext, planeContent, contentToPage, childFullTarget, childFullTarget, default, PixelArea.Empty, depth + 1, ref visitsLeft, ref pixelsLeft);
            }
            return result;
        }

        // Recursively prepare any nested planes inside this plane under a fresh target id before drawing its page (deepest first).
        var childTargetId = 0;
        if ((planeContent.Effects & PictureEffects.HasPlanes) != 0)
        {
            childTargetId = ++_nextPlaneTargetId;
            var childFullTarget = (RectF64)contentView;
            PixelArea childArea = contentView;
            var childContext = new PlanePrepareContext(context.Commands, context.Framebuffer, childTargetId, planeOptions, context.MaxSide, isClipped);
            PreparePlanesInContent(childContext, planeContent, contentToPage, childFullTarget, childFullTarget, default, childArea, depth + 1, ref visitsLeft, ref pixelsLeft);
        }

        var takenPage = _planeTargets.TryTake(pageSize, neededLevels);
        if (takenPage is null)
        {
            return result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Memory });
        }

        TargetPlan.TryCreate(PixelFormat.R16_G16_B16_A16_Float, planeOptions, out var plan);
        if (isClipped)
        {
            plan = plan with { IsClipped = true };
        }
        plan = (planeContent.Effects & PictureEffects.Blends) != 0 ? plan.WithWorkingTarget() : plan;
        var hasWorkingTarget = plan.WorkingFormat is not null;
        var target = _pictureTargets.TryTake(pageSize, hasDepth: !hasWorkingTarget);
        var workingTarget = hasWorkingTarget && target is not null ? _pictureTargets.TryTake(pageSize, hasDepth: true) : null;
        try
        {
            if (target is null || (hasWorkingTarget && workingTarget is null))
            {
                return result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Memory });
            }

            PixelArea area = contentView;
            var budgetBefore = pixelsLeft;
            var drawResult = DrawFrame(context.Commands, new(target.Framebuffer, workingTarget, contentView, plan, FrameExtent.Small, context.Framebuffer, childTargetId, budgetBefore), planeContent, planeOptions, area, area);
            pixelsLeft = Math.Max(0, pixelsLeft - _frame.Layers.PixelsUsed);
            result = result.Add(drawResult);
            PlaneDraws++;

            // Copy level 0 content into the pooled mipmapped texture, repeat border pixels into any 2^k alignment padding
            // by doubling (at most 2*k copies per axis), and generate mip levels 1..MaxLevel via ImageReduce16.
            CopyPageWithPadding(context.Commands, target.Texture, takenPage.ImageTexture.Texture, contentSize, pageSize);

            if (neededLevels > 1)
            {
                _imageStore.GenerateMipmaps(context.Commands, takenPage.ImageTexture, pageSize, neededLevels);
            }
            takenPage.ImageTexture.Readers.Add(context.Commands.CurrentRecording);
            planePage = takenPage;
            return result;
        }
        finally
        {
            if (target is not null)
            {
                _pictureTargets.Return(target);
            }
            if (workingTarget is not null)
            {
                _pictureTargets.Return(workingTarget);
            }
        }
    }

    private void StorePrepared(bool hasExisting, int existingIndex, int targetId, PictureLayers? layers, int planeIndex, in Matrix3x2F64 transform, in PreparedPlane prepared)
    {
        if (hasExisting)
        {
            _preparedPlanes.Update(existingIndex, prepared);
        }
        else
        {
            _preparedPlanes.Add(targetId, layers, planeIndex, transform, prepared);
        }
    }

    internal static void CopyPageWithPadding(CommandBuffer commands, Texture src, Texture dst, Size32 contentSize, Size32 pageSize)
    {
        commands.CopyTexture(src, 0, 0, 0, 0, 0, dst, 0, 0, 0, 0, 0, (uint)contentSize.Width, (uint)contentSize.Height, 1, 1);

        if (contentSize.Width < pageSize.Width)
        {
            var srcX = (uint)(contentSize.Width - 1);
            var remX = pageSize.Width - contentSize.Width;
            // Seed with the last content column from src -> dst, then double via src scratch (dst -> src -> dst) with no same-image hazard.
            commands.CopyTexture(src, srcX, 0, 0, 0, 0, dst, (uint)contentSize.Width, 0, 0, 0, 0, 1, (uint)contentSize.Height, 1, 1);
            var filled = 1;
            while (filled < remX)
            {
                var chunk = Math.Min(filled + 1, remX - filled);
                commands.CopyTexture(dst, srcX, 0, 0, 0, 0, src, 0, 0, 0, 0, 0, (uint)chunk, (uint)contentSize.Height, 1, 1);
                commands.CopyTexture(src, 0, 0, 0, 0, 0, dst, (uint)(contentSize.Width + filled), 0, 0, 0, 0, (uint)chunk, (uint)contentSize.Height, 1, 1);
                filled += chunk;
            }
        }

        if (contentSize.Height < pageSize.Height)
        {
            var srcY = (uint)(contentSize.Height - 1);
            var remY = pageSize.Height - contentSize.Height;
            var filled = 0;
            if (contentSize.Width == pageSize.Width)
            {
                commands.CopyTexture(src, 0, srcY, 0, 0, 0, dst, 0, (uint)contentSize.Height, 0, 0, 0, (uint)pageSize.Width, 1, 1, 1);
                filled = 1;
            }
            while (filled < remY)
            {
                var chunk = Math.Min(filled + 1, remY - filled);
                commands.CopyTexture(dst, 0, srcY, 0, 0, 0, src, 0, 0, 0, 0, 0, (uint)pageSize.Width, (uint)chunk, 1, 1);
                commands.CopyTexture(src, 0, 0, 0, 0, 0, dst, 0, (uint)(contentSize.Height + filled), 0, 0, 0, (uint)pageSize.Width, (uint)chunk, 1, 1);
                filled += chunk;
            }
        }
    }

    private static bool TouchesArea(Rect32 pixels, in PixelArea area)
    {
        if (pixels.IsEmpty)
        {
            return false;
        }
        if (area.IsEverything)
        {
            return true;
        }
        for (var i = 0; i < area.Count; i++)
        {
            if (pixels.IntersectsWith(area[i]))
            {
                return true;
            }
        }
        return false;
    }

    private void TrimPlanes()
    {
        _planeTargets.Clear();
        _preparedPlanes.Clear();
    }
}
