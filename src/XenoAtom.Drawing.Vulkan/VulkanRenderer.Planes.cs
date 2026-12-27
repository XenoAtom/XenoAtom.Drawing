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
    private int _nextPlaneTargetId;
    private Shader[]? _planeShaders;
    private Shader[]? _seamlessPlaneShaders;

    /// <summary>Gets how many plane pages the last frame rasterized.</summary>
    internal int PlaneDraws { get; private set; }

    /// <summary>Gets how many visible planes failed exact page lookup in the last frame (must be 0).</summary>
    internal int MissedPlanes => _preparedPlanes.MissedPlanes;

    private void TrimPlanes()
    {
        _planeTargets.Clear();
        _preparedPlanes.Clear();
    }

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
                PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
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

        var hasExisting = _preparedPlanes.Planes.TryFindExact(context.TargetId, content.Layers, command.Shape, transform, out var existingIndex, out var existing);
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
        var prepared = new PreparedPlane(pagePlan, planePage, result, planTarget, budgetStart - pixelsLeft, IsSkippedByArea: !needsDraw && planePage is null && result.IsComplete);
        if (hasExisting)
        {
            _preparedPlanes.Planes.Update(existingIndex, prepared);
        }
        else
        {
            _preparedPlanes.Planes.Add(context.TargetId, content.Layers, command.Shape, transform, prepared);
        }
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

        var hasExisting = _preparedPlanes.Spaces.TryFindExact(context.TargetId, content.Layers, command.Shape, transform, out var existingIndex, out var existing);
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

        // Fast path: reuse existing SpacePlan when planTarget is unchanged, only rasterizing children
        // newly exposed by this occurrence's clip or drawn area (so same picture drawn under two clips never drops a child).
        if (hasExisting && planTarget == existing.FullTarget)
        {
            if (!touchesSpaceArea)
            {
                return;
            }
            var charged = existing.ChargedPixels;
            var existingPlan = existing.Plan;
            for (var i = 0; i < existingPlan.ChildCount; i++)
            {
                var childIndex = existingPlan.FirstChild + i;
                var childState = _preparedPlanes.SpacePlans.Children[childIndex];
                if (!childState.HasPieces)
                {
                    continue;
                }
                var childContent = GetSpaceChildContent(content, space, spaceContent, children[i]);
                if (childState.IsConstantW && !childState.IsInSplitGroup)
                {
                    if ((childContent.Effects & PictureEffects.HasPlanes) != 0)
                    {
                        var childClipVisible = children[i].IsExplicitPlane && childState.Clip != 0
                            ? spaceContent.GetVisible(spaceContent.Commands[children[i].FirstCommand], transform, visible)
                            : visible;
                        var flatVisible = RectF64.Intersect(childClipVisible, childState.PolyBounds.Inflate(PictureContent.RoomOfGlyphs));
                        PreparePlanesInContent(context, childContent, childState.Flat2D, flatVisible, planTarget, reachAround, areaToDraw, depth + 1, ref visitsLeft, ref pixelsLeft);
                    }
                    continue;
                }

                var childData = _preparedPlanes.SpaceChildData[childIndex];
                if (childData.WasNeeded)
                {
                    continue;
                }
                if (childState.IsInSplitGroup && _preparedPlanes.SpaceGroupOmittedByBudget[existingPlan.FirstGroup + childState.GroupIndex])
                {
                    continue;
                }

                if (!NeedsSpaceChildDraw(spaceContent, children[i], childState, transform, visible, reachAround, areaToDraw))
                {
                    continue;
                }

                pixelsLeft += childData.ChargedPixels;
                charged -= childData.ChargedPixels;
                var childBudgetStart = pixelsLeft;
                var plan = childState.Plan;
                var pageResult = RasterizePlanePage(
                    context, childContent, new Size32(plan.PageWidth, plan.PageHeight), new Size32(plan.ContentWidth, plan.ContentHeight),
                    plan.ContentToPage, plan.MaxLevel + 1, plan.IsScaleReduced,
                    isClipped: childState.IsConstantW && context.IsClipped, needsDraw: true, depth,
                    ref visitsLeft, ref pixelsLeft, out var planePage);

                childData.Page = planePage;
                childData.Result = pageResult;
                childData.WasNeeded = true;
                childData.ChargedPixels = childBudgetStart - pixelsLeft;
                charged += childData.ChargedPixels;
                _preparedPlanes.SpaceChildData[childIndex] = childData;
            }

            _preparedPlanes.Spaces.Update(existingIndex, existing with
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

        // Build SpacePlan once on planTarget (never looking at clips or Area) before any recursive PreparePlanesInContent calls.
        var spacePlan = _preparedPlanes.SpacePlans.Add(content, command, transform, planTarget, context.MaxSide);
        _preparedPlanes.SpaceChildData.UnsafeSetCount(spacePlan.FirstChild + spacePlan.ChildCount);
        _preparedPlanes.SpaceChildData.AsSpan().Slice(spacePlan.FirstChild, spacePlan.ChildCount).Clear();
        _preparedPlanes.SpaceGroupOmittedByBudget.UnsafeSetCount(spacePlan.FirstGroup + spacePlan.GroupCount);

        // Charge each split component's full-target pixels once here (independent of Area and FrameBuilder partial skips).
        for (var g = 0; g < spacePlan.GroupCount; g++)
        {
            var groupIndex = spacePlan.FirstGroup + g;
            var group = _preparedPlanes.SpacePlans.Groups[groupIndex];
            var isOmittedByBudget = false;
            if (group.IsSplitGroup)
            {
                var groupPixels = (long)group.ComponentPixels.Width * group.ComponentPixels.Height;
                if (groupPixels > pixelsLeft)
                {
                    isOmittedByBudget = true;
                }
                else
                {
                    pixelsLeft -= groupPixels;
                }
            }
            _preparedPlanes.SpaceGroupOmittedByBudget[groupIndex] = isOmittedByBudget;
        }

        // Rasterize pages for each child that needs one (perspective/Scale planes, plus constant-w planes in split components).
        // Never hold a ref across recursive PreparePlanesInContent calls.
        for (var i = 0; i < spacePlan.ChildCount; i++)
        {
            var childIndex = spacePlan.FirstChild + i;
            var childState = _preparedPlanes.SpacePlans.Children[childIndex];
            if (!childState.HasPieces)
            {
                continue;
            }
            var childContent = GetSpaceChildContent(content, space, spaceContent, children[i]);

            if (childState.IsConstantW && !childState.IsInSplitGroup)
            {
                if ((childContent.Effects & PictureEffects.HasPlanes) != 0)
                {
                    var childClipVisible = children[i].IsExplicitPlane && childState.Clip != 0
                        ? spaceContent.GetVisible(spaceContent.Commands[children[i].FirstCommand], transform, effectiveVisible)
                        : effectiveVisible;
                    var flatVisible = RectF64.Intersect(childClipVisible, childState.PolyBounds.Inflate(PictureContent.RoomOfGlyphs));
                    PreparePlanesInContent(context, childContent, childState.Flat2D, flatVisible, planTarget, reachAround, drawSpace ? areaToDraw : PixelArea.Empty, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
                continue;
            }

            if (childState.IsInSplitGroup && _preparedPlanes.SpaceGroupOmittedByBudget[spacePlan.FirstGroup + childState.GroupIndex])
            {
                continue;
            }

            var plan = childState.Plan;
            var needsChildDraw = (hasExisting && _preparedPlanes.SpaceChildData[existing.Plan.FirstChild + i].WasNeeded)
                || (drawSpace && NeedsSpaceChildDraw(spaceContent, children[i], childState, transform, effectiveVisible, reachAround, areaToDraw));

            var childBudgetStart = pixelsLeft;
            var pageResult = RasterizePlanePage(
                context, childContent, new Size32(plan.PageWidth, plan.PageHeight), new Size32(plan.ContentWidth, plan.ContentHeight),
                plan.ContentToPage, plan.MaxLevel + 1, plan.IsScaleReduced,
                isClipped: childState.IsConstantW && context.IsClipped, needsChildDraw, depth,
                ref visitsLeft, ref pixelsLeft, out var planePage);

            _preparedPlanes.SpaceChildData[childIndex] = new PreparedSpaceChildData
            {
                Page = planePage,
                Result = pageResult,
                ChargedPixels = childBudgetStart - pixelsLeft,
                WasNeeded = needsChildDraw,
            };
        }

        var prepared = new PreparedSpace(
            spacePlan,
            planTarget,
            effectiveVisible,
            budgetStart - pixelsLeft,
            IsSkippedByArea: !drawSpace);
        if (hasExisting)
        {
            _preparedPlanes.Spaces.Update(existingIndex, prepared);
        }
        else
        {
            _preparedPlanes.Spaces.Add(context.TargetId, content.Layers, command.Shape, transform, prepared);
        }
    }

    private static PictureContent GetSpaceChildContent(in PictureContent content, in PictureSpace space, in PictureContent spaceContent, in PictureSpaceChild child)
    {
        if (child.IsExplicitPlane)
        {
            ref readonly var childCmd = ref spaceContent.Commands[child.FirstCommand];
            ref readonly var plane = ref spaceContent.GetPlane(childCmd);
            return spaceContent.GetContent(spaceContent.GetPlaneLayer(plane));
        }
        return content.GetSpaceChildContent(space, child);
    }

    private static bool NeedsSpaceChildDraw(
        in PictureContent spaceContent,
        in PictureSpaceChild child,
        in SpaceChildPlan childState,
        in Matrix3x2F64 transform,
        RectF64 visible,
        SizeF64 reachAround,
        in PixelArea areaToDraw)
    {
        var clipVisible = child.IsExplicitPlane && childState.Clip != 0
            ? spaceContent.GetVisible(spaceContent.Commands[child.FirstCommand], transform, visible).Inflate(PictureContent.RoomOfGlyphs)
            : visible;
        var clippedBounds = RectF64.Intersect(childState.PolyBounds, clipVisible);
        if (clippedBounds.IsEmpty)
        {
            return false;
        }
        var touched = new RectF64(
            clippedBounds.Left - reachAround.Width - 1,
            clippedBounds.Top - reachAround.Height - 1,
            clippedBounds.Right + reachAround.Width + 1,
            clippedBounds.Bottom + reachAround.Height + 1);
        return TouchesArea(touched.RoundOut(), areaToDraw);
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

        // In a partial frame, skip renting/drawing GPU textures for pages outside the drawn area,
        // but still account for nested planes AND internal layers/blurs so later draws see the exact same budget.
        if (!needsDraw)
        {
            var skippedTargetId = 0;
            if ((planeContent.Effects & PictureEffects.HasPlanes) != 0)
            {
                skippedTargetId = ++_nextPlaneTargetId;
                var childFullTarget = (RectF64)contentView;
                var childContext = new PlanePrepareContext(context.Commands, context.Framebuffer, skippedTargetId, planeOptions, context.MaxSide, isClipped);
                PreparePlanesInContent(childContext, planeContent, contentToPage, childFullTarget, childFullTarget, default, PixelArea.Empty, depth + 1, ref visitsLeft, ref pixelsLeft);
            }
            if (HasAnyLayers(planeContent))
            {
                TargetPlan.TryCreate(PixelFormat.R16_G16_B16_A16_Float, planeOptions, out var skippedPlan);
                if (isClipped)
                {
                    skippedPlan = skippedPlan with { IsClipped = true };
                }
                var savedPrepared = _frame.PreparedPlanes;
                var savedTargetId = _frame.PlaneTargetId;
                var savedMaxPixels = _frame.MaxLayerPixels;
                try
                {
                    _frame.Slots = _frameSlots;
                    _frame.PreparedPlanes = skippedTargetId != 0 && (_preparedPlanes.Count > 0 || _preparedPlanes.OmittedBy != RenderLimitKinds.None) ? _preparedPlanes : null;
                    _frame.PlaneTargetId = skippedTargetId;
                    _frame.MaxLayerPixels = pixelsLeft;
                    _frame.BeginFrame(FrameExtent.Small);
                    _images.BeginFrame(isPart: true);
                    var text = new TextOptions(planeOptions.TextWeightCorrection, new(SubpixelOrder.None, planeOptions.IsSmallTextFitted));
                    _frame.Build(planeContent, contentToPage, contentView, hasDepth: true, skippedPlan.IsEncoded, skippedPlan.IsClipped, skippedPlan.DitheredBits, text, contentView);
                    _images.EndFrame();
                    pixelsLeft = Math.Max(0, pixelsLeft - _frame.Layers.PixelsUsed);
                }
                finally
                {
                    _frame.PreparedPlanes = savedPrepared;
                    _frame.PlaneTargetId = savedTargetId;
                    _frame.MaxLayerPixels = savedMaxPixels;
                }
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

    private static bool HasAnyLayers(in PictureContent content, int depth = 0)
    {
        if (content.Layers is not null)
        {
            return true;
        }
        if (depth >= LayerPlan.MaxDepth || content.Objects.IsEmpty)
        {
            return false;
        }
        foreach (var obj in content.Objects)
        {
            if (obj is Picture picture && HasAnyLayers(picture.Content, depth + 1))
            {
                return true;
            }
        }
        return false;
    }

    private static bool TouchesArea(Rect32 bounds, in PixelArea area)
    {
        for (var i = 0; i < area.Count; i++)
        {
            if (bounds.IntersectsWith(area[i]))
            {
                return true;
            }
        }
        return false;
    }

    // Copies the content rectangle into level 0 of the mipmapped plane texture and repeats the last drawn column/row
    // into any 2^k alignment padding by doubling the filled strip (at most 2*ceil(log2(pad)) copies instead of pad copies).
    internal static void CopyPageWithPadding(CommandBuffer commands, Texture source, Texture destination, Size32 contentSize, Size32 pageSize)
    {
        commands.CopyTexture(source, 0, 0, 0, 0, 0, destination, 0, 0, 0, 0, 0, (uint)contentSize.Width, (uint)contentSize.Height, 1, 1);

        var padRight = pageSize.Width - contentSize.Width;
        if (padRight > 0)
        {
            var lastX = (uint)(contentSize.Width - 1);
            commands.CopyTexture(source, lastX, 0, 0, 0, 0, destination, (uint)contentSize.Width, 0, 0, 0, 0, 1, (uint)contentSize.Height, 1, 1);
            var filled = 1;
            while (filled < padRight)
            {
                var step = Math.Min(filled, padRight - filled);
                commands.CopyTexture(destination, (uint)contentSize.Width, 0, 0, 0, 0, destination, (uint)(contentSize.Width + filled), 0, 0, 0, 0, (uint)step, (uint)contentSize.Height, 1, 1);
                filled += step;
            }
        }

        var padBottom = pageSize.Height - contentSize.Height;
        if (padBottom > 0)
        {
            var lastY = (uint)(contentSize.Height - 1);
            commands.CopyTexture(destination, 0, lastY, 0, 0, 0, destination, 0, (uint)contentSize.Height, 0, 0, 0, (uint)pageSize.Width, 1, 1, 1);
            var filled = 1;
            while (filled < padBottom)
            {
                var step = Math.Min(filled, padBottom - filled);
                commands.CopyTexture(destination, 0, (uint)contentSize.Height, 0, 0, 0, destination, 0, (uint)(contentSize.Height + filled), 0, 0, 0, (uint)pageSize.Width, (uint)step, 1, 1);
                filled += step;
            }
        }
    }
}
