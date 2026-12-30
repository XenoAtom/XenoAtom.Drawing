// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// 3D spaces with depth sorting and cuts on CPU. Reuses SpacePlans on CellShared (one PlaneSpace.Build per frame)
// and wraps split components in a seamless CellLayer whose pieces disable edge widening (HasNoWidening = true).
internal sealed partial class CellFrame
{
    private UnsafeList<PointF64> _spacePieceVerts = new(16);
    private UnsafeList<(int PlaneIndex, int BuiltMaxLevel)> _spaceRasterizedPlanes = new();
    private int _spaceDepth;

    internal int PendingPlanes => _spaceRasterizedPlanes.Count;

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddSpace(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (!_isLeftOut && !HasPlace()) // What is left out still counts
        {
            AddLimitOf(content, command, transform, clip);
            return;
        }
        // Only bound recursive space nesting here; unsplit spaces need no layer, and AddSplitSpaceGroup/AddLayer check _options.MaxLayers.
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack() || _spaceDepth >= MaxLayers)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return;
        }

        Cancellation?.Check();
        ref readonly var space = ref content.GetSpace(command);
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var spaceContent = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);
        if (children.IsEmpty)
        {
            return;
        }

        // As with a GPU: nobody sorts and cuts the planes of a space that cannot be seen
        if (RectF64.Intersect(content.GetSpaceBoundsInPixels(space, transform), Clips[clip].Rect).IsEmpty)
        {
            return;
        }

        var fullTarget = _options.PlaneTarget.IsEmpty ? (RectF64)_options.Visible : _options.PlaneTarget;
        var cached = _shared.Spaces.GetOrAdd(content, command, transform, fullTarget, PlaneMath.DefaultMaxSide);
        if (cached.GroupCount == 0)
        {
            if (cached.WasSplitLimited)
            {
                _reducedBy |= RenderLimitKinds.Planes;
            }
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

        var previousClipMatrix = _clipMatrix;
        _clipMatrix = transform;
        _spaceDepth++;

        for (var g = 0; g < cached.GroupCount; g++)
        {
            var group = _shared.Spaces.Groups[cached.FirstGroup + g];
            if (!group.IsSplitGroup)
            {
                AddUnsplitSpaceGroup(content, space, spaceContent, children, cached, group, transform, firstSpaceClip, clip);
            }
            else
            {
                AddSplitSpaceGroup(content, space, spaceContent, children, cached, group, transform, clip);
            }
        }

        // Set after replaying children so an opaque full-view background plane inside the space calling ClearItems() cannot wipe it.
        if (cached.WasSplitLimited)
        {
            _reducedBy |= RenderLimitKinds.Planes;
        }

        _spaceDepth--;
        _clipMatrix = previousClipMatrix;
        _clipIndices.UnsafeSetCount(firstSpaceClip);
        _textLook = outerTextLook;
    }

    private void AddUnsplitSpaceGroup(
        in PictureContent content,
        in PictureSpace space,
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in SpacePlan cached,
        in SpaceGroupPlan group,
        in Matrix3x2F64 transform,
        int firstSpaceClip,
        int outerClip)
    {
        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = _shared.Spaces.Pieces[group.FirstPiece + p];
            var childState = _shared.Spaces.Children[cached.FirstChild + piece.PlaneId];
            ref readonly var childDesc = ref children[piece.PlaneId];

            if (childState.IsConstantW)
            {
                if (childDesc.IsExplicitPlane)
                {
                    var pieceClip = GetClip(childState.Clip, firstSpaceClip, outerClip);
                    if (pieceClip == Nothing)
                    {
                        continue;
                    }
                    ref readonly var childCmd = ref spaceContent.Commands[childDesc.FirstCommand];
                    ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                    ref readonly var planeLayer = ref spaceContent.GetPlaneLayer(plane);
                    var flatContent = spaceContent.GetContent(planeLayer);
                    var flatBounds = planeLayer.GetContentInPixels(childState.Flat2D);
                    if ((flatContent.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) == 0)
                    {
                        if (!RectF64.Intersect(flatBounds, Clips[pieceClip].Rect).IsEmpty)
                        {
                            Add(flatContent, childState.Flat2D, pieceClip);
                        }
                    }
                    else
                    {
                        AddLayer(flatContent, flatBounds, new CellLayer
                        {
                            Opacity = 1f,
                            BlendMode = BlendMode.SourceOver,
                            InnerBounds = planeLayer.Bounds,
                            ClipReach = planeLayer.ClipReach,
                        }, childState.Flat2D, pieceClip);
                    }
                }
                else
                {
                    var runContent = content.GetSpaceChildContent(space, childDesc);
                    var runBounds = childDesc.Effects.GetPixels(childDesc.ClipReach.GetPixels(childDesc.Bounds, transform));
                    if ((childDesc.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) == 0)
                    {
                        if (!RectF64.Intersect(runBounds, Clips[outerClip].Rect).IsEmpty)
                        {
                            Add(runContent, transform, outerClip);
                        }
                    }
                    else
                    {
                        AddLayer(runContent, runBounds, new CellLayer
                        {
                            Opacity = 1f,
                            BlendMode = BlendMode.SourceOver,
                            InnerBounds = childDesc.Bounds,
                            ClipReach = childDesc.ClipReach,
                        }, transform, outerClip);
                    }
                }
            }
            else
            {
                if (childState.Plan.IsScaleReduced)
                {
                    _reducedBy |= RenderLimitKinds.ImageSize;
                }
                var pieceClip = GetClip(childState.Clip, firstSpaceClip, outerClip);
                if (pieceClip == Nothing)
                {
                    continue;
                }
                ref readonly var childCmd = ref spaceContent.Commands[childDesc.FirstCommand];
                ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                ref readonly var planeLayer = ref spaceContent.GetPlaneLayer(plane);
                var planeContent = spaceContent.GetContent(planeLayer);
                var polyPixels = childState.PolyBounds.RoundOut();
                if (RectF64.Intersect(childState.PolyBounds, Clips[pieceClip].Rect).IsEmpty)
                {
                    continue;
                }
                var pixels = TryGetHomography(spaceContent, children, piece, childState, transform, childState.PolyBounds, out var homography)
                    ? Rect32.Intersect(polyPixels, Clips[pieceClip].Pixels) : default;
                if (!TryRasterizePlanePage(planeContent, childState.Plan, homography, pixels, isClipped: false, out var planeIndex, out var builtMaxLevel))
                {
                    continue;
                }
                EmitSpacePlanePiece(spaceContent, children, piece, childState, transform, planeIndex, builtMaxLevel, pieceClip, isInSplitGroup: false);
            }
        }
    }

    private void AddSplitSpaceGroup(
        in PictureContent content,
        in PictureSpace space,
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in SpacePlan cached,
        in SpaceGroupPlan group,
        in Matrix3x2F64 transform,
        int outerClip)
    {
        // Budget counts the whole component on the full target, never Area.
        if (!TryTakePixels(group.ComponentPixels, morePixels: 0))
        {
            return;
        }

        var visible = Rect32.Intersect(Clips[outerClip].Pixels, _cut);
        var groupPixels = Rect32.Intersect(group.ComponentPixels, visible);
        var groupInView = !groupPixels.IsEmpty && groupPixels.IntersectsWith(_view);

        // Rasterize each unique child plane participating in this split group once (accounting budgets even if outside Area).
        var baseOffset = _spaceRasterizedPlanes.Count;
        _spaceRasterizedPlanes.UnsafeSetCount(baseOffset + cached.ChildCount);
        for (var i = 0; i < cached.ChildCount; i++)
        {
            _spaceRasterizedPlanes[baseOffset + i] = (-2, 0); // -2 = not in this group, -1 = omitted/skipped
        }

        var groupHasClips = false;
        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = _shared.Spaces.Pieces[group.FirstPiece + p];
            var slot = baseOffset + piece.PlaneId;
            if (_spaceRasterizedPlanes[slot].PlaneIndex != -2)
            {
                continue;
            }

            var childState = _shared.Spaces.Children[cached.FirstChild + piece.PlaneId];
            if (childState.Clip != 0)
            {
                groupHasClips = true;
            }
            if (childState.Plan.IsScaleReduced)
            {
                _reducedBy |= RenderLimitKinds.ImageSize;
            }

            ref readonly var childDesc = ref children[piece.PlaneId];
            PictureContent childContent;
            if (childDesc.IsExplicitPlane)
            {
                ref readonly var childCmd = ref spaceContent.Commands[childDesc.FirstCommand];
                ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                childContent = spaceContent.GetContent(spaceContent.GetPlaneLayer(plane));
            }
            else
            {
                childContent = content.GetSpaceChildContent(space, childDesc);
            }

            var pixels = TryGetHomography(spaceContent, children, piece, childState, transform, childState.PolyBounds, out var homography) && groupInView
                ? Rect32.Intersect(childState.PolyBounds.RoundOut(), Clips[outerClip].Pixels) : default;
            if (TryRasterizePlanePage(childContent, childState.Plan, homography, pixels, isClipped: childState.IsConstantW && _options.IsClipped, out var planeIndex, out var builtMaxLevel))
            {
                _spaceRasterizedPlanes[slot] = (planeIndex, builtMaxLevel);
            }
            else
            {
                _spaceRasterizedPlanes[slot] = (-1, 0);
            }
        }

        if (groupPixels.IsEmpty || !groupInView || !HasPlace())
        {
            _spaceRasterizedPlanes.UnsafeSetCount(baseOffset);
            return;
        }
        if (_layerCount >= _options.MaxLayers)
        {
            AddLimit(RenderLimitKinds.Nesting);
            _spaceRasterizedPlanes.UnsafeSetCount(baseOffset);
            return;
        }

        var start = Items.Count;
        Items.Add(new() { Kind = CellItemKind.LayerStart, BlendMode = BlendMode.SourceOver, IsSeamless = true, Pixels = Rect32.Intersect(groupPixels, _view) });
        LayerDepth = Math.Max(LayerDepth, _layerCount + 1);
        SeamlessLevels |= (2UL << _layerCount) - 1;

        var innerClip = AddClip(new CellClip { Rect = groupPixels, Pixels = groupPixels, Solid = groupPixels });
        var outer = (_isLeftOut, _isSeamless, _cut, _paints.Target);
        (_isLeftOut, _isSeamless, _cut) = (false, true, groupPixels);
        _paints.Target &= ~GpuPaintTarget.Dithered;
        _layerCount++;

        var groupFirstClip = -1;
        if (groupHasClips)
        {
            if (!TryAddClips(spaceContent, transform, innerClip, out groupFirstClip))
            {
                AddLimit(RenderLimitKinds.Shapes);
                groupFirstClip = -1;
            }
        }

        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = _shared.Spaces.Pieces[group.FirstPiece + p];
            var (planeIndex, builtMaxLevel) = _spaceRasterizedPlanes[baseOffset + piece.PlaneId];
            if (planeIndex < 0)
            {
                continue;
            }
            var childState = _shared.Spaces.Children[cached.FirstChild + piece.PlaneId];
            var pieceClip = childState.Clip == 0 ? innerClip : groupFirstClip >= 0 ? GetClip(childState.Clip, groupFirstClip, innerClip) : Nothing;
            if (pieceClip == Nothing)
            {
                continue;
            }
            EmitSpacePlanePiece(spaceContent, children, piece, childState, transform, planeIndex, builtMaxLevel, pieceClip, isInSplitGroup: true);
        }

        if (groupFirstClip >= 0)
        {
            _clipIndices.UnsafeSetCount(groupFirstClip);
        }

        _layerCount--;
        (_isLeftOut, _isSeamless, _cut, _paints.Target) = outer;
        _spaceRasterizedPlanes.UnsafeSetCount(baseOffset);

        if (Items.Count == start + 1 && !IsFull)
        {
            RemoveStart(start);
            return;
        }

        var hasPattern = (group.Effects & PictureEffects.HasSlowChanges) != 0 && HasPattern(BlendMode.SourceOver);
        DrawnLayerCount++;
        AddWholePixels(new()
        {
            Kind = CellItemKind.LayerEnd,
            Color = new(0, 0, 0, 1f),
            BlendMode = BlendMode.SourceOver,
            IsOpaque = false,
            HasPattern = hasPattern,
            HasBackdrop = false,
            ChangesNothing = false,
        }, groupPixels, groupPixels, default, outerClip);
    }

    private void EmitSpacePlanePiece(
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in PlanePiece piece,
        in SpaceChildPlan childState,
        in Matrix3x2F64 transform,
        int planeIndex,
        int builtMaxLevel,
        int pieceClip,
        bool isInSplitGroup)
    {
        if (!HasPlace())
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }

        var polyBounds = piece.Bounds;
        var polyPixels = polyBounds.RoundOut();
        if (RectF64.Intersect(polyBounds, Clips[pieceClip].Rect).IsEmpty || !IsVisible(polyPixels, pieceClip))
        {
            return;
        }

        if (TryGetHomography(spaceContent, children, piece, childState, transform, polyBounds, out var homography))
        {
            EmitPlanePolygon(_spacePieceVerts.AsSpan(), polyBounds, polyPixels, homography, new Size32(childState.Plan.PageWidth, childState.Plan.PageHeight), planeIndex, builtMaxLevel, pieceClip, isInSplitGroup);
        }
    }

    // Where the target pixels are in the page of a child. The bounds are the ones of the child, or of the piece of it. The vertices of the piece are in _spacePieceVerts afterwards.
    private bool TryGetHomography(
        in PictureContent spaceContent, ReadOnlySpan<PictureSpaceChild> children, in PlanePiece piece, in SpaceChildPlan childState, in Matrix3x2F64 transform, RectF64 bounds,
        out PlaneHomography homography)
    {
        var srcVerts = _shared.Spaces.Vertices.AsSpan().Slice(piece.VertexStart, piece.VertexCount);
        _spacePieceVerts.Clear();
        for (var i = 0; i < srcVerts.Length; i++)
        {
            _spacePieceVerts.Add(new PointF64(srcVerts[i].X, srcVerts[i].Y));
        }

        if (childState.IsConstantW)
        {
            var scaleX = (double)childState.Plan.ContentWidth / childState.PageBox.Width;
            var scaleY = (double)childState.Plan.ContentHeight / childState.PageBox.Height;
            homography = new PlaneHomography(
                H00: (float)scaleX, H01: 0f, H02: 0f,
                H10: 0f, H11: (float)scaleY, H12: 0f,
                H20: 0f, H21: 0f, H22: 1f,
                OriginX: childState.PageBox.Left, OriginY: childState.PageBox.Top);
            return true;
        }

        ref readonly var plane = ref spaceContent.GetPlane(spaceContent.Commands[children[piece.PlaneId].FirstCommand]);
        var combined = plane.Transform * (Matrix4x4F64)transform;
        PlaneMath.ComputePolygonCentroid(_spacePieceVerts.AsSpan(), out var refX, out var refY);
        return PlaneMath.TryComputeInverseHomography(childState.Plan.PageToLocal, combined, Math.Floor(bounds.Left), Math.Floor(bounds.Top), refX, refY, out homography);
    }
}
