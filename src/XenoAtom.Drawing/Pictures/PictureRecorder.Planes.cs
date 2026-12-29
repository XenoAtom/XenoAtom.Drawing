// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// Planes with perspective and 3D spaces. Each plane records its content in its own 2D local space and stores a 4×4 matrix from plane
// coordinates to picture coordinates. A space stores its children's commands in one layer and records PictureSpaceChild ranges (never copying
// commands for implicit flat runs).
public sealed partial class PictureRecorder
{
    private UnsafeList<OpenPlane> _openPlanes = new();
    private UnsafeList<OpenSpace> _openSpaces = new();
    private UnsafeList<PictureSpaceChild> _openSpaceChildren = new();
    private UnsafeList<PictureClip> _openSpaceRunClips = new();
    private UnsafeList<int> _spaceClipIds = new();
    private UnsafeDictionary<int, int> _spaceClipMap = new();

    /// <summary>Starts a 3D space: its child planes are sorted by depth and cut where they cross each other.</summary>
    /// <remarks>
    /// <para>
    /// Only <see cref="Plane(in Matrix4x4F64)"/> calls recorded directly inside this space (including inside its clips) are planes of the space.
    /// Everything else — shapes, text, images, <see cref="Layer(in LayerOptions)"/>, <see cref="Draw(Picture)"/>,
    /// <see cref="Draw(PictureRecorder)"/>, and a nested <see cref="Space()"/> —
    /// is flattened into an implicit flat plane at <c>z = 0</c>.
    /// </para>
    /// <para>
    /// Text inside a space always uses grayscale antialiasing (even when no planes cross) so it does not change appearance while cards turn.
    /// Blend modes and backdrops inside each plane are isolated to that plane.
    /// </para>
    /// </remarks>
    /// <returns>What ends the space when it is disposed.</returns>
    public RecordingScope Space() => Space(Matrix3x2F64.Identity);

    /// <summary>Starts a 3D space with a space of its own: its child planes are sorted by depth, cut where they cross, and moved by a matrix.</summary>
    /// <inheritdoc cref="Space()" path="/remarks" />
    /// <param name="transform">The matrix from the space to the one of the picture. With one that is not finite, nothing of the space is drawn.</param>
    /// <returns>What ends the space when it is disposed.</returns>
    public RecordingScope Space(in Matrix3x2F64 transform)
    {
        var data = GetDataCounts();
        var style = new PictureLayerStyle(IsSeamless: false, BlendMode.SourceOver, _effects, default);
        var firstCommand = _commands.Count + 1;
        _openSpaces.Add(new()
        {
            FirstCommand = firstCommand,
            RunFirstCommand = firstCommand,
            FirstChild = _openSpaceChildren.Count,
            FirstRunClip = _openSpaceRunClips.Count,
        });
        _openLayers.Add(new()
        {
            Layer = _layer,
            Opacity = 1,
            Style = style,
            Transform = transform,
            Command = _commands.Count,
            FirstClip = _firstClip,
            Clip = _clip,
            Bounds = _bounds,
            GlyphBounds = _glyphBounds,
            ClipReach = _clipReach,
            Data = data,
            Plane = -_openSpaces.Count,
        });
        _commands.Add(default);
        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (++_lastLayer, _clips.Count, 0, default, default, default, PictureEffects.None);
        return new(this, _recording, _layer, 0);
    }

    /// <summary>Starts a plane: what is drawn next is a flat picture shown with perspective.</summary>
    /// <remarks>
    /// <para>
    /// Coordinates on the plane lie at <c>z = 0</c>. In picture space, <c>+x</c> goes right, <c>+y</c> goes down, and <c>+z</c> comes toward the viewer:
    /// larger <c>z / w</c> is nearer to the viewer, as in CSS.
    /// </para>
    /// <para>
    /// Outside of a space, when the matrix has no perspective (<c>M14 = M24 = 0</c>, <c>M44 &gt; 0</c>) and <see cref="PlaneOptions.Scale"/> is not set,
    /// the plane is drawn directly as a sharp layer with the 2D matrix <c>(M11, M12, M21, M22, M41, M42) / M44</c> and no intermediate page, keeping edges
    /// and glyphs sharp. With <see cref="PlaneOptions.Scale"/> set, it always uses a page so an animation keeps one look across flat and tilted frames.
    /// </para>
    /// <para>
    /// A plane isolates its content: blend modes and backdrops inside it only see what is drawn on that plane. When drawn through a page, text inside it
    /// uses grayscale antialiasing and nested planes flatten into the parent plane's page. With a matrix that is not finite, nothing of the plane is drawn.
    /// </para>
    /// </remarks>
    /// <param name="planeTransform">The 4×4 matrix from the space of the plane to the one of the picture.</param>
    /// <returns>What ends the plane when it is disposed.</returns>
    public RecordingScope Plane(in Matrix4x4F64 planeTransform) => Plane(planeTransform, default);

