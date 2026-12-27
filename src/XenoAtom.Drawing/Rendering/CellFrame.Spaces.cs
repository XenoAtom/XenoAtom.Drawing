// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

internal readonly struct CellSpaceKey(PictureLayers? ownerLayers, int spaceIndex, in Matrix3x2F64 matrix, RectF64 fullTarget, bool isPlaneMirrored) : IEquatable<CellSpaceKey>
{
    public readonly PictureLayers? OwnerLayers = ownerLayers;
    public readonly int SpaceIndex = spaceIndex;
    public readonly Matrix3x2F64 Matrix = matrix;
    public readonly RectF64 FullTarget = fullTarget;
    public readonly bool IsPlaneMirrored = isPlaneMirrored;

    public bool Equals(CellSpaceKey other)
        => ReferenceEquals(OwnerLayers, other.OwnerLayers)
        && SpaceIndex == other.SpaceIndex
        && Matrix == other.Matrix
        && FullTarget == other.FullTarget
        && IsPlaneMirrored == other.IsPlaneMirrored;

    public override bool Equals(object? obj) => obj is CellSpaceKey other && Equals(other);

    public override int GetHashCode()
        => HashCode.Combine(RuntimeHelpers.GetHashCode(OwnerLayers), SpaceIndex, Matrix, FullTarget, IsPlaneMirrored);
}

internal struct CachedSpaceChild
{
    public bool HasPieces;
    public bool IsConstantW;
    public bool IsInSplitGroup;
    public Matrix3x2F64 Flat2D;
    public Rect32 PageBox;
    public PlanePagePlan Plan;
    public RectF64 PolyBounds;
    public int Clip;
    public PictureEffects Effects;
}

internal readonly record struct CachedSpaceGroup(
    int FirstPiece,
    int PieceCount,
    bool IsSplitGroup,
    Rect32 ComponentPixels,
    PictureEffects Effects);

internal readonly record struct CachedSpace(
    int FirstChild,
    int ChildCount,
    int FirstGroup,
    int GroupCount,
    bool WasSplitLimited);

/// <summary>
/// Per-frame cache of <see cref="PlaneSpace.Build"/> results shared across multi-band divisions and glyph restarts in
/// <see cref="BitmapRenderer"/> so each space is built at most once per frame with zero steady-state allocations.
/// </summary>
internal sealed class CellSpaceCache
{
    private readonly PlaneSpace _planeSpace = new();
    private UnsafeDictionary<CellSpaceKey, CachedSpace> _spaces = new();

    public UnsafeList<CachedSpaceChild> Children = new();
    public UnsafeList<CachedSpaceGroup> Groups = new();
    public UnsafeList<PlanePiece> Pieces = new();
    public UnsafeList<PlaneVertex> Vertices = new();

    public void Clear()
    {
        _spaces.Clear();
        Children.Clear();
        Groups.Clear();
        Pieces.Clear();
        Vertices.Clear();
    }

    public CachedSpace GetOrBuild(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, RectF64 fullTarget, bool isPlaneMirrored)
    {
        var key = new CellSpaceKey(content.Layers, command.Shape, transform, fullTarget, isPlaneMirrored);
        if (_spaces.TryGetValue(key, out var cached))
        {
            return cached;
        }

        ref readonly var space = ref content.GetSpace(command);
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var spaceContent = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);

        var firstChild = Children.Count;
        Children.UnsafeSetCount(firstChild + children.Length);
        Children.AsSpan().Slice(firstChild, children.Length).Clear();

