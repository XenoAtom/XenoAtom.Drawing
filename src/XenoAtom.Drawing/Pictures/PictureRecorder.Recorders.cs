// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// What another recorder holds. It is copied behind what is here, and only its indices change. So no picture and no renderer knows where a command comes from.
public sealed partial class PictureRecorder
{
    // The new index of each matrix. A layer and the outer commands use separate mappings.
    private UnsafeList<int> _copiedTransforms = new();

    /// <summary>Draws what another recorder holds, without making a <see cref="Picture"/> of it.</summary>
    /// <param name="recorder">The other recorder. It keeps its content, and can change or be cleared after this call.</param>
    /// <inheritdoc cref="Draw(PictureRecorder, in Matrix3x2F64)" path="/remarks" />
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="recorder"/> is this recorder.</exception>
    [OverloadResolutionPriority(-1)] // So that null still means a Picture
    public void Draw(PictureRecorder recorder) => Draw(recorder, Matrix3x2F64.Identity);

    /// <summary>Draws what another recorder holds with a matrix, without making a <see cref="Picture"/> of it.</summary>
    /// <param name="recorder">The other recorder. It keeps its content, and can change or be cleared after this call.</param>
    /// <param name="transform">The matrix from the space of the other recorder to the one of this picture.</param>
    /// <remarks>
    /// <para>
    /// The content is copied, so each call costs time for each shape in it. Once both recorders have enough memory, nothing is allocated. So this is for what
    /// changes often, such as a button under the pointer. What stays the same for some frames costs less as a <see cref="Picture"/>, which is not copied.
    /// </para>
    /// <para>
    /// The copy includes marks. Open layers and marks end in the copy and stay open in the other recorder. Copying adds no level to
    /// <see cref="Picture.MaxDepth"/>. In a <see cref="Space()"/>, the copy stays in the flat part, including any planes in it.
    /// </para>
    /// <para>
    /// The copied shapes follow the rules of the surrounding scopes. In <see cref="SharpEdges()"/> they get sharp edges too. A single shape or image
    /// can take the opacity of a layer. Where its edge meets a clip around the layer, this can give different coverage from drawing a finished
    /// <see cref="Picture"/>, which keeps the layer.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var button = new PictureRecorder(); // keep it for all frames
    ///
    /// button.Clear();
    /// button.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 80, 24), 4), isHovered ? Colors.SkyBlue : Colors.SteelBlue);
    /// recorder.Draw(button, Matrix3x2F64.CreateTranslation(20, 40));
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="recorder"/> is this recorder.</exception>
    [OverloadResolutionPriority(-1)]
    public void Draw(PictureRecorder recorder, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        if (ReferenceEquals(recorder, this))
        {
            throw new ArgumentException("A recorder cannot draw itself.", nameof(recorder));
        }

        // The ends of open layers and of open marks are only in a copy.
        var source = recorder._openLayers.Count > 0 || recorder._marks is { HasOpen: true } ? recorder.GetEnded(withMarks: true) : recorder;
        _effects |= source._effects & PictureEffects.LacksPicture;
        if (source._commands.Count > 0
            && (TryAddGlyphBounds(transform.TransformBounds(source._bounds), transform.TransformBounds(source.OuterBounds)) || CanReachOut(source._effects, transform)))
        {
            Append(source, transform);
            _depth = Math.Max(_depth, source._depth);
            _effects |= source._effects;
            _clipReach = ClipReach.Union(_clipReach, source.GetClipReach(0).Transform(transform));
            _hasImages |= source._hasImages;
            _hasLiveImages |= source._hasLiveImages;
        }
    }