    /// <summary>Starts a plane with options: what is drawn next is a flat picture shown with perspective.</summary>
    /// <inheritdoc cref="Plane(in Matrix4x4F64)" path="/remarks" />
    /// <param name="planeTransform">The 4×4 matrix from the space of the plane to the one of the picture.</param>
    /// <param name="options">How the plane is drawn, such as hiding its back face or setting a fixed scale.</param>
    /// <returns>What ends the plane when it is disposed.</returns>
    public RecordingScope Plane(in Matrix4x4F64 planeTransform, in PlaneOptions options)
        => Plane(planeTransform, options, Matrix3x2F64.Identity);

    /// <summary>Starts a plane with a matrix that moves the projected result.</summary>
    /// <inheritdoc cref="Plane(in Matrix4x4F64)" path="/remarks" />
    /// <param name="planeTransform">The projection from coordinates on the plane.</param>
    /// <param name="options">How to draw the plane.</param>
    /// <param name="transform">The matrix applied after projection.</param>
    /// <returns>What ends the plane when it is disposed.</returns>
    public RecordingScope Plane(in Matrix4x4F64 planeTransform, in PlaneOptions options, in Matrix3x2F64 transform)
    {
        var isInSpace = _openLayers.Count > 0 && _openLayers[_openLayers.Count - 1].Plane < 0;
        if (isInSpace)
        {
            FlushSpaceRun(ref _openSpaces.UnsafeGetRefAt(-_openLayers[_openLayers.Count - 1].Plane - 1));
        }
        else if (options.Scale is null && PlaneMath.TryGetFlatMatrix(planeTransform, out var flatMatrix))
        {
            // Outside of a space, every plane without perspective and without an explicit Scale stays a sharp layer
            // with no intermediate page. A hidden back-facing plane is discarded.
            if (options.IsBackHidden && PlaneMath.IsBackFacing(planeTransform))
            {
                return Layer(0);
            }
            return flatMatrix.IsFinite ? Layer(default, transform.IsIdentity ? flatMatrix : flatMatrix * transform) : Layer(0);
        }

        var data = GetDataCounts();
        var style = new PictureLayerStyle(IsSeamless: false, BlendMode.SourceOver, _effects, default);
        _openPlanes.Add(new(planeTransform, options));
        _openLayers.Add(new()
        {
            Layer = _layer,
            Opacity = 1,
            Style = style,
            Transform = transform,
            Command = _commands.Count,
            FirstClip = _firstClip,
            Clip = _clip,
            Bounds = _bounds,
            GlyphBounds = _glyphBounds,
            ClipReach = _clipReach,
            Data = data,
            Plane = _openPlanes.Count,
        });
        _commands.Add(default);
        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (++_lastLayer, _clips.Count, 0, default, default, default, PictureEffects.None);
        return new(this, _recording, _layer, 0);
    }

    private static Matrix4x4F64 GetProjection(in Matrix4x4F64 projection, in Matrix3x2F64 transform)
        => transform.IsIdentity ? projection : projection * (Matrix4x4F64)transform;