        var fullTargetInflated = fullTarget.RoundOut().Inflate(1);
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
                    if (plane.Options.IsBackHidden && (isBackFacing ^ isPlaneMirrored))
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
                    var polyBox = Rect32.Intersect(rawBox.Inflate(1), fullTargetInflated);
                    if (polyBox.IsEmpty)
                    {
                        continue;
                    }
                    var pageBox = new Rect32(Math.Max(fullTargetInflated.Left, polyBox.Left & -16), Math.Max(fullTargetInflated.Top, polyBox.Top & -16), polyBox.Right, polyBox.Bottom);
                    var spaceMatrix = (Matrix4x4F64)invFlat2D * combined;
                    _planeSpace.Add(i, (RectF64)polyBox, spaceMatrix, isBackHidden: false);
                    Children[firstChild + i] = new CachedSpaceChild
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
                    var planOptions = isPlaneMirrored && plane.Options.IsBackHidden
                        ? plane.Options with { IsBackHidden = false }
                        : plane.Options;
                    if (!PlaneMath.TryPlanPage(
                        planeLayer.Bounds, planeLayer.ClipReach, combined, planOptions, fullTarget,
                        PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, targetVerts, out _, out var pagePlan))
                    {
                        continue;
                    }
                    if (plane.Options.IsBackHidden && (pagePlan.IsBackFacing ^ isPlaneMirrored))
                    {
                        continue;
                    }
                    _planeSpace.Add(i, pagePlan.ContentBounds, combined, isBackHidden: false);
                    Children[firstChild + i] = new CachedSpaceChild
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
                var polyBox = Rect32.Intersect(rawBox.Inflate(1), fullTargetInflated);
                if (polyBox.IsEmpty)
                {
                    continue;
                }
                var pageBox = new Rect32(Math.Max(fullTargetInflated.Left, polyBox.Left & -16), Math.Max(fullTargetInflated.Top, polyBox.Top & -16), polyBox.Right, polyBox.Bottom);
                _planeSpace.Add(i, (RectF64)polyBox, Matrix4x4F64.Identity, isBackHidden: false);
                Children[firstChild + i] = new CachedSpaceChild
                {
                    IsConstantW = true,
                    Flat2D = transform,
                    PageBox = pageBox,
                    Clip = 0,
                    Effects = child.Effects,
                };
            }
        }

        _planeSpace.Build(fullTarget);
        var wasSplitLimited = _planeSpace.WasSplitLimited;
        var builtPieces = _planeSpace.Pieces;
        var builtVerts = _planeSpace.Vertices;

        var vertexOffset = Vertices.Count;
        if (!builtVerts.IsEmpty)
        {
            Vertices.UnsafeSetCount(vertexOffset + builtVerts.Length);
            builtVerts.CopyTo(Vertices.AsSpan()[vertexOffset..]);
        }

        var firstGroup = Groups.Count;
        var fullTargetPixels = fullTarget.RoundOut();

        var p = 0;
        while (p < builtPieces.Length)
        {
            var groupId = builtPieces[p].GroupId;
            var isSplitGroup = builtPieces[p].IsSplitGroup;
            var groupPieceStart = Pieces.Count;
            var groupBounds = default(RectF64);
            var groupEffects = PictureEffects.None;

            while (p < builtPieces.Length && builtPieces[p].GroupId == groupId)
            {
                var piece = builtPieces[p++];
                Pieces.Add(piece with { VertexStart = piece.VertexStart + vertexOffset });

                ref var childState = ref Children.UnsafeGetRefAt(firstChild + piece.PlaneId);
                childState.HasPieces = true;
                childState.IsInSplitGroup |= isSplitGroup;
                childState.PolyBounds = childState.PolyBounds.IsEmpty ? piece.Bounds : RectF64.Union(childState.PolyBounds, piece.Bounds);
                groupBounds = groupBounds.IsEmpty ? piece.Bounds : RectF64.Union(groupBounds, piece.Bounds);
                groupEffects |= childState.Effects;
            }

            var componentPixels = Rect32.Intersect(groupBounds.RoundOut(), fullTargetPixels);
            Groups.Add(new CachedSpaceGroup(
                groupPieceStart,
                Pieces.Count - groupPieceStart,
                isSplitGroup,
                componentPixels,
                groupEffects));
        }

        // Precompute constant-w 1:1 plans for split-group children so rendering never mutates cache entries.
        for (var i = 0; i < children.Length; i++)
        {
            ref var childState = ref Children.UnsafeGetRefAt(firstChild + i);
            if (childState.HasPieces && childState.IsConstantW && childState.IsInSplitGroup)
            {
                childState.Plan = PlaneMath.CreateConstantWPagePlan(childState.PageBox, childState.Flat2D, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels);
            }
        }

        cached = new CachedSpace(firstChild, children.Length, firstGroup, Groups.Count - firstGroup, wasSplitLimited);
        _spaces[key] = cached;
        return cached;
    }
}

