// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

internal readonly struct SpacePlanKey(PictureLayers? ownerLayers, int spaceIndex, in Matrix3x2F64 matrix, RectF64 fullTarget, bool isPlaneMirrored) : IEquatable<SpacePlanKey>
{
    public readonly PictureLayers? OwnerLayers = ownerLayers;
    public readonly int SpaceIndex = spaceIndex;
    public readonly Matrix3x2F64 Matrix = matrix;
    public readonly RectF64 FullTarget = fullTarget;
    public readonly bool IsPlaneMirrored = isPlaneMirrored;

    public bool Equals(SpacePlanKey other)
        => ReferenceEquals(OwnerLayers, other.OwnerLayers)
        && SpaceIndex == other.SpaceIndex
        && Matrix == other.Matrix
        && FullTarget == other.FullTarget
        && IsPlaneMirrored == other.IsPlaneMirrored;

    public override bool Equals(object? obj) => obj is SpacePlanKey other && Equals(other);

    public override int GetHashCode()
        => HashCode.Combine(RuntimeHelpers.GetHashCode(OwnerLayers), SpaceIndex, Matrix, FullTarget, IsPlaneMirrored);
}

/// <summary>Per-child geometry and page plan produced by <see cref="SpacePlans"/> for both CPU and GPU renderers.</summary>
internal struct SpaceChildPlan
{
    public bool HasPieces;
    public bool IsConstantW;
    public bool IsInSplitGroup;
    public int GroupIndex;
    public Matrix3x2F64 Flat2D;
    public Rect32 PageBox;
    public PlanePagePlan Plan;
    public RectF64 PolyBounds;
    public int Clip;
    public PictureEffects Effects;
}

/// <summary>One connected component of a <see cref="SpacePlan"/> (pieces are contiguous in back-to-front order).</summary>
internal readonly record struct SpaceGroupPlan(
    int FirstPiece,
    int PieceCount,
    bool IsSplitGroup,
    Rect32 ComponentPixels,
    PictureEffects Effects);

/// <summary>Result of planning a 3D <see cref="PictureSpace"/> once per frame for CPU or GPU rendering.</summary>
internal readonly record struct SpacePlan(
    int FirstChild,
    int ChildCount,
    int FirstGroup,
    int GroupCount,
    bool WasSplitLimited);

/// <summary>
/// Shared per-frame storage and builder for <see cref="PlaneSpace"/> plans used by both <see cref="BitmapRenderer"/>
/// (with per-frame caching across bands/restarts via <see cref="GetOrAdd"/>) and the Vulkan renderer (via <see cref="Add"/>).
/// </summary>
internal sealed class SpacePlans
{
    private readonly PlaneSpace _planeSpace = new();
    private UnsafeDictionary<SpacePlanKey, SpacePlan> _cache = new();

    /// <summary>Flat storage for all child plans across all spaces built in this frame.</summary>
    public UnsafeList<SpaceChildPlan> Children = new();

    /// <summary>Flat storage for all connected-component descriptors across all spaces built in this frame.</summary>
    public UnsafeList<SpaceGroupPlan> Groups = new();

    /// <summary>Flat storage for all BSP-ordered polygon pieces across all spaces built in this frame.</summary>
    public UnsafeList<PlanePiece> Pieces = new();

    /// <summary>Flat storage for all piece vertices across all spaces built in this frame (in target pixel coordinates).</summary>
    public UnsafeList<PlaneVertex> Vertices = new();

    /// <summary>Clears all cached plans and flat buffers for the next frame while retaining list capacity.</summary>
    public void Clear()
    {
        _cache.Clear();
        Children.Clear();
        Groups.Clear();
        Pieces.Clear();
        Vertices.Clear();
    }

    /// <summary>Returns a cached <see cref="SpacePlan"/> for this space and transform, or builds and caches it.</summary>
    public SpacePlan GetOrAdd(
        in PictureContent content,
        in PictureCommand command,
        in Matrix3x2F64 transform,
        RectF64 fullTarget,
        int maxSide,
        bool isPlaneMirrored)
    {
        var key = new SpacePlanKey(content.Layers, command.Shape, transform, fullTarget, isPlaneMirrored);
        if (_cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        cached = Add(content, command, transform, fullTarget, maxSide, isPlaneMirrored);
        _cache[key] = cached;
        return cached;
    }

    /// <summary>Builds a <see cref="SpacePlan"/> for one <see cref="PictureSpace"/> against <paramref name="fullTarget"/>.</summary>
    public SpacePlan Add(
        in PictureContent content,
        in PictureCommand command,
        in Matrix3x2F64 transform,
        RectF64 fullTarget,
        int maxSide,
        bool isPlaneMirrored = false)
    {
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
                var childTransform = childCmd.Transform == 0 ? transform : spaceContent.GetTransform(childCmd.Transform) * transform;
                var combined = plane.Transform * (Matrix4x4F64)childTransform;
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
                    // Align origin to a multiple of 16 (even negative) so constant-w pages share the exact 16x16 tile grid of the target.
                    var pageBox = new Rect32(polyBox.Left & -16, polyBox.Top & -16, polyBox.Right, polyBox.Bottom);
                    var spaceMatrix = (Matrix4x4F64)invFlat2D * combined;
                    _planeSpace.Add(i, (RectF64)polyBox, spaceMatrix, isBackHidden: false);
                    Children[firstChild + i] = new SpaceChildPlan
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
                        maxSide, PlaneMath.MaxPagePixels, targetVerts, out _, out var pagePlan))
                    {
                        continue;
                    }
                    if (plane.Options.IsBackHidden && (pagePlan.IsBackFacing ^ isPlaneMirrored))
                    {
                        continue;
                    }
                    _planeSpace.Add(i, pagePlan.ContentBounds, combined, isBackHidden: false);
                    Children[firstChild + i] = new SpaceChildPlan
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
                var pageBox = new Rect32(polyBox.Left & -16, polyBox.Top & -16, polyBox.Right, polyBox.Bottom);
                _planeSpace.Add(i, (RectF64)polyBox, Matrix4x4F64.Identity, isBackHidden: false);
                Children[firstChild + i] = new SpaceChildPlan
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
        var localGroupIndex = 0;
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
                childState.GroupIndex = localGroupIndex;
                childState.PolyBounds = childState.PolyBounds.IsEmpty ? piece.Bounds : RectF64.Union(childState.PolyBounds, piece.Bounds);
                groupBounds = groupBounds.IsEmpty ? piece.Bounds : RectF64.Union(groupBounds, piece.Bounds);
                groupEffects |= childState.Effects;
            }

            var componentPixels = Rect32.Intersect(groupBounds.RoundOut(), fullTargetPixels);
            Groups.Add(new SpaceGroupPlan(
                groupPieceStart,
                Pieces.Count - groupPieceStart,
                isSplitGroup,
                componentPixels,
                groupEffects));
            localGroupIndex++;
        }

        // Precompute constant-w 1:1 page plans for split-group children so renderers never mutate cached child plans.
        for (var i = 0; i < children.Length; i++)
        {
            ref var childState = ref Children.UnsafeGetRefAt(firstChild + i);
            if (childState.HasPieces && childState.IsConstantW && childState.IsInSplitGroup)
            {
                childState.Plan = PlaneMath.CreateConstantWPagePlan(childState.PageBox, childState.Flat2D, maxSide, PlaneMath.MaxPagePixels);
            }
        }

        return new SpacePlan(firstChild, children.Length, firstGroup, Groups.Count - firstGroup, wasSplitLimited);
    }
}
