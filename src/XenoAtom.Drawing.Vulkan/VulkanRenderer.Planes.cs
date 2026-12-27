// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// Planes with perspective. Visible plane pages are rasterized once into pooled mipmapped textures before the main frame builds.
public sealed partial class VulkanRenderer
{
    private readonly PlaneTargets _planeTargets;
    private readonly PreparedPlaneTable _preparedPlanes = new();
    private int _nextPlaneTargetId;
    private Shader[]? _planeShaders;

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

    private int PreparePlanes(
        CommandBuffer commands,
        Framebuffer framebuffer,
        in PictureContent content,
        Rect32 view,
        in PixelArea areaToDraw,
        in RenderOptions options,
        ref long pixelsLeft)
    {
        var targetId = ++_nextPlaneTargetId;
        var fullTarget = (RectF64)view;
        var visitsLeft = VisibleImageFinder.MaxVisits;
        PreparePlanesInContent(commands, framebuffer, targetId, content, options.Transform, fullTarget, fullTarget, default, areaToDraw, options, 0, ref visitsLeft, ref pixelsLeft);
        return targetId;
    }

    private void PreparePlanesInContent(
        CommandBuffer commands,
        Framebuffer framebuffer,
        int targetId,
        in PictureContent content,
        in Matrix3x2F64 matrix,
        RectF64 visible,
        RectF64 fullTarget,
        SizeF64 reachAround,
        in PixelArea areaToDraw,
        in RenderOptions options,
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
            if (command.Kind is not (PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane))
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
                    PreparePlanesInContent(commands, framebuffer, targetId, pic.Content, transform, innerVisible, fullTarget, reachAround, areaToDraw, options, depth + 1, ref visitsLeft, ref pixelsLeft);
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
                    PreparePlanesInContent(commands, framebuffer, targetId, content.GetContent(layer), transform, layerVisible, innerTarget, innerReach, innerArea, options, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
            }
            else
            {
                PrepareOnePlane(commands, framebuffer, targetId, content, command, transform, innerVisible, fullTarget, reachAround, areaToDraw, options, depth, ref visitsLeft, ref pixelsLeft);
            }
        }
    }

    private void PrepareOnePlane(
        CommandBuffer commands,
        Framebuffer framebuffer,
        int targetId,
        in PictureContent content,
        in PictureCommand command,
        in Matrix3x2F64 transform,
        RectF64 visible,
        RectF64 fullTarget,
        SizeF64 reachAround,
        in PixelArea areaToDraw,
        in RenderOptions options,
        int depth,
        ref int visitsLeft,
        ref long pixelsLeft)
    {
        if (_preparedPlanes.ContainsExact(targetId, content.Layers, command.Shape, transform))
        {
            return;
        }

        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);
        var combined = plane.Transform * (Matrix4x4F64)transform;
        var maxSide = Math.Min(_planeTargets.MaxTextureSize, _images.MaxPictureSize);

        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryPlanPage(
            layer.Bounds, layer.ClipReach, combined, plane.Options, fullTarget,
            maxSide, PlaneMath.MaxPagePixels,
            targetVerts, out var vertCount, out var pagePlan))
        {
            return;
        }

        var polyBounds = PlaneMath.ComputePolygonBounds(targetVerts[..vertCount]);
        if (RectF64.Intersect(polyBounds, visible).IsEmpty)
        {
            return;
        }

        var result = pagePlan.IsScaleReduced ? new RenderResult { ReducedBy = RenderLimitKinds.ImageSize } : default;
        if (depth >= LayerPlan.MaxDepth - 1)
        {
            _preparedPlanes.Add(targetId, content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Nesting }));
            return;
        }

        // Plane page pixels always count against the shared layer pixel budget (independent of Area).
        var pagePixels = (long)pagePlan.PageWidth * pagePlan.PageHeight;
        if (pagePixels > pixelsLeft)
        {
            _preparedPlanes.Add(targetId, content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }));
            return;
        }
        pixelsLeft -= pagePixels;

        // In a partial frame, skip drawing pages whose pixels (plus the reach of any filtered layers around them) do not touch the drawn area.
        var touchedBounds = new RectF64(
            polyBounds.Left - reachAround.Width - 1,
            polyBounds.Top - reachAround.Height - 1,
            polyBounds.Right + reachAround.Width + 1,
            polyBounds.Bottom + reachAround.Height + 1);
        if (!TouchesArea(touchedBounds.RoundOut(), areaToDraw))
        {
            _preparedPlanes.Add(targetId, content.Layers, command.Shape, transform, pagePlan, null, result, isSkippedByArea: true);
            return;
        }

        var pageSize = new Size32(pagePlan.PageWidth, pagePlan.PageHeight);
        var contentSize = new Size32(pagePlan.ContentWidth, pagePlan.ContentHeight);
        var contentView = new Rect32(Point32.Zero, contentSize);
        var planeContent = content.GetContent(layer);
        var planeOptions = new RenderOptions
        {
            Transform = pagePlan.ContentToPage,
            Background = default(Color),
            BlendSpace = options.BlendSpace,
            TextWeightCorrection = options.TextWeightCorrection,
            IsSmallTextFitted = options.IsSmallTextFitted,
            SubpixelOrder = SubpixelOrder.None,
        };

        // Recursively prepare any nested planes inside this plane under a fresh target id before drawing its page (deepest first).
        var childTargetId = 0;
        if ((planeContent.Effects & PictureEffects.HasPlanes) != 0)
        {
            childTargetId = ++_nextPlaneTargetId;
            var childFullTarget = (RectF64)contentView;
            PixelArea childArea = contentView;
            PreparePlanesInContent(commands, framebuffer, childTargetId, planeContent, pagePlan.ContentToPage, childFullTarget, childFullTarget, default, childArea, planeOptions, depth + 1, ref visitsLeft, ref pixelsLeft);
        }

        var neededLevels = pagePlan.MaxLevel + 1;
        var planePage = _planeTargets.TryTake(pageSize, neededLevels);
        if (planePage is null)
        {
            _preparedPlanes.Add(targetId, content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Memory }));
            return;
        }

        TargetPlan.TryCreate(PixelFormat.R16_G16_B16_A16_Float, planeOptions, out var plan);
        plan = (planeContent.Effects & PictureEffects.Blends) != 0 ? plan.WithWorkingTarget() : plan;
        var hasWorkingTarget = plan.WorkingFormat is not null;
        var target = _pictureTargets.TryTake(pageSize, hasDepth: !hasWorkingTarget);
        var workingTarget = hasWorkingTarget && target is not null ? _pictureTargets.TryTake(pageSize, hasDepth: true) : null;
        try
        {
            if (target is null || (hasWorkingTarget && workingTarget is null))
            {
                _preparedPlanes.Add(targetId, content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Memory }));
                return;
            }

            PixelArea area = contentView;
            var budgetBefore = pixelsLeft;
            var drawResult = DrawFrame(commands, new(target.Framebuffer, workingTarget, contentView, plan, FrameExtent.Small, framebuffer, childTargetId, budgetBefore), planeContent, planeOptions, area, area);
            pixelsLeft = Math.Min(pixelsLeft, _frame.Layers.PixelsLeft);
            result = result.Add(drawResult);
            PlaneDraws++;

            // Copy level 0 content into the pooled mipmapped texture, repeat border pixels into any 2^k alignment padding,
            // and generate mip levels 1..MaxLevel via ImageReduce16.
            var dstTexture = planePage.ImageTexture.Texture;
            commands.CopyTexture(target.Texture, 0, 0, 0, 0, 0, dstTexture, 0, 0, 0, 0, 0, (uint)contentSize.Width, (uint)contentSize.Height, 1, 1);
            if (contentSize.Width < pageSize.Width)
            {
                var srcX = (uint)(contentSize.Width - 1);
                for (var dstX = contentSize.Width; dstX < pageSize.Width; dstX++)
                {
                    commands.CopyTexture(target.Texture, srcX, 0, 0, 0, 0, dstTexture, (uint)dstX, 0, 0, 0, 0, 1, (uint)contentSize.Height, 1, 1);
                }
            }
            if (contentSize.Height < pageSize.Height)
            {
                var srcY = (uint)(contentSize.Height - 1);
                if (contentSize.Width < pageSize.Width)
                {
                    // Stage the full padded last row back to target.Texture so all row copies are target -> dstTexture with no same-image hazard.
                    commands.CopyTexture(dstTexture, 0, srcY, 0, 0, 0, target.Texture, 0, srcY, 0, 0, 0, (uint)pageSize.Width, 1, 1, 1);
                }
                for (var dstY = contentSize.Height; dstY < pageSize.Height; dstY++)
                {
                    commands.CopyTexture(target.Texture, 0, srcY, 0, 0, 0, dstTexture, 0, (uint)dstY, 0, 0, 0, (uint)pageSize.Width, 1, 1, 1);
                }
            }

            if (neededLevels > 1)
            {
                _imageStore.GenerateMipmaps(commands, planePage.ImageTexture, pageSize, neededLevels);
            }
            planePage.ImageTexture.Readers.Add(commands.CurrentRecording);
            _preparedPlanes.Add(targetId, content.Layers, command.Shape, transform, pagePlan, planePage, result);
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