// 3D spaces with depth sorting and cuts on CPU. Reuses CellSpaceCache on CellShared (one PlaneSpace.Build per frame)
// and wraps split components in a seamless CellLayer whose pieces disable edge widening (HasNoWidening = true).
internal sealed partial class CellFrame
{
    private UnsafeList<PointF64> _spacePieceVerts = new(16);
    private UnsafeList<(int PlaneIndex, int BuiltMaxLevel)> _spaceRasterizedPlanes = new();
    private int _spaceDepth;

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddSpace(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (!HasPlace())
        {
            AddLimitOf(content, command, transform, clip);
            return;
        }
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack() || _layerCount + _spaceDepth >= _options.MaxLayers)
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

        var fullTarget = _options.PlaneTarget.IsEmpty ? (RectF64)_options.Visible : _options.PlaneTarget;
        var cached = _shared.Spaces.GetOrBuild(content, command, transform, fullTarget, _options.IsPlaneMirrored);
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
        in CachedSpace cached,
        in CachedSpaceGroup group,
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
                            AddSpaceRunCommands(runContent, transform, firstSpaceClip, outerClip);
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
                var needsDraw = !_isLeftOut && IsVisible(polyPixels, pieceClip);
                if (!TryRasterizePlanePage(planeContent, childState.Plan, needsDraw, isClipped: false, out var planeIndex, out var builtMaxLevel))
                {
                    continue;
                }
                EmitSpacePlanePiece(spaceContent, children, piece, childState, transform, planeIndex, builtMaxLevel, pieceClip, isInSplitGroup: false);
            }
        }
    }

    private void AddSpaceRunCommands(in PictureContent runContent, in Matrix3x2F64 matrix, int firstSpaceClip, int outerClip)
    {
        var canHaveSlots = runContent.HasLiveImages;
        foreach (ref readonly var command in runContent.Commands)
        {
            if (_commandsLeft == 0)
            {
                AddLimit(RenderLimitKinds.Shapes);
                break;
            }
            _commandsLeft--;
            var clip = GetClip(command.Clip, firstSpaceClip, outerClip);
            if (clip == Nothing)
            {
                continue;
            }
            if (canHaveSlots && command.HasSource && TryAddSlot(runContent, command, matrix, clip))
            {
                continue;
            }
            var transform = command.Transform == 0 ? matrix : runContent.GetTransform(command.Transform) * matrix;
            if (command.Kind <= PictureCommandKind.PathCopy || command.IsImage)
            {
                if ((command is { Kind: PictureCommandKind.Rect, Stroke: 0 } || command.IsImage) && transform.IsAxisAligned)
                {
                    AddRect(transform.TransformBounds(runContent.GetRect(command.Shape)), runContent, command, transform, clip);
                }
                else if (!IsFull)
                {
                    AddShapeOrPath(runContent, command, transform, clip);
                }
                else
                {
                    AddLimitOf(runContent, command, matrix, clip);
                }
            }
            else if (command.Kind == PictureCommandKind.Picture)
            {
                var picture = (Picture)runContent.Objects[command.Shape];
                if ((picture.Effects & PictureEffects.ReachesOut) != 0 || !RectF64.Intersect(picture.GetBoundsInPixels(transform), Clips[clip].Rect).IsEmpty)
                {
                    Add(picture.Content, transform, clip);
                }
            }
            else if (command.HasGlyphs)
            {
                AddGlyphs(runContent, command, transform, clip);
            }
            else if (command.Kind == PictureCommandKind.Layer)
            {
                AddLayer(runContent, command, transform, clip);
            }
            else if (command.Kind == PictureCommandKind.Plane)
            {
                AddPlane(runContent, command, transform, clip);
            }
            else if (command.Kind == PictureCommandKind.Space)
            {
                AddSpace(runContent, command, transform, clip);
            }
            else if (command.Kind == PictureCommandKind.Backdrop)
            {
                AddBackdrop(runContent, command, transform, clip);
            }
            else if (command.Kind == PictureCommandKind.BackdropOfLayer)
            {
                AddBackdropOfLayer(runContent, command, transform, clip);
            }
            else
            {
                AddShadow(runContent, command, transform, clip);
            }
        }
    }

    private void AddSplitSpaceGroup(
        in PictureContent content,
        in PictureSpace space,
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in CachedSpace cached,
        in CachedSpaceGroup group,
        in Matrix3x2F64 transform,
        int outerClip)
    {
        // Budget counts the whole component on the full target, never Area.
        if (!TryTakePixels(group.ComponentPixels))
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

            var childNeedsDraw = !_isLeftOut && groupInView && IsVisible(childState.PolyBounds.RoundOut(), outerClip);
            if (TryRasterizePlanePage(childContent, childState.Plan, childNeedsDraw, isClipped: childState.IsConstantW && _options.IsClipped, out var planeIndex, out var builtMaxLevel))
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
            Items.UnsafeSetCount(start);
            return;
        }

        var hasPattern = (group.Effects & PictureEffects.HasSlowChanges) != 0 && HasPattern(BlendMode.SourceOver);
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
        in CachedSpaceChild childState,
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

        var srcVerts = _shared.Spaces.Vertices.AsSpan().Slice(piece.VertexStart, piece.VertexCount);
        _spacePieceVerts.Clear();
        for (var i = 0; i < srcVerts.Length; i++)
        {
            _spacePieceVerts.Add(new PointF64(srcVerts[i].X, srcVerts[i].Y));
        }

        var polyBounds = piece.Bounds;
        var polyPixels = polyBounds.RoundOut();
        if (RectF64.Intersect(polyBounds, Clips[pieceClip].Rect).IsEmpty)
        {
            return;
        }
        if (!IsVisible(polyPixels, pieceClip))
        {
            return;
        }

        PlaneHomography homography;
        if (childState.IsConstantW)
        {
            var scaleX = (double)childState.Plan.ContentWidth / childState.PageBox.Width;
            var scaleY = (double)childState.Plan.ContentHeight / childState.PageBox.Height;
            homography = new PlaneHomography(
                H00: (float)scaleX, H01: 0f, H02: 0f,
                H10: 0f, H11: (float)scaleY, H12: 0f,
                H20: 0f, H21: 0f, H22: 1f,
                OriginX: childState.PageBox.Left, OriginY: childState.PageBox.Top);
        }
        else
        {
            ref readonly var childDesc = ref children[piece.PlaneId];
            ref readonly var childCmd = ref spaceContent.Commands[childDesc.FirstCommand];
            ref readonly var plane = ref spaceContent.GetPlane(childCmd);
            var combined = plane.Transform * (Matrix4x4F64)transform;
            var originX = Math.Floor(polyBounds.Left);
            var originY = Math.Floor(polyBounds.Top);
            PlaneMath.ComputePolygonCentroid(_spacePieceVerts.AsSpan(), out var refX, out var refY);
            if (!PlaneMath.TryComputeInverseHomography(childState.Plan.PageToLocal, combined, originX, originY, refX, refY, out homography))
            {
                return;
            }
        }

        var pageRect = new Rect32(0, 0, childState.Plan.PageWidth, childState.Plan.PageHeight);
        var paintIndex = _paints.Add(GpuPlanePaint.Create(homography, builtMaxLevel, pageRect.Size, _paints.Target, (uint)planeIndex));
        var path = PlaneMath.AddPolygonPath(ref _planePaths, _spacePieceVerts.AsSpan(), polyBounds);
        var tileResult = _batch.Add(path, FillRule.NonZero, null, Matrix3x2F64.Identity, GetView(pieceClip));
        AddItem(new CellItem
        {
            Color = new(0, 0, 0, 1),
            Paint = paintIndex + 1,
            FillRule = FillRule.NonZero,
            IsOpaque = false,
            HasBackdrop = !isInSplitGroup && _isSeamless,
            HasNoWidening = isInSplitGroup,
        }, CellItemKind.Tiles, tileResult, polyPixels, pieceClip);
    }
}
