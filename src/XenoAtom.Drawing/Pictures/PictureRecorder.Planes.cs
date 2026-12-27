// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// Planes with perspective. Each plane records its content in its own 2D local space and stores a 4×4 matrix from plane
// coordinates to picture coordinates.
public sealed partial class PictureRecorder
{
    private UnsafeList<OpenPlane> _openPlanes = new();

    /// <summary>Starts a plane: what is drawn next is a flat picture shown with perspective.</summary>
    /// <remarks>
    /// <para>
    /// Coordinates on the plane lie at <c>z = 0</c>. In picture space, <c>+x</c> goes right, <c>+y</c> goes down, and <c>+z</c> comes toward the viewer:
    /// larger <c>z / w</c> is nearer to the viewer, as in CSS.
    /// </para>
    /// <para>
    /// A plane isolates its content: blend modes and backdrops inside it only see what is drawn on that plane, and text inside it uses grayscale
    /// antialiasing. A nested plane inside a plane flattens into the parent plane's page. With a matrix that is not finite, nothing of the plane is drawn.
    /// </para>
    /// </remarks>
    /// <param name="transform">The 4×4 matrix from the space of the plane to the one of the picture.</param>
    /// <returns>What ends the plane when it is disposed.</returns>
    public RecordingScope Plane(in Matrix4x4F64 transform) => Plane(transform, default);

    /// <summary>Starts a plane with options: what is drawn next is a flat picture shown with perspective.</summary>
    /// <inheritdoc cref="Plane(in Matrix4x4F64)" path="/remarks" />
    /// <param name="transform">The 4×4 matrix from the space of the plane to the one of the picture.</param>
    /// <param name="options">How the plane is drawn, such as hiding its back face or setting a fixed scale.</param>
    /// <returns>What ends the plane when it is disposed.</returns>
    public RecordingScope Plane(in Matrix4x4F64 transform, in PlaneOptions options)
    {
        var data = GetDataCounts();
        var style = new PictureLayerStyle(IsSeamless: false, BlendMode.SourceOver, _effects, default);
        _openPlanes.Add(new(transform, options));
        _openLayers.Add(new()
        {
            Layer = _layer,
            Opacity = 1,
            Style = style,
            Transform = Matrix3x2F64.Identity,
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

    private void EndPlane(in OpenLayer open)
    {
        var openPlane = _openPlanes.RemoveLast();
        var (firstClip, localBounds, content, clipReach, innerEffects) = (_firstClip, _bounds, OuterBounds, GetClipReach(_firstClip), _effects);
        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (open.Layer, open.FirstClip, open.Clip, open.Bounds, open.GlyphBounds, open.ClipReach, open.Style.Effects);

        var commands = _commands.AsSpan()[(open.Command + 1)..];
        var clips = _clips.AsSpan()[firstClip..];
        var projectedBounds = PlaneMath.GetProjectedBounds(localBounds, openPlane.Transform, s_farthest);
        var projectedOuter = PlaneMath.GetProjectedBounds(content, openPlane.Transform, s_farthest);
        var hasContent = commands.Length > 0 && !content.IsEmpty && openPlane.Transform.IsFinite && TryAddGlyphBounds(projectedBounds, projectedOuter);
        if (hasContent)
        {
            // Blend modes and backdrops end at the plane boundary (CSS stacking context and backdrop root).
            _effects |= PictureEffects.HasPlanes | (innerEffects & (PictureEffects.HasSlowChanges | PictureEffects.LacksPicture | PictureEffects.LeavesBounds));
            var layerStyle = new PictureLayerStyle(IsSeamless: false, BlendMode.SourceOver, innerEffects, default);
            var layerIndex = _layers.Add(content, commands, clips, clipReach, layerStyle);
            var planeIndex = _layers.AddPlane(layerIndex, openPlane.Transform, openPlane.Options);
            _commands.UnsafeSetCount(open.Command);
            _commands.Add(new(PictureCommandKind.Plane, FillRule.NonZero, planeIndex, 0, 0, _clip, default(Color)));
            _depth = Math.Max(_depth, 1);
        }
        else
        {
            _effects |= innerEffects & PictureEffects.LacksPicture;
            RemoveData(open.Data);
            _commands.UnsafeSetCount(open.Command);
        }
        _clips.UnsafeSetCount(firstClip);
    }

    private readonly record struct OpenPlane(Matrix4x4F64 Transform, PlaneOptions Options);
}