    // The other recorder has no open layer.
    private void Append(PictureRecorder other, in Matrix3x2F64 transform)
    {
        var offsets = new PictureOffsets(
            _numbers.Count, _strokes.Count, _objects.Count, CopiedPaths.Count, CopiedRuns.Count, _layers.Layers.Count, _layers.PlanesCount, _layers.SpacesCount);
        PictureLayers.Append(ref _numbers, other._numbers.AsSpan());
        PictureLayers.Append(ref _strokes, other._strokes.AsSpan());
        PictureLayers.Append(ref _objects, other._objects.AsSpan());
        var (layerCommands, layerClips) = (_layers.Commands.Count, _layers.Clips.Count);
        _layers.Append(other._layers);
        if (other._layers.Layers.Count > 0)
        {
            // Only the command of a layer gets the new matrix. Its contents keep their own.
            foreach (ref var layer in _layers.Layers.AsSpan()[offsets.Layers..])
            {
                var filter = layer.Style.Filter;
                MoveGraph(other, filter.Matrix, offsets);
                layer = new(
                    layer.Bounds, layer.FirstCommand + layerCommands, layer.CommandCount, layer.FirstClip + layerClips, layer.ClipCount, layer.ClipReach,
                    layer.Style with { Filter = filter with { Matrix = offsets.MoveMatrix(filter.Matrix) } });
            }
            MoveIndices(other, _layers.Commands.AsSpan()[layerCommands..], _layers.Clips.AsSpan()[layerClips..], offsets, Matrix3x2F64.Identity, 0, 0);
        }

        var (firstCommand, firstClip, addedClips) = (_commands.Count, _clips.Count, _clips.Count - _firstClip);
        PictureLayers.Append(ref _commands, other._commands.AsSpan());
        PictureLayers.Append(ref _clips, other._clips.AsSpan());
        MoveIndices(other, _commands.AsSpan()[firstCommand..], _clips.AsSpan()[firstClip..], offsets, transform, _clip, addedClips);

        if (other._marks is { IsEmpty: false } marks)
        {
            (_marks ??= new()).Append(marks, _openLayers.Count, firstCommand, _clip, addedClips, offsets.Layers);
        }
    }

    // Moves the indices of copied commands and clips, and those in their numbers. Two clips of a space can share their numbers, so the old ones are always read from
    // the other recorder.
    private void MoveIndices(PictureRecorder other, Span<PictureCommand> commands, Span<PictureClip> clips, in PictureOffsets offsets,
        in Matrix3x2F64 transform, int outerClip, int addedClips)
    {
        var moved = !transform.IsIdentity;
        var outerBounds = outerClip == 0 ? s_everything : GetClipBounds();
        _copiedTransforms.UnsafeSetCount(other._transforms.Count);
        _copiedTransforms.AsSpan().Fill(-1);
        var identity = moved ? -1 : 0;
        ReadOnlySpan<double> from = other._numbers.AsSpan();
        var to = _numbers.AsSpan()[offsets.Numbers..];
        foreach (ref var clip in clips)
        {
            var bounds = clip.Bounds;
            if (!bounds.IsEmpty && (moved || outerClip != 0))
            {
                bounds = moved ? transform.TransformBounds(bounds) : bounds;
                bounds = RectF64.Intersect(!moved || bounds.IsFinite ? bounds : s_everything, outerBounds);
            }
            var matrix = 0;
            if (clip.ShapeKind == PictureCommandKind.Paths)
            {
                // Each path has its own matrix.
                var first = clip.Shape + 1;
                for (var i = first; i < first + (int)from[clip.Shape] * 4; i += 4)
                {
                    to[i] = offsets.MoveShape((PictureCommandKind)from[i + 1], (int)from[i]);
                    to[i + 3] = MoveTransform((int)from[i + 3], transform);
                }
            }
            else
            {
                matrix = MoveTransform(clip.Transform, transform);
            }
            clip = offsets.Move(clip, matrix, clip.Parent == 0 ? outerClip : clip.Parent + addedClips, bounds);
        }
        foreach (ref var command in commands)
        {
            if (command.Kind is PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer)
            {
                var matrix = (int)from[command.Shape + 5];
                to[command.Shape + 5] = offsets.MoveMatrix(matrix);
                MoveGraph(other, matrix, offsets);
            }
            command = offsets.Move(command, MoveTransform(command.Transform, transform), command.Clip == 0 ? outerClip : command.Clip + addedClips);
        }

        // Copy each referenced matrix once. Copying both full lists would double their size with each nested draw.
        int MoveTransform(int index, in Matrix3x2F64 matrix)
        {
            if (index == 0)
            {
                if (identity < 0)
                {
                    identity = AddTransform(matrix);
                }
                return identity;
            }
            ref var copy = ref _copiedTransforms.UnsafeGetRefAt(index - 1);
            if (copy < 0)
            {
                ref readonly var original = ref other._transforms.UnsafeGetRefAt(index - 1);
                copy = moved ? AddTransform(original * matrix) : AddTransform(original);
            }
            return copy;
        }
    }

    // The first number of a graph is the index of its object.
    private void MoveGraph(PictureRecorder other, int matrix, in PictureOffsets offsets)
    {
        if (matrix < 0)
        {
            _numbers[~matrix + offsets.Numbers] = other._numbers[~matrix] + offsets.Objects;
        }
    }
}