    private void EndPlane(in OpenLayer open)
    {
        var openPlane = _openPlanes.RemoveLast();
        var (firstClip, localBounds, content, clipReach, innerEffects) = (_firstClip, _bounds, OuterBounds, GetClipReach(_firstClip), _effects);
        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (open.Layer, open.FirstClip, open.Clip, open.Bounds, open.GlyphBounds, open.ClipReach, open.Style.Effects);

        var commands = _commands.AsSpan()[(open.Command + 1)..];
        var clips = _clips.AsSpan()[firstClip..];

        // With an explicit scale, the recorder already knows the exact turned-clip reach on the page.
        if (openPlane.Options.Scale is { } explicitScale)
        {
            content = clipReach.AddTo(content, Matrix3x2F64.CreateScale(explicitScale, explicitScale));
        }

        var projection = GetProjection(openPlane.Transform, open.Transform);
        var projectedBounds = PlaneMath.GetProjectedBounds(localBounds, projection, s_farthest);
        var projectedOuter = PlaneMath.GetProjectedBounds(content, projection, s_farthest);
        var isInSpace = _openLayers.Count > 0 && _openLayers[_openLayers.Count - 1].Plane < 0;
        var isHidden = openPlane.Options.IsBackHidden && PlaneMath.IsBackFacing(openPlane.Transform);
        var hasContent = !isHidden && commands.Length > 0 && !content.IsEmpty && projection.IsFinite && TryAddGlyphBounds(projectedBounds, projectedOuter);
        if (hasContent)
        {
            // Blend modes and backdrops end at the plane boundary (CSS stacking context and backdrop root).
            var planeOuterEffects = PictureEffects.HasPlanes | (innerEffects & (PictureEffects.HasSlowChanges | PictureEffects.HasBlurredBackdrop | PictureEffects.LacksPicture | PictureEffects.LeavesBounds | PictureEffects.HasLimits));
            _effects |= planeOuterEffects;
            var layerStyle = new PictureLayerStyle(IsSeamless: false, BlendMode.SourceOver, innerEffects, default);
            var layerIndex = _layers.Add(content, commands, clips, clipReach, layerStyle);
            // Planes that are direct children of a space carry their whole matrix (including any 2D post-transform) in PicturePlane.Transform.
            var planeIndex = _layers.AddPlane(layerIndex, isInSpace ? projection : openPlane.Transform, openPlane.Options);
            _commands.UnsafeSetCount(open.Command);
            _commands.Add(new(PictureCommandKind.Plane, FillRule.NonZero, planeIndex, 0, isInSpace ? 0 : AddTransform(open.Transform), _clip, default(Color)));
            _depth = Math.Max(_depth, 1);

            if (isInSpace)
            {
                ref var openSpace = ref _openSpaces.UnsafeGetRefAt(-_openLayers[_openLayers.Count - 1].Plane - 1);
                var planeOuter = OuterBounds;
                _openSpaceChildren.Add(new(open.Command - openSpace.FirstCommand, 1, 0, 0, planeOuter, clipReach, planeOuterEffects, IsExplicitPlane: true));
                openSpace.SpaceBounds = openSpace.SpaceBounds.IsEmpty ? _bounds : RectF64.Union(openSpace.SpaceBounds, _bounds);
                openSpace.SpaceGlyphBounds = openSpace.SpaceGlyphBounds.IsEmpty ? planeOuter : RectF64.Union(openSpace.SpaceGlyphBounds, planeOuter);
                openSpace.SpaceClipReach = ClipReach.Union(openSpace.SpaceClipReach, _clipReach);
                openSpace.SpaceEffects |= planeOuterEffects;
                (_bounds, _glyphBounds, _clipReach, _effects) = (default, default, default, PictureEffects.None);
                openSpace.RunFirstCommand = _commands.Count;
            }
        }
        else
        {
            if (isInSpace)
            {
                ref var openSpace = ref _openSpaces.UnsafeGetRefAt(-_openLayers[_openLayers.Count - 1].Plane - 1);
                openSpace.SpaceEffects |= innerEffects & PictureEffects.LacksPicture;
            }
            else
            {
                _effects |= innerEffects & PictureEffects.LacksPicture;
            }
            RemoveData(open.Data);
            _commands.UnsafeSetCount(open.Command);
        }
        _clips.UnsafeSetCount(firstClip);
    }

