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
    private readonly PreparedPlaneList _preparedPlanes = new();
    private Shader[]? _planeShaders;

    private Shader[] GetPlaneShaders()
        => _planeShaders ??=
        [
            _shapeShaders[0],
            _objects.Add(_device.CreateShader(new ShaderDescription(
                ShaderStages.Fragment,
                _imageArray.IsArray ? CompiledShaders.Shaders.PlaneWithImages_frag : CompiledShaders.Shaders.PlaneWithImage_frag))),
        ];

    private void PreparePlanes(
        CommandBuffer commands,
        Framebuffer framebuffer,
        in PictureContent content,
        Rect32 view,
        in RenderOptions options,
        ref long pixelsLeft)
    {
        var fullTarget = (RectF64)view;
        var visitsLeft = VisibleImageFinder.MaxVisits;
        PreparePlanesInContent(commands, framebuffer, content, options.Transform, fullTarget, fullTarget, options, 0, ref visitsLeft, ref pixelsLeft);
    }

    private void PreparePlanesInContent(
        CommandBuffer commands,
        Framebuffer framebuffer,
        in PictureContent content,
        in Matrix3x2F64 matrix,
        RectF64 visible,
        RectF64 fullTarget,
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
            return;
        }

        foreach (ref readonly var command in content.Commands)
        {
            if (--visitsLeft < 0)
            {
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
                    PreparePlanesInContent(commands, framebuffer, pic.Content, transform, innerVisible, fullTarget, options, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
            }
            else if (command.Kind == PictureCommandKind.Layer)
            {
                ref readonly var layer = ref content.GetLayer(command);
                if ((layer.Style.Effects & PictureEffects.HasPlanes) != 0)
                {
                    var layerVisible = RectF64.Intersect(innerVisible, content.GetBoundsInPixels(layer, transform).Inflate(1));
                    SizeF64 reach = content.GetReach(layer, transform);
                    if (!layerVisible.IsEmpty && reach != default)
                    {
                        layerVisible = new(layerVisible.Left - reach.Width, layerVisible.Top - reach.Height, layerVisible.Right + reach.Width, layerVisible.Bottom + reach.Height);
                    }
                    PreparePlanesInContent(commands, framebuffer, content.GetContent(layer), transform, layerVisible, fullTarget, options, depth + 1, ref visitsLeft, ref pixelsLeft);
                }
            }
            else
            {
                PrepareOnePlane(commands, framebuffer, content, command, transform, fullTarget, options, depth, ref visitsLeft, ref pixelsLeft);
            }
        }
    }

    private void PrepareOnePlane(
        CommandBuffer commands,
        Framebuffer framebuffer,
        in PictureContent content,
        in PictureCommand command,
        in Matrix3x2F64 transform,
        RectF64 fullTarget,
        in RenderOptions options,
        int depth,
        ref int visitsLeft,
        ref long pixelsLeft)
    {
        if (_preparedPlanes.TryFind(content.Layers, command.Shape, transform, out _))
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
            targetVerts, out _, out var pagePlan))
        {
            return;
        }

        var result = pagePlan.IsScaleReduced ? new RenderResult { ReducedBy = RenderLimitKinds.ImageSize } : default;
        if (depth >= LayerPlan.MaxDepth - 1)
        {
            _preparedPlanes.Items.Add(new(content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Nesting })));
            return;
        }

        // Plane page pixels count against the shared layer pixel budget.
        var pagePixels = (long)pagePlan.PageWidth * pagePlan.PageHeight;
        if (pagePixels > pixelsLeft)
        {
            _preparedPlanes.Items.Add(new(content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels })));
            return;
        }
        pixelsLeft -= pagePixels;

        var pageSize = new Size32(pagePlan.PageWidth, pagePlan.PageHeight);
        var pageView = new Rect32(Point32.Zero, pageSize);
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

        // Recursively prepare any nested planes inside this plane before drawing its page (deepest first).
        if ((planeContent.Effects & PictureEffects.HasPlanes) != 0)
        {
            PreparePlanesInContent(commands, framebuffer, planeContent, pagePlan.ContentToPage, (RectF64)pageView, (RectF64)pageView, planeOptions, depth + 1, ref visitsLeft, ref pixelsLeft);
        }

        var neededLevels = pagePlan.MaxLevel + 1;
        var planePage = _planeTargets.TryTake(pageSize, neededLevels);
        if (planePage is null)
        {
            _preparedPlanes.Items.Add(new(content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Memory })));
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
                _preparedPlanes.Items.Add(new(content.Layers, command.Shape, transform, pagePlan, null, result.Add(new RenderResult { OmittedBy = RenderLimitKinds.Memory })));
                return;
            }

            PixelArea area = pageView;
            var savedPlanes = _frame.PreparedPlanes;
            var savedUsed = _frame.PlanePixelsUsed;
            _frame.PreparedPlanes = _preparedPlanes.Items.Count > 0 ? _preparedPlanes : null;
            _frame.PlanePixelsUsed = 0;
            var drawResult = DrawFrame(commands, new(target.Framebuffer, workingTarget, pageView, plan, FrameExtent.Small, framebuffer), planeContent, planeOptions, area, area);
            _frame.PreparedPlanes = savedPlanes;
            _frame.PlanePixelsUsed = savedUsed;
            result = result.Add(drawResult);

            // Copy level 0 into the pooled mipmapped texture and generate mip levels 1..MaxLevel via ImageReduce16.
            commands.CopyTexture(target.Texture, 0, 0, 0, 0, 0, planePage.ImageTexture.Texture, 0, 0, 0, 0, 0, (uint)pageSize.Width, (uint)pageSize.Height, 1, 1);
            if (neededLevels > 1)
            {
                _imageStore.GenerateMipmaps(commands, planePage.ImageTexture, pageSize, neededLevels);
            }
            planePage.ImageTexture.Readers.Add(commands.CurrentRecording);
            _preparedPlanes.Items.Add(new(content.Layers, command.Shape, transform, pagePlan, planePage, result));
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

    private void TrimPlanes()
    {
        _planeTargets.Clear();
        _preparedPlanes.Clear();
    }
}
