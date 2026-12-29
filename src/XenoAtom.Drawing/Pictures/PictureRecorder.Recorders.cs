// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// What another recorder holds. It is copied behind what is here, and only its indices change. So no picture and no renderer knows where a command comes from.
public sealed partial class PictureRecorder
{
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
    /// Both give the same pixels, except in a scope of <see cref="SharpEdges()"/>: there, what comes from a recorder gets sharp edges too, and a finished picture
    /// keeps its own. A layer that is still open in the other recorder is drawn as if it ended now. The marks of the other recorder come with its content.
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
            _numbers.Count, _transforms.Count, _strokes.Count, _objects.Count, CopiedPaths.Count, CopiedRuns.Count, _layers.Layers.Count, _layers.PlanesCount, _layers.SpacesCount);
        PictureLayers.Append(ref _numbers, other._numbers.AsSpan());
        PictureLayers.Append(ref _strokes, other._strokes.AsSpan());
        PictureLayers.Append(ref _objects, other._objects.AsSpan());
        CopiedPaths.Append(other.CopiedPaths);
        CopiedRuns.Append(other.CopiedRuns);

        // What is in a layer keeps its own matrices, because the command of the layer gets the new one.
        var hasLayers = other._layers.Layers.Count > 0;
        if (hasLayers || transform.IsIdentity)
        {
            PictureLayers.Append(ref _transforms, other._transforms.AsSpan());
        }
        if (hasLayers)
        {
            MoveNumbers(other, other._layers.Commands.AsSpan(), other._layers.Clips.AsSpan(), offsets, 0);
            foreach (ref readonly var layer in other._layers.Layers.AsSpan())
            {
                MoveGraph(other, layer.Style.Filter.Matrix, offsets);
            }
            _layers.Append(other._layers, offsets);
        }

        var identity = 0;
        if (!transform.IsIdentity)
        {
            identity = AddTransform(transform);
            offsets = offsets with { Transforms = _transforms.Count };
            _transforms.UnsafeSetCount(offsets.Transforms + other._transforms.Count);
            var transforms = _transforms.AsSpan()[offsets.Transforms..];
            for (var i = 0; i < transforms.Length; i++)
            {
                transforms[i] = other._transforms.UnsafeGetRefAt(i) * transform;
            }
        }
        MoveNumbers(other, other._commands.AsSpan(), other._clips.AsSpan(), offsets, identity);

        var (firstCommand, firstClip, addedClips, outerBounds) = (_commands.Count, _clips.Count, _clips.Count - _firstClip, GetClipBounds());
        _clips.UnsafeSetCount(firstClip + other._clips.Count);
        var clips = _clips.AsSpan()[firstClip..];
        for (var i = 0; i < clips.Length; i++)
        {
            ref readonly var clip = ref other._clips.UnsafeGetRefAt(i);
            var bounds = clip.Bounds;
            if (!bounds.IsEmpty)
            {
                bounds = transform.IsIdentity ? bounds : transform.TransformBounds(bounds);
                bounds = RectF64.Intersect(transform.IsIdentity || bounds.IsFinite ? bounds : s_everything, outerBounds);
            }
            var matrix = clip.ShapeKind == PictureCommandKind.Paths ? 0 : MoveTransform(clip.Transform, offsets, identity); // Each of several paths has its own
            clips[i] = offsets.Move(clip, matrix, clip.Parent == 0 ? _clip : clip.Parent + addedClips, bounds);
        }
        _commands.UnsafeSetCount(firstCommand + other._commands.Count);
        var commands = _commands.AsSpan()[firstCommand..];
        for (var i = 0; i < commands.Length; i++)
        {
            ref readonly var command = ref other._commands.UnsafeGetRefAt(i);
            commands[i] = offsets.Move(command, MoveTransform(command.Transform, offsets, identity), command.Clip == 0 ? _clip : command.Clip + addedClips);
        }

        if (other._marks is { IsEmpty: false } marks)
        {
            (_marks ??= new()).Append(marks, _openLayers.Count, firstCommand, _clip, addedClips, offsets.Layers);
        }
    }

    // Moves the indices among the numbers of commands and clips. Two clips of a space can share their numbers, so this reads the old ones and changes nothing twice.
    private void MoveNumbers(PictureRecorder other, ReadOnlySpan<PictureCommand> commands, ReadOnlySpan<PictureClip> clips, in PictureOffsets offsets, int identity)
    {
        ReadOnlySpan<double> from = other._numbers.AsSpan();
        var to = _numbers.AsSpan()[offsets.Numbers..];
        foreach (ref readonly var clip in clips)
        {
            if (clip.ShapeKind == PictureCommandKind.Paths)
            {
                var first = clip.Shape + 1;
                for (var i = first; i < first + (int)from[clip.Shape] * 4; i += 4)
                {
                    to[i] = offsets.MoveShape((PictureCommandKind)from[i + 1], (int)from[i]);
                    to[i + 3] = MoveTransform((int)from[i + 3], offsets, identity);
                }
            }
        }
        foreach (ref readonly var command in commands)
        {
            if (command.Kind is PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer)
            {
                var matrix = (int)from[command.Shape + 5];
                to[command.Shape + 5] = offsets.MoveMatrix(matrix);
                MoveGraph(other, matrix, offsets);
            }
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

    private static int MoveTransform(int transform, in PictureOffsets offsets, int identity) => transform == 0 ? identity : transform + offsets.Transforms;
}