    private void EndSpace(in OpenLayer open)
    {
        var spaceIndex = -open.Plane - 1;
        FlushSpaceRun(ref _openSpaces.UnsafeGetRefAt(spaceIndex));
        var openSpace = _openSpaces.RemoveLast();

        var firstClip = _firstClip;
        var spaceBounds = openSpace.SpaceBounds;
        var spaceOuter = RectF64.Union(spaceBounds, openSpace.SpaceGlyphBounds);
        var clipReach = _clips.Count > firstClip ? ClipReach.Union(openSpace.SpaceClipReach, ClipReach.OfClip) : openSpace.SpaceClipReach;
        var spaceEffects = openSpace.SpaceEffects;

        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (open.Layer, open.FirstClip, open.Clip, open.Bounds, open.GlyphBounds, open.ClipReach, open.Style.Effects);

        var commands = _commands.AsSpan()[(open.Command + 1)..];
        var clips = _clips.AsSpan()[firstClip..];
        var children = _openSpaceChildren.AsSpan()[openSpace.FirstChild..];

        var hasContent = children.Length > 0 && !spaceOuter.IsEmpty && open.Transform.IsFinite
            && TryAddGlyphBounds(open.Transform.TransformBounds(spaceBounds), open.Transform.TransformBounds(spaceOuter));
        if (hasContent)
        {
            // Keep only the clips actually used by explicit Plane commands on the space layer;
            // flat runs already carry their own compacted clip slices in _openSpaceRunClips.
            _spaceClipIds.Clear();
            _spaceClipMap.Clear();
            for (var i = 0; i < children.Length; i++)
            {
                if (children[i].IsExplicitPlane)
                {
                    var clip = commands[children[i].FirstCommand].Clip;
                    if (clip != 0)
                    {
                        AddSpaceClipWithAncestors(clip, clips);
                    }
                }
            }

            var runClipEnd = _openSpaceRunClips.Count;
            ReadOnlySpan<PictureClip> planeClips = default;
            if (_spaceClipIds.Count > 0)
            {
                EmitCompactedSpaceClips(clips, out var planeClipStart, out var planeClipCount);
                for (var i = 0; i < children.Length; i++)
                {
                    if (children[i].IsExplicitPlane)
                    {
                        ref var cmd = ref commands[children[i].FirstCommand];
                        if (cmd.Clip != 0)
                        {
                            cmd = cmd.WithClip(_spaceClipMap[cmd.Clip]);
                        }
                    }
                }
                planeClips = _openSpaceRunClips.AsSpan().Slice(planeClipStart, planeClipCount);
            }

            // A space isolates its children's blend modes and backdrops (each child plane is its own stacking context).
            var outerEffects = PictureEffects.HasPlanes | (spaceEffects & (PictureEffects.HasSlowChanges | PictureEffects.HasBlurredBackdrop | PictureEffects.LacksPicture | PictureEffects.LeavesBounds | PictureEffects.HasLimits));
            _effects |= outerEffects;
            _clipReach = ClipReach.Union(_clipReach, clipReach.Transform(open.Transform));
            var layerStyle = new PictureLayerStyle(IsSeamless: false, BlendMode.SourceOver, outerEffects, default);
            var layerIndex = _layers.Add(spaceOuter, commands, planeClips, clipReach, layerStyle);
            var runClips = _openSpaceRunClips.AsSpan().Slice(openSpace.FirstRunClip, runClipEnd - openSpace.FirstRunClip);
            if (!runClips.IsEmpty)
            {
                _layers.AppendClips(runClips);
            }
            var recordedSpaceIndex = _layers.AddSpace(layerIndex, children);
            _commands.UnsafeSetCount(open.Command);
            _commands.Add(new(PictureCommandKind.Space, FillRule.NonZero, recordedSpaceIndex, 0, AddTransform(open.Transform), _clip, default(Color)));
            _depth = Math.Max(_depth, 1);
        }
        else
        {
            _effects |= spaceEffects & PictureEffects.LacksPicture;
            RemoveData(open.Data);
            _commands.UnsafeSetCount(open.Command);
        }
        _openSpaceRunClips.UnsafeSetCount(openSpace.FirstRunClip);
        _openSpaceChildren.UnsafeSetCount(openSpace.FirstChild);
        _clips.UnsafeSetCount(firstClip);
    }

