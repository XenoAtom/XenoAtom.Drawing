// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>One child plane state inside a <see cref="PreparedSpace"/>.</summary>
internal struct PreparedSpaceChild
{
    public bool HasPieces;
    public bool IsConstantW;
    public bool IsInSplitGroup;
    public bool WasNeeded;
    public int GroupIndex;
    public Matrix3x2F64 Flat2D;
    public Rect32 PageBox;
    public PlanePagePlan Plan;
    public PlaneTexturePage? Page;
    public RenderResult Result;
    public long ChargedPixels;
    public RectF64 PolyBounds;
    public int Clip;
    public PictureEffects Effects;
}

/// <summary>One connected component inside a <see cref="PreparedSpace"/> (pieces are contiguous in back-to-front order).</summary>
internal readonly record struct PreparedSpaceGroup(
    int FirstPiece,
    int PieceCount,
    bool IsSplitGroup,
    Rect32 ComponentPixels,
    PictureEffects Effects,
    bool IsOmittedByBudget);

/// <summary>A 3D space prepared once per frame by <see cref="VulkanRenderer"/> (pieces, vertices, groups, and rasterized child pages).</summary>
internal readonly record struct PreparedSpace(
    int FirstChild,
    int ChildCount,
    int FirstGroup,
    int GroupCount,
    bool WasSplitLimited,
    RectF64 FullTarget,
    RectF64 Visible,
    long ChargedPixels,
    bool IsSkippedByArea);

internal sealed partial class PreparedPlaneTable
{
    private UnsafeList<PreparedSpace> _spaces = new();
    private UnsafeList<PreparedPlaneEntry> _spaceEntries = new();
    private UnsafeDictionary<PreparedPlaneKey, int> _exactSpaces = new();
    private UnsafeDictionary<PreparedPlaneBucketKey, int> _spacesByBucket = new();

    /// <summary>Flat storage for all child plane states of prepared spaces in this frame.</summary>
    public UnsafeList<PreparedSpaceChild> SpaceChildren = new();

    /// <summary>Flat storage for all connected-component descriptors of prepared spaces in this frame.</summary>
    public UnsafeList<PreparedSpaceGroup> SpaceGroups = new();

    /// <summary>Flat storage for all BSP-ordered polygon pieces of prepared spaces in this frame.</summary>
    public UnsafeList<PlanePiece> SpacePieces = new();

    /// <summary>Flat storage for all piece vertices of prepared spaces in this frame (in root target coordinates).</summary>
    public UnsafeList<PlaneVertex> SpaceVertices = new();

    private void ClearSpaces()
    {
        _spaces.Clear();
        _spaceEntries.Clear();
        _exactSpaces.Clear();
        _spacesByBucket.Clear();
        SpaceChildren.Clear();
        SpaceGroups.Clear();
        SpacePieces.Clear();
        SpaceVertices.Clear();
    }

    public bool TryFindExactSpace(int targetId, PictureLayers? layers, int spaceIndex, in Matrix3x2F64 frameMatrix, out int index, out PreparedSpace prepared)
    {
        if (_exactSpaces.TryGetValue(new PreparedPlaneKey(targetId, layers, spaceIndex, frameMatrix), out index))
        {
            prepared = _spaces[index];
            return true;
        }
        prepared = default;
        return false;
    }

    public void UpdateSpace(int index, in PreparedSpace prepared) => _spaces[index] = prepared;

    public void AddSpace(int targetId, PictureLayers? layers, int spaceIndex, in Matrix3x2F64 frameMatrix, in PreparedSpace prepared)
    {
        var exactKey = new PreparedPlaneKey(targetId, layers, spaceIndex, frameMatrix);
        if (_exactSpaces.TryGetValue(exactKey, out var existingIndex))
        {
            _spaces[existingIndex] = prepared;
            return;
        }

        var index = _spaces.Count;
        _spaces.Add(prepared);
        var bucketKey = new PreparedPlaneBucketKey(targetId, layers, spaceIndex, ToCell(frameMatrix.M31), ToCell(frameMatrix.M32));
        var next = _spacesByBucket.TryGetValue(bucketKey, out var head) ? head : -1;
        _spaceEntries.Add(new PreparedPlaneEntry(frameMatrix, next));
        _spacesByBucket[bucketKey] = index;
        _exactSpaces[exactKey] = index;
    }

