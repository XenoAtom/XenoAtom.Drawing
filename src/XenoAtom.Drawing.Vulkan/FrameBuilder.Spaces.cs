// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// 3D spaces with depth sorting and cuts. SpacePlans built each space once during VulkanRenderer.PreparePlanes;
// FrameBuilder consumes the cached groups/pieces/vertices, drawing unsplit components identically to Step (1)
// and wrapping split components in a seamless plane LayerPage with exact canonical edges.
internal sealed partial class FrameBuilder
{
    private UnsafeList<PointF64> _spacePieceVerts = new(16);
    private int _spaceDepth;

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddSpace(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (PreparedPlanes is null)
        {
            return;
        }
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack() || _spaceDepth >= LayerPlan.MaxDepth)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return;
        }

        ref readonly var space = ref content.GetSpace(command);
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var spaceContent = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);
        if (children.IsEmpty)
        {
            return;
        }

        var passMatrix = GetMatrixInTarget(transform);
        var lookupMatrix = _planeToTarget.IsIdentity ? passMatrix : GetExactMatrixInTarget(transform) * _planeToTarget;

        if (!PreparedPlanes.Spaces.TryFind(PlaneTargetId, content.Layers, command.Shape, lookupMatrix, out var prepared))
        {
            // Only a space that reaches into what is visible at the root of a frame is a fault, matching AddPlane.
            if (PreparedPlanes.OmittedBy == RenderLimitKinds.None && _planeToTarget.IsIdentity)
            {
                var checkBounds = content.GetSpaceBoundsInPixels(space, transform);
                if (!RectF64.Intersect(checkBounds, _clips[clip].Rect.Inflate(-1)).IsEmpty)
                {
                    PreparedPlanes.MissedPlanes++;
                    Debug.Fail("Prepared space lookup failed for a visible space.");
                }
            }
            return;
        }

        var plan = prepared.Plan;
        if (plan.WasSplitLimited)
        {
            _reducedBy |= RenderLimitKinds.Planes;
        }

        // Propagate limits reported while rasterizing this space's child pages.
        for (var i = 0; i < plan.ChildCount; i++)
        {
            ref readonly var childResult = ref PreparedPlanes.SpaceChildData.UnsafeGetRefAt(plan.FirstChild + i).Result;
            AddLimit(childResult.OmittedBy);
            _reducedBy |= childResult.ReducedBy;
        }

        if (plan.GroupCount == 0)
        {
            return;
        }

        var hasInvPlaneToTarget = !_planeToTarget.IsIdentity;
        var invPlaneToTarget = Matrix3x2F64.Identity;
        if (hasInvPlaneToTarget && !_planeToTarget.TryInvert(out invPlaneToTarget))
        {
            return;
        }

        // Text inside a space always uses grayscale antialiasing so it does not change look while cards turn.
        var outerTextLook = _textLook;
        _textLook = _textLook with { Order = SubpixelOrder.None };

        if (!TryAddClips(spaceContent, transform, clip, out var firstSpaceClip))
        {
            _textLook = outerTextLook;
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }

        Unsafe.SkipInit(out Matrix3x2F64 previousClipMatrix);
        if (!spaceContent.Clips.IsEmpty)
        {
            previousClipMatrix = _clipMatrix;
            _clipMatrix = transform;
        }
        _spaceDepth++;

        for (var g = 0; g < plan.GroupCount; g++)
        {
            var groupIndex = plan.FirstGroup + g;
            var group = PreparedPlanes.SpacePlans.Groups[groupIndex];
            if (!group.IsSplitGroup)
            {
                AddUnsplitSpaceGroup(content, space, spaceContent, children, plan, group, transform, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, firstSpaceClip, clip);
            }
            else
            {
                AddSplitSpaceGroup(spaceContent, children, plan, group, PreparedPlanes.SpaceGroupOmittedByBudget[groupIndex], transform, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, clip);
            }
        }

        _spaceDepth--;
        if (!spaceContent.Clips.IsEmpty)
        {
            _clipMatrix = previousClipMatrix;
        }
        _clipIndices.UnsafeSetCount(firstSpaceClip);
        _textLook = outerTextLook;
    }

    private void AddUnsplitSpaceGroup(
        in PictureContent content,
        in PictureSpace space,
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in SpacePlan plan,
        in SpaceGroupPlan group,
        in Matrix3x2F64 transform,
        in Matrix3x2F64 passMatrix,
        bool hasInvPlaneToTarget,
        in Matrix3x2F64 invPlaneToTarget,
        int firstSpaceClip,
        int outerClip)
    {
        var plans = PreparedPlanes!.SpacePlans;
        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = plans.Pieces[group.FirstPiece + p];
            var childIndex = plan.FirstChild + piece.PlaneId;
            var childState = plans.Children[childIndex];
            ref readonly var childDesc = ref children[piece.PlaneId];

            if (childState.IsConstantW)
            {
                if (childDesc.IsExplicitPlane)
                {
                    var pieceClip = GetClip(childState.Clip, firstSpaceClip, outerClip);
                    if (_clips[pieceClip].Drawn.IsEmpty)
                    {
                        continue;
                    }
                    ref readonly var childCmd = ref spaceContent.Commands[childDesc.FirstCommand];
                    ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                    ref readonly var planeLayer = ref spaceContent.GetPlaneLayer(plane);
                    var combinedPass = plane.Transform * (Matrix4x4F64)transform;
                    if (!PlaneMath.TryGetFlatMatrix(combinedPass, out var flat2DPass, out _))
                    {
                        continue;
                    }
                    var flatContent = spaceContent.GetContent(planeLayer);
                    if ((flatContent.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) == 0)
                    {
                        Add(flatContent, flat2DPass, pieceClip);
                    }
                    else
                    {
                        AddLayer(flatContent, planeLayer.GetContentInPixels(flat2DPass), 1f, isSeamless: false, flat2DPass, pieceClip);
                    }
                }
                else
                {
                    var runContent = content.GetSpaceChildContent(space, childDesc);
                    if ((childDesc.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) == 0)
                    {
                        AddCommands(runContent, transform, firstSpaceClip, outerClip);
                    }
                    else
                    {
                        var runBounds = childDesc.Effects.GetPixels(childDesc.ClipReach.GetPixels(childDesc.Bounds, transform));
                        AddLayer(runContent, runBounds, 1f, isSeamless: false, transform, outerClip);
                    }
                }
            }
            else
            {
                ref readonly var childData = ref PreparedPlanes.SpaceChildData.UnsafeGetRefAt(childIndex);
                if (childData.Page is null)
                {
                    continue;
                }
                var pieceClip = GetClip(childState.Clip, firstSpaceClip, outerClip);
                if (_clips[pieceClip].Drawn.IsEmpty)
                {
                    continue;
                }
                EmitSpacePlanePiece(spaceContent, children, piece, childState, childData.Page, childData.MaxLevel, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, pieceClip, isInPlaneSeamless: false);
            }
        }
    }

    private void AddSplitSpaceGroup(
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in SpacePlan plan,
        in SpaceGroupPlan group,
        bool isOmittedByBudget,
        in Matrix3x2F64 transform,
        in Matrix3x2F64 passMatrix,
        bool hasInvPlaneToTarget,
        in Matrix3x2F64 invPlaneToTarget,
        int outerClip)
    {
        if (isOmittedByBudget)
        {
            AddLimit(RenderLimitKinds.LayerPixels);
            return;
        }
        var groupRectPass = hasInvPlaneToTarget
            ? invPlaneToTarget.TransformBounds((RectF64)group.ComponentPixels).Offset(new(_way.Width, _way.Height))
            : ((RectF64)group.ComponentPixels).Offset(new(_way.Width, _way.Height));
        var pixels = Rect32.Intersect(groupRectPass.RoundOut(), _clips[outerClip].Pixels);
        var visible = GetVisible(pixels);
        if (visible.IsEmpty)
        {
            return;
        }
        if (_clips.Count >= _maxClips)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }
        if (!Layers.TryBeginPlaneSeamlessLayer(visible.Size, Draws.Count, out var page, out var place))
        {
            return;
        }

        var way = new Size32(place.X - visible.Left, place.Y - visible.Top);
        var clipOfGroup = AddClipOfLayer(pixels.Offset(way), visible.Offset(way));
        var outer = (_hasDepth, _isSeamless, _textLook, Paints.Target, _cut, _way, _wayOfPaints, _view);
        (_hasDepth, _isSeamless, _textLook) = (false, true, _textLook with { Order = SubpixelOrder.None });
        Paints.Target &= ~GpuPaintTarget.Dithered;
        (_cut, _way, _wayOfPaints) = (_clips[clipOfGroup].Drawn, _way + way, GetWayOfPaints(_way + way, _clips[clipOfGroup].Rect));

        var plans = PreparedPlanes!.SpacePlans;
        var groupHasClips = false;
        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = plans.Pieces[group.FirstPiece + p];
            if (plans.Children[plan.FirstChild + piece.PlaneId].Clip != 0)
            {
                groupHasClips = true;
                break;
            }
        }

        var groupFirstClip = -1;
        var savedClipMatrix = _clipMatrix;
        var groupMatrix = transform * Matrix3x2F64.CreateTranslation(way.Width, way.Height);
        if (groupHasClips)
        {
            if (TryAddClips(spaceContent, groupMatrix, clipOfGroup, out groupFirstClip))
            {
                _clipMatrix = groupMatrix;
            }
            else
            {
                AddLimit(RenderLimitKinds.Shapes);
                groupFirstClip = -1;
            }
        }

        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = plans.Pieces[group.FirstPiece + p];
            var childIndex = plan.FirstChild + piece.PlaneId;
            ref readonly var childData = ref PreparedPlanes.SpaceChildData.UnsafeGetRefAt(childIndex);
            if (childData.Page is null)
            {
                continue;
            }
            var childState = plans.Children[childIndex];
            var pieceClip = childState.Clip == 0 ? clipOfGroup : groupFirstClip >= 0 ? GetClip(childState.Clip, groupFirstClip, clipOfGroup) : -1;
            if (pieceClip < 0 || _clips[pieceClip].Drawn.IsEmpty)
            {
                continue;
            }
            EmitSpacePlanePiece(spaceContent, children, piece, childState, childData.Page, childData.MaxLevel, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, pieceClip, isInPlaneSeamless: true);
        }

        if (groupFirstClip >= 0)
        {
            _clipMatrix = savedClipMatrix;
            _clipIndices.UnsafeSetCount(groupFirstClip);
        }

        var hasContent = Layers.HasDraws(Draws.Count);
        (_hasDepth, _isSeamless, _textLook, Paints.Target, _cut, _way, _wayOfPaints, _view) = outer;
        var isVisible = hasContent && HasPlaceForLayer();
        Layers.EndLayer(Draws.Count);
        if (!isVisible)
        {
            return;
        }

        var paintTarget = GetPaintTarget(BlendMode.SourceOver);
        if ((group.Effects & PictureEffects.HasSlowChanges) == 0)
        {
            paintTarget &= ~GpuPaintTarget.Dithered;
        }
        var paintIndex = Paints.Add(ImagePaints.AsPaint(new() { Offset = new(way.Width, way.Height), Flags = (uint)GpuPaintKind.Layer | (uint)paintTarget << 16 }));
        if (Paints.IsFull)
        {
            _commandsLeft = 0;
        }
        Images.Add(Draws.Count, page, paintIndex, 1);
        var use = new LayerUse { Opacity = 1f, Mode = BlendMode.SourceOver, IsSeamless = true, Pixels = pixels, Area = pixels };
        AddFinishedLayer(use, visible, new(paintIndex, 0, 0, -1f), isEffect: false, outerClip);
    }

    private void EmitSpacePlanePiece(
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in PlanePiece piece,
        in SpaceChildPlan childState,
        PlaneTexturePage page,
        int maxLevel,
        in Matrix3x2F64 passMatrix,
        bool hasInvPlaneToTarget,
        in Matrix3x2F64 invPlaneToTarget,
        int pieceClip,
        bool isInPlaneSeamless)
    {
        if (!TryReserveDraws(pieceClip) || Shapes.Count >= _maxShapes || Math.Max(Instances.Count, Solids.Count) > _maxInstances - MaxInstancesPerFormula)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }

        var srcVerts = PreparedPlanes!.SpacePlans.Vertices.AsSpan().Slice(piece.VertexStart, piece.VertexCount);
        _spacePieceVerts.Clear();
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;
        for (var i = 0; i < srcVerts.Length; i++)
        {
            var v = new PointF64(srcVerts[i].X, srcVerts[i].Y);
            if (hasInvPlaneToTarget)
            {
                v = invPlaneToTarget.Transform(v);
            }
            var px = v.X + _way.Width;
            var py = v.Y + _way.Height;
            _spacePieceVerts.Add(new PointF64(px, py));
            minX = Math.Min(minX, px);
            minY = Math.Min(minY, py);
            maxX = Math.Max(maxX, px);
            maxY = Math.Max(maxY, py);
        }

        var polyBounds = new RectF64(minX, minY, maxX, maxY);
        if (IsOutside(polyBounds, pieceClip))
        {
            return;
        }
        var polyPixels = Rect32.Intersect(polyBounds.RoundOut(), _clips[pieceClip].Pixels);
        if (polyPixels.IsEmpty)
        {
            return;
        }

        PlaneHomography homography;
        if (childState.IsConstantW)
        {
            homography = CreateConstantWHomography(childState.PageBox, childState.Plan, hasInvPlaneToTarget);
        }
        else
        {
            ref readonly var childDesc = ref children[piece.PlaneId];
            ref readonly var childCmd = ref spaceContent.Commands[childDesc.FirstCommand];
            ref readonly var plane = ref spaceContent.GetPlane(childCmd);
            var combinedTarget = plane.Transform * (Matrix4x4F64)passMatrix;
            var targetBounds = polyBounds.Offset(new(-_way.Width, -_way.Height));
            var originX = Math.Floor(targetBounds.Left);
            var originY = Math.Floor(targetBounds.Top);
            PlaneMath.ComputePolygonCentroid(_spacePieceVerts.AsSpan(), out var refPassX, out var refPassY);
            if (!PlaneMath.TryComputeInverseHomography(childState.Plan.PageToLocal, combinedTarget, originX, originY, refPassX - _way.Width, refPassY - _way.Height, out homography))
            {
                return;
            }
        }

        EmitPlanePolygon(_spacePieceVerts.AsSpan(), polyBounds, polyPixels, homography, page, new Size32(childState.Plan.PageWidth, childState.Plan.PageHeight), maxLevel, pieceClip, isInPlaneSeamless);
    }

    // Builds the exact homography for a constant-w plane's target-pixel page (1:1 identity in normal passes,
    // or affine through _planeToTarget in halved/turned filter passes, with optional uniform scale if clamped to MaxSide).
    private PlaneHomography CreateConstantWHomography(Rect32 pageBox, in PlanePagePlan plan, bool hasPlaneToTarget)
    {
        var scaleX = (double)plan.ContentWidth / pageBox.Width;
        var scaleY = (double)plan.ContentHeight / pageBox.Height;
        if (!hasPlaneToTarget)
        {
            return new PlaneHomography(
                H00: (float)scaleX, H01: 0f, H02: 0f,
                H10: 0f, H11: (float)scaleY, H12: 0f,
                H20: 0f, H21: 0f, H22: 1f,
                OriginX: pageBox.Left, OriginY: pageBox.Top);
        }

        var toPage = _planeToTarget
            * Matrix3x2F64.CreateTranslation(-pageBox.Left, -pageBox.Top)
            * Matrix3x2F64.CreateScale(scaleX, scaleY);
        return new PlaneHomography(
            H00: (float)toPage.M11, H01: (float)toPage.M12, H02: 0f,
            H10: (float)toPage.M21, H11: (float)toPage.M22, H12: 0f,
            H20: (float)toPage.M31, H21: (float)toPage.M32, H22: 1f,
            OriginX: 0f, OriginY: 0f);
    }
}