    // Finalizes a contiguous range of non-plane commands inside an open Space into one implicit flat child at z = 0 (stored as a range, never copied).
    private void FlushSpaceRun(ref OpenSpace openSpace)
    {
        var runStart = openSpace.RunFirstCommand;
        var runCount = _commands.Count - runStart;
        if (runCount > 0)
        {
            var runOuter = OuterBounds;
            if (!runOuter.IsEmpty)
            {
                var runCommands = _commands.AsSpan().Slice(runStart, runCount);
                var spaceClips = _clips.AsSpan()[_firstClip..];
                _spaceClipIds.Clear();
                _spaceClipMap.Clear();
                for (var i = 0; i < runCommands.Length; i++)
                {
                    var clip = runCommands[i].Clip;
                    if (clip != 0)
                    {
                        AddSpaceClipWithAncestors(clip, spaceClips);
                    }
                }

                var firstRunClip = 0;
                var runClipCount = 0;
                var runHasClip = _spaceClipIds.Count > 0;
                if (runHasClip)
                {
                    EmitCompactedSpaceClips(spaceClips, out var absFirst, out runClipCount);
                    firstRunClip = absFirst - openSpace.FirstRunClip;
                    for (var i = 0; i < runCommands.Length; i++)
                    {
                        var clip = runCommands[i].Clip;
                        if (clip != 0)
                        {
                            runCommands[i] = runCommands[i].WithClip(_spaceClipMap[clip]);
                        }
                    }
                }

                var runClipReach = runHasClip ? ClipReach.Union(_clipReach, ClipReach.OfClip) : _clipReach;
                _openSpaceChildren.Add(new(runStart - openSpace.FirstCommand, runCount, firstRunClip, runClipCount, runOuter, runClipReach, _effects, IsExplicitPlane: false));
                openSpace.SpaceBounds = openSpace.SpaceBounds.IsEmpty ? _bounds : RectF64.Union(openSpace.SpaceBounds, _bounds);
                openSpace.SpaceGlyphBounds = openSpace.SpaceGlyphBounds.IsEmpty ? runOuter : RectF64.Union(openSpace.SpaceGlyphBounds, runOuter);
                openSpace.SpaceClipReach = ClipReach.Union(openSpace.SpaceClipReach, runClipReach);
                openSpace.SpaceEffects |= _effects & (PictureEffects.HasSlowChanges | PictureEffects.HasBlurredBackdrop | PictureEffects.LacksPicture | PictureEffects.LeavesBounds | PictureEffects.HasPlanes | PictureEffects.HasLimits);
            }
            else
            {
                openSpace.SpaceEffects |= _effects & PictureEffects.LacksPicture;
            }
            (_bounds, _glyphBounds, _clipReach, _effects) = (default, default, default, PictureEffects.None);
            openSpace.RunFirstCommand = _commands.Count;
        }
    }

    private void AddSpaceClipWithAncestors(int clip, ReadOnlySpan<PictureClip> sourceClips)
    {
        while (clip != 0 && _spaceClipMap.TryAdd(clip, 0))
        {
            _spaceClipIds.Add(clip);
            clip = sourceClips[clip - 1].Parent;
        }
    }

    private void EmitCompactedSpaceClips(ReadOnlySpan<PictureClip> sourceClips, out int firstClip, out int clipCount)
    {
        var ids = _spaceClipIds.AsSpan();
        var needsSort = false;
        for (var i = 1; i < ids.Length; i++)
        {
            if (ids[i] < ids[i - 1])
            {
                needsSort = true;
                break;
            }
        }
        if (needsSort)
        {
            ids.SortNumbers();
        }
        firstClip = _openSpaceRunClips.Count;
        clipCount = ids.Length;
        for (var i = 0; i < ids.Length; i++)
        {
            _spaceClipMap[ids[i]] = i + 1;
        }
        for (var i = 0; i < ids.Length; i++)
        {
            var src = sourceClips[ids[i] - 1];
            var newParent = src.Parent == 0 ? 0 : _spaceClipMap[src.Parent];
            _openSpaceRunClips.Add(src.WithParent(newParent, src.Bounds));
        }
    }

    private readonly record struct OpenPlane(Matrix4x4F64 Transform, PlaneOptions Options);

    private struct OpenSpace
    {
        public int FirstCommand;
        public int RunFirstCommand;
        public int FirstChild;
        public int FirstRunClip;
        public RectF64 SpaceBounds;
        public RectF64 SpaceGlyphBounds;
        public ClipReach SpaceClipReach;
        public PictureEffects SpaceEffects;
    }
}