    public bool TryFindSpace(int targetId, PictureLayers? layers, int spaceIndex, in Matrix3x2F64 frameMatrix, out PreparedSpace prepared)
    {
        if (_exactSpaces.TryGetValue(new PreparedPlaneKey(targetId, layers, spaceIndex, frameMatrix), out var exactIndex))
        {
            prepared = _spaces[exactIndex];
            return true;
        }

        var minCellX = ToCell(frameMatrix.M31 - MaxMoveTolerance);
        var maxCellX = ToCell(frameMatrix.M31 + MaxMoveTolerance);
        var minCellY = ToCell(frameMatrix.M32 - MaxMoveTolerance);
        var maxCellY = ToCell(frameMatrix.M32 + MaxMoveTolerance);
        var bestIndex = -1;
        var bestDistance = double.PositiveInfinity;

        for (var cy = minCellY; cy <= maxCellY; cy++)
        {
            for (var cx = minCellX; cx <= maxCellX; cx++)
            {
                if (!_spacesByBucket.TryGetValue(new PreparedPlaneBucketKey(targetId, layers, spaceIndex, cx, cy), out var index))
                {
                    continue;
                }
                while (index >= 0)
                {
                    ref readonly var entry = ref _spaceEntries.UnsafeGetRefAt(index);
                    if (NearLinear(entry.Matrix.M11, frameMatrix.M11) && NearLinear(entry.Matrix.M12, frameMatrix.M12)
                        && NearLinear(entry.Matrix.M21, frameMatrix.M21) && NearLinear(entry.Matrix.M22, frameMatrix.M22))
                    {
                        var dx = Math.Abs(entry.Matrix.M31 - frameMatrix.M31);
                        var dy = Math.Abs(entry.Matrix.M32 - frameMatrix.M32);
                        if (dx <= MaxMoveTolerance && dy <= MaxMoveTolerance)
                        {
                            var dist = dx + dy;
                            if (dist < bestDistance)
                            {
                                bestDistance = dist;
                                bestIndex = index;
                            }
                        }
                    }
                    index = entry.Next;
                }
            }
        }

        if (bestIndex >= 0)
        {
            prepared = _spaces[bestIndex];
            return true;
        }

        prepared = default;
        return false;
    }
}

// 3D spaces with depth sorting and cuts. PlaneSpace.Build ran once during VulkanRenderer.PreparePlanes; FrameBuilder consumes
// the cached groups/pieces/vertices, drawing unsplit components identically to Step (1) and wrapping split components in a
// seamless plane LayerPage with exact canonical edges.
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
        var lookupMatrix = _hasPlaneToTarget ? passMatrix * _planeToTarget : passMatrix;

        if (!PreparedPlanes.TryFindSpace(PlaneTargetId, content.Layers, command.Shape, lookupMatrix, out var prepared))
        {
            if (PreparedPlanes.OmittedBy == RenderLimitKinds.None)
            {
                var checkBounds = content.GetSpaceBoundsInPixels(space, transform);
                if (!IsOutside(checkBounds, clip))
                {
                    PreparedPlanes.MissedPlanes++;
                    Debug.Fail("Prepared space lookup failed for a visible space.");
                }
            }
            return;
        }

        if (prepared.WasSplitLimited)
        {
            _reducedBy |= RenderLimitKinds.Planes;
        }

        // Propagate limits reported while rasterizing this space's child pages.
        for (var i = 0; i < prepared.ChildCount; i++)
        {
            ref readonly var childResult = ref PreparedPlanes.SpaceChildren.UnsafeGetRefAt(prepared.FirstChild + i).Result;
            AddLimit(childResult.OmittedBy);
            _reducedBy |= childResult.ReducedBy;
        }

        if (prepared.GroupCount == 0)
        {
            return;
        }

        var hasInvPlaneToTarget = false;
        var invPlaneToTarget = Matrix3x2F64.Identity;
        if (_hasPlaneToTarget && !_planeToTarget.TryInvert(out invPlaneToTarget))
        {
            return;
        }
        hasInvPlaneToTarget = _hasPlaneToTarget;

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

        for (var g = 0; g < prepared.GroupCount; g++)
        {
            var group = PreparedPlanes.SpaceGroups[prepared.FirstGroup + g];
            if (!group.IsSplitGroup)
            {
                AddUnsplitSpaceGroup(content, space, spaceContent, children, prepared, group, transform, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, firstSpaceClip, clip);
            }
            else
            {
                AddSplitSpaceGroup(spaceContent, children, prepared, group, transform, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, clip);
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
        in PreparedSpace prepared,
        in PreparedSpaceGroup group,
        in Matrix3x2F64 transform,
        in Matrix3x2F64 passMatrix,
        bool hasInvPlaneToTarget,
        in Matrix3x2F64 invPlaneToTarget,
        int firstSpaceClip,
        int outerClip)
    {
        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = PreparedPlanes!.SpacePieces[group.FirstPiece + p];
            var childState = PreparedPlanes.SpaceChildren[prepared.FirstChild + piece.PlaneId];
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
                        AddSpaceRunCommands(runContent, transform, firstSpaceClip, outerClip);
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
                if (childState.Page is null)
                {
                    continue;
                }
                var pieceClip = GetClip(childState.Clip, firstSpaceClip, outerClip);
                if (_clips[pieceClip].Drawn.IsEmpty)
                {
                    continue;
                }
                EmitSpacePlanePiece(spaceContent, children, piece, childState, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, pieceClip, isInPlaneSeamless: false);
            }
        }
    }

    // Draws the commands of an unsplit implicit flat run directly using the space's already-loaded clip table.
    private void AddSpaceRunCommands(in PictureContent runContent, in Matrix3x2F64 matrix, int firstSpaceClip, int outerClip)
    {
        var checksImages = runContent.HasLiveImages || _images.HasFailedImages;
        var isPartial = _area.Count - _firstOfArea > 1 || _area[_firstOfArea] != new Rect32(Point32.Zero, _view);
        foreach (ref readonly var cmd in runContent.Commands)
        {
            if (_commandsLeft == 0)
            {
                AddLimit(RenderLimitKinds.Shapes);
                break;
            }
            _commandsLeft--;
            var clip = GetClip(cmd.Clip, firstSpaceClip, outerClip);
            if (_clips[clip].Drawn.IsEmpty)
            {
                continue;
            }
            if (isPartial && !TouchesArea(runContent, cmd, matrix, clip))
            {
                continue;
            }
            if (!TryReserveInnerDraw(clip))
            {
                AddLimit(RenderLimitKinds.Shapes);
                break;
            }
            if (Shapes.Count >= _maxShapes || Math.Max(Instances.Count, Solids.Count) > _maxInstances - MaxInstancesPerFormula)
            {
                AddLimit(RenderLimitKinds.Shapes);
                break;
            }
            if (checksImages && cmd.HasSource && TryAddSlot(runContent, cmd, matrix, clip))
            {
                continue;
            }

            var transform = cmd.Transform == 0 ? matrix : runContent.GetTransform(cmd.Transform) * matrix;
            if (cmd.Kind < PictureCommandKind.Path)
            {
                AddShape(runContent, cmd, transform, clip);
            }
            else if (cmd.Kind == PictureCommandKind.Path)
            {
                AddPath(runContent, cmd, transform, clip);
            }
            else
            {
                AddObject(runContent, cmd, transform, clip);
            }
        }
    }

    private void AddSplitSpaceGroup(
        in PictureContent spaceContent,
        ReadOnlySpan<PictureSpaceChild> children,
        in PreparedSpace prepared,
        in PreparedSpaceGroup group,
        in Matrix3x2F64 transform,
        in Matrix3x2F64 passMatrix,
        bool hasInvPlaneToTarget,
        in Matrix3x2F64 invPlaneToTarget,
        int outerClip)
    {
        if (group.IsOmittedByBudget)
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

        // Load space clips shifted into the group's LayerPage only if at least one piece in this group uses a clip.
        var groupHasClips = false;
        for (var p = 0; p < group.PieceCount; p++)
        {
            var piece = PreparedPlanes!.SpacePieces[group.FirstPiece + p];
            if (PreparedPlanes.SpaceChildren[prepared.FirstChild + piece.PlaneId].Clip != 0)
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
            var piece = PreparedPlanes!.SpacePieces[group.FirstPiece + p];
            var childState = PreparedPlanes.SpaceChildren[prepared.FirstChild + piece.PlaneId];
            if (childState.Page is null)
            {
                continue;
            }
            var pieceClip = childState.Clip == 0 ? clipOfGroup : groupFirstClip >= 0 ? GetClip(childState.Clip, groupFirstClip, clipOfGroup) : -1;
            if (pieceClip < 0 || _clips[pieceClip].Drawn.IsEmpty)
            {
                continue;
            }
            EmitSpacePlanePiece(spaceContent, children, piece, childState, passMatrix, hasInvPlaneToTarget, invPlaneToTarget, pieceClip, isInPlaneSeamless: true);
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
        in PreparedSpaceChild childState,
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

        var srcVerts = PreparedPlanes!.SpaceVertices.AsSpan().Slice(piece.VertexStart, piece.VertexCount);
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
        int maxLevel;
        Size32 pageSize;
        if (childState.IsConstantW)
        {
            homography = CreateConstantWHomography(childState.PageBox, childState.Plan, hasInvPlaneToTarget);
            maxLevel = childState.Plan.MaxLevel;
            pageSize = new Size32(childState.Plan.PageWidth, childState.Plan.PageHeight);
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
            maxLevel = childState.Plan.MaxLevel;
            pageSize = new Size32(childState.Plan.PageWidth, childState.Plan.PageHeight);
        }

        // Outside of a plane seamless pass, interrupt any enclosing normal seamless layer.
        if (!isInPlaneSeamless && _isSeamless && !Layers.TryInterrupt(Layers.Level, Draws.Count))
        {
            AddLimit(RenderLimitKinds.Blending);
            return;
        }

        var paintIndex = Paints.Add(GpuPlanePaint.Create(homography, maxLevel, pageSize, Paints.Target));
        if (Paints.IsFull)
        {
            _commandsLeft = 0;
        }

        var firstDraw = Draws.Count;
        var path = PlaneMath.AddPolygonPath(ref _planePaths, _spacePieceVerts.AsSpan(), polyBounds);
        var placement = new TilePlacement(polyBounds, null, Matrix3x2F64.Identity, _clips[pieceClip].Pixels);
        if (placement.Visible.IsEmpty)
        {
            if (!isInPlaneSeamless && _isSeamless)
            {
                Layers.ContinueSeamless(Draws.Count);
            }
            return;
        }

        var tilesIndex = _cache.GetTilesOfCopy(path, FillRule.NonZero, null, placement);
        ref readonly var cached = ref _cache[tilesIndex];
        var isReady = cached.Job < 0;
        var place = new Size32(placement.X, placement.Y);
        var draw = AddDraw(new(paintIndex, _way.Width, _way.Height, -1f), isReady ? cached.Origin + place : default, pieceClip);
        Images.Add(draw, childState.Page!, paintIndex, 1);

        var waiting = new WaitingTiles { Index = tilesIndex, Place = place, IsOpaque = false, Clip = pieceClip, Draw = draw, InstanceCount = Instances.Count };
        if (isReady)
        {
            AddTiles(waiting);
        }
        else
        {
            _waiting.Add(waiting);
        }

        // Always record BlendWay.Plane: in a seamless plane pass this is unused when lists fit, and automatically
        // drives back-to-front ordinary-edge rendering if seamless lists overflow maxBufferSize (RenderLimitKinds.SeamlessLayers).
        Layers.AddUse(new BlendUse
        {
            Mode = BlendMode.SourceOver,
            Way = BlendWay.Plane,
            FirstDraw = firstDraw,
            EndDraw = Draws.Count,
            Pixels = Rect32.Intersect(polyPixels, _cut),
            Group = Layers.AddGroup(),
        });

        if (!isInPlaneSeamless && _isSeamless)
        {
            Layers.ContinueSeamless(Draws.Count);
        }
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

        // Map pass coords (x, y) -> root coords via _planeToTarget -> page coords (x_root - pageBox.Left) * scaleX.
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
