// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// The layers. While one is open, its commands and its clips are at the end of the lists, after a place for the command that draws it. At its end
// they leave, so what goes over the commands of a picture never sees the ones of a layer.
public sealed partial class PictureRecorder
{
    private readonly PictureLayers _layers = new() { Paths = new(), Runs = new() };
    private UnsafeList<OpenLayer> _openLayers = new();

    // The number of the innermost open layer, or 0. No number comes twice in a recording.
    private int _layer;
    private int _lastLayer;

    // Where the clips of this layer begin. All indices of clips count from there.
    private int _firstClip;

    // A copy of this recorder in which the open layers have ended, for a renderer that draws it before they do.
    private PictureRecorder? _ended;

    /// <summary>Starts a layer: what is drawn next becomes one picture, and this is then drawn with an opacity.</summary>
    /// <param name="opacity">What its alpha is multiplied with, from 0 to 1. With 0 or <c>NaN</c>, nothing of the layer is drawn.</param>
    /// <returns>What ends the layer when it is disposed.</returns>
    /// <example>
    /// Two shapes fade out as one. Without the layer, the circle would shine through the rectangle:
    /// <code>
    /// using (recorder.Layer(0.5))
    /// {
    ///     recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Red);
    ///     recorder.FillRect(new RectF64(50, 50, 150, 150), Colors.Blue);
    /// }
    /// </code>
    /// </example>
    public RecordingScope Layer(double opacity) => Layer(new LayerOptions { Opacity = opacity });

    /// <summary>Starts a layer: what is drawn next becomes one picture, which is then drawn as a whole.</summary>
    /// <remarks>
    /// <para>
    /// A clip around the layer cuts the finished picture, and not each shape in it, unless the layer changes nothing. A renderer needs memory and time for
    /// the pixels of a layer, so put a clip around one that is larger than what can be seen. A layer that changes nothing costs nothing, unless something
    /// in it needs it as its group, or it has <see cref="LayerOptions.IsCutOnce"/>. Neither does one with only an opacity and a single shape or image:
    /// the shape gets the opacity itself, and keeps its clips.
    /// </para>
    /// <para>
    /// A layer is a group: the <see cref="LayerOptions.BlendMode"/> of a layer in it only sees what this one has drawn before. A picture that is drawn
    /// with <see cref="Draw(Picture)"/> is none: it gives the same pixels as its shapes at this place.
    /// </para>
    /// <para>For shapes that do not lie on top of each other, it is faster to give the opacity to their paints.</para>
    /// </remarks>
    /// <param name="options">How it is drawn.</param>
    /// <returns>What ends the layer when it is disposed.</returns>
    /// <exception cref="ArgumentException">
    /// The options have a <see cref="LayerOptions.Filter"/> and a short form of one, or a <see cref="LayerOptions.BackdropFilter"/> without a
    /// <see cref="LayerOptions.BackdropArea"/>.
    /// </exception>
    [OverloadResolutionPriority(1)] // So that new() { Opacity = 0.5 } means these options, and not a number.
    public RecordingScope Layer(in LayerOptions options) => Layer(options, Matrix3x2F64.Identity);

    /// <summary>Starts a layer with a space of its own: what is drawn next becomes one picture, which a matrix then moves to its place.</summary>
    /// <remarks>
    /// <para>
    /// This gives the same as <see cref="Draw(Picture, in Matrix3x2F64)"/> with a picture that has only this layer, but needs no picture. Shapes, clips and
    /// the <see cref="LayerOptions.Blur"/> are in the space of the layer, so a matrix that stretches it stretches its blur too. Nothing is enlarged: the
    /// shapes and the text in the layer are drawn with the pixels of the target. The clips around the layer are not in its space.
    /// </para>
    /// <para>
    /// For content that only moves, record it at the same place each time and change this matrix. Then <see cref="RedrawHistory"/> finds the pixels of the
    /// layer before and after, and does not have to compare what is in it.
    /// </para>
    /// </remarks>
    /// <param name="options">How it is drawn.</param>
    /// <param name="transform">The matrix from the space of the layer to the one of the picture. With one that is not finite, nothing of the layer is drawn.</param>
    /// <returns>What ends the layer when it is disposed.</returns>
    /// <exception cref="ArgumentException">
    /// The options have a <see cref="LayerOptions.Filter"/> and a short form of one, or a <see cref="LayerOptions.BackdropFilter"/> without a
    /// <see cref="LayerOptions.BackdropArea"/>.
    /// </exception>
    public RecordingScope Layer(in LayerOptions options, in Matrix3x2F64 transform) => Layer(options, [], transform);

    /// <summary>Starts a layer with a space of its own, whose filters get other numbers.</summary>
    /// <remarks>
    /// The numbers of the filters are in the space of the layer, as its shapes. The recorder copies the changes. If several ones are for the same step, the last
    /// one counts. A step that is in the <see cref="LayerOptions.Filter"/> and in the <see cref="LayerOptions.BackdropFilter"/> changes in both.
    /// </remarks>
    /// <param name="options">How it is drawn.</param>
    /// <param name="changes">The new numbers of some steps. The others keep their own ones.</param>
    /// <param name="transform">The matrix from the space of the layer to the one of the picture. With one that is not finite, nothing of the layer is drawn.</param>
    /// <returns>What ends the layer when it is disposed.</returns>
    /// <exception cref="ArgumentException">
    /// A change is for a step that no filter of the layer has, or the options have a <see cref="LayerOptions.Filter"/> and a short form of one, or a
    /// <see cref="LayerOptions.BackdropFilter"/> without a <see cref="LayerOptions.BackdropArea"/>.
    /// </exception>
    public RecordingScope Layer(in LayerOptions options, ReadOnlySpan<FilterChange> changes, in Matrix3x2F64 transform)
    {
        var (mode, opacity) = GetModeToDraw(options.BlendMode, (float)Math.Min(options.Opacity, 1));
        var areaBelow = options.BackdropFilter is null ? default : options.BackdropArea.GetValueOrDefault();
        var data = GetDataCounts();
        if (!TryAddFilter(options, changes, out var filter, out var filterBelow))
        {
            opacity = 0;
        }
        if (opacity > 0 && filterBelow.HasGraph && !GetFilledBounds(filterBelow, s_farthest).IsEmpty)
        {
            // It is not in the layer, so it also stays if this one is empty.
            AddTransparent(transform.TransformBounds(areaBelow.Rect));
            data = data with { Numbers = _numbers.Count };
        }
        var style = new PictureLayerStyle(options.IsSeamless, mode, _effects, filter) { BlendSpace = options.BlendSpace };
        var effects = options.IsCutOnce || options.Filter == LayerFilter.Source || options.BackdropFilter == LayerFilter.Source ? PictureEffects.IsCutOnce : PictureEffects.None;
        effects |= options is { IsOpenToBackdrops: true, Opacity: >= 1, Filter: null, BackdropFilter: null } ? PictureEffects.IsOpen : PictureEffects.None;
        var fillsEmpty = filter.Matrix > 0 && options.ColorMatrix is { FillsEmpty: true };
        var clipReach = default(ClipReach);
        var canBeEndless = fillsEmpty;
        if (filter.HasGraph)
        {
            GetNumbersOfGraph(filter, out var graph);
            clipReach = graph.ClipReach;
            effects |= graph.Blurs ? PictureEffects.HasSlowChanges : PictureEffects.None;
            fillsEmpty = !GetFilledBounds(filter, s_farthest).IsEmpty;
            canBeEndless = fillsEmpty || graph.CanBeEndless;
        }
        var area = canBeEndless && transform.TryInvert(out var toLayer) ? RectF64.Intersect(toLayer.TransformBounds(GetClipBounds()), s_farthest) : default; // Of the clips around the layer
        _openLayers.Add(new()
        {
            Layer = _layer, Opacity = opacity, Style = style, Transform = transform, Command = _commands.Count, FirstClip = _firstClip, Clip = _clip,
            Bounds = _bounds, GlyphBounds = _glyphBounds, ClipReach = _clipReach, Everything = area, Data = data,
        });
        _commands.Add(default);
        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (++_lastLayer, _clips.Count, 0, default, default, clipReach, effects);
        if (filterBelow.HasGraph)
        {
            AddBackdropOfLayer(areaBelow, filterBelow);
        }
        if (fillsEmpty)
        {
            AddTransparent(filter.HasGraph ? GetFilledBounds(filter, area) : area);
        }
        return new(this, _recording, _layer, 0);
    }

    /// <summary>
    /// Starts a scope without anti-aliasing: each pixel of a shape has its whole color or nothing of it. This is <c>shape-rendering: crispEdges</c> of SVG.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The middle of a pixel decides. If it is on an edge, the pixel belongs to the shape at the left of the edge or above it. So two shapes with a common edge
    /// cover each pixel once, without a gap and without a mixed color. A filled shape that is so thin that no middle is in it is not drawn.
    /// The pen of a stroke is at least one pixel wide. A widened corner or cap stops at the pixel bounds of the recorded stroke.
    /// If the pen needs widening in only one direction, dashes and gaps can get longer in that direction.
    /// </para>
    /// <para>
    /// This counts for the shapes, strokes, images and clips that are recorded in the scope, also in its layers, and for the edges of a backdrop, of an inner
    /// shadow and of a shadow without a blur. Text, a blur and a finished <see cref="Picture"/> stay as they are, and so do the clips around the scope. So a clip
    /// with sharp edges can cut something smooth: record this as a picture, and draw it in the clip. A shape that does not touch a clip around the scope is not
    /// drawn, also if both have a part of the same pixel.
    /// </para>
    /// <para>
    /// In a plane, the renderer draws sharp shapes before it filters the page for perspective.
    /// </para>
    /// <para>
    /// Rectangles, images and lines that are horizontal or vertical cost less than without it. A renderer makes the tiles of all other shapes in each frame.
    /// </para>
    /// </remarks>
    /// <returns>What ends the scope when it is disposed.</returns>
    /// <example>
    /// A grid whose lines all have the same width and the same color:
    /// <code>
    /// using (recorder.SharpEdges())
    /// {
    ///     for (var x = 0.0; x &lt; 100; x += 12.3)
    ///     {
    ///         recorder.StrokeLine(new(x, 0), new(x, 100), new Stroke(1), Colors.Gray);
    ///     }
    /// }
    /// </code>
    /// </example>
    public RecordingScope SharpEdges() => SharpEdges(Matrix3x2F64.Identity);

    /// <summary>Starts a scope with sharp edges and a matrix of its own.</summary>
    /// <inheritdoc cref="SharpEdges()" path="/remarks" />
    /// <param name="transform">The matrix from the space of the scope to the one around it.</param>
    /// <returns>What ends the scope when it is disposed.</returns>
    public RecordingScope SharpEdges(in Matrix3x2F64 transform)
    {
        var scope = Layer(default, transform);
        ref var layer = ref _openLayers.UnsafeGetRefAt(_openLayers.Count - 1);
        layer.Style = layer.Style with { HasSharpEdges = true };
        return scope;
    }

    /// <summary>Changes the innermost open layer. The painting of a glyph only says at the end of a group how it is drawn.</summary>
    /// <param name="mode">How the finished layer is mixed with what is below it.</param>
    /// <param name="isCutOnce">Whether it stays a layer in any case, so that the clips around it cut the finished picture.</param>
    internal void ChangeLayer(BlendMode mode, bool isCutOnce)
    {
        ref var layer = ref _openLayers.UnsafeGetRefAt(_openLayers.Count - 1);
        (mode, layer.Opacity) = GetModeToDraw(mode, layer.Opacity);
        layer.Style = layer.Style with { BlendMode = mode };
        _effects |= isCutOnce ? PictureEffects.IsCutOnce : PictureEffects.None;
    }

    // Adds what changes the layer, and what is below it. Returns whether something of the layer can be seen through it.
    private bool TryAddFilter(in LayerOptions options, ReadOnlySpan<FilterChange> changes, out PictureLayerFilter filter, out PictureLayerFilter filterBelow)
    {
        if (options.Filter is not null || options.BackdropFilter is not null || changes.Length > 0)
        {
            return TryAddGraphs(options, changes, out filter, out filterBelow);
        }
        filterBelow = default;
        return TryAddShortFilter(options, out filter);
    }

    private bool TryAddShortFilter(in LayerOptions options, out PictureLayerFilter filter)
    {
        filter = default;
        if (!double.IsFinite(options.Blur) || options.ColorMatrix is { IsFinite: false } || options.TintColor is { IsFinite: false } or { A: < Paint.MinAlpha })
        {
            return false;
        }
        var color = options.TintColor is { A: > 1 } tint ? tint.WithAlpha(1) : options.TintColor;
        var deviation = Math.Max(options.Blur, 0) * 0.5;
        filter = new(deviation, AddColorMatrix(options.ColorMatrix), color)
        {
            IsLuminanceMask = options.IsLuminanceMask,
            BlurQuality = deviation > 0 ? options.BlurQuality : null,
        };
        return true;
    }

    // Returns the index of its first number and 1, or 0 if it changes nothing.
    private int AddColorMatrix(ColorMatrix? matrix)
    {
        if (matrix is not { } value || value == ColorMatrix.Identity)
        {
            return 0;
        }
        Span<double> numbers = stackalloc double[ColorMatrix.Length];
        value.CopyTo(numbers);
        return AddNumbers(numbers) + 1;
    }

    // With Destination, only what is below the layer stays. A mode that does not exist counts as SourceOver.
    private static (BlendMode Mode, float Opacity) GetModeToDraw(BlendMode mode, float opacity) => mode switch
    {
        BlendMode.Destination => (BlendMode.SourceOver, 0),
        > BlendMode.SourceOver and <= BlendMode.Luminosity => (mode, opacity),
        _ => (BlendMode.SourceOver, opacity),
    };

    // Ends a clip, layer or mark. The scopes in it end with it.
    internal void End(long recording, int layer, int clip)
    {
        if (clip < 0)
        {
            EndMark(recording, ~clip);
            return;
        }
        if (recording != _recording)
        {
            return;
        }

        // How many layers are around the scope, if it is still open.
        var count = _openLayers.Count;
        var (openLayer, first, openClip) = (_layer, _firstClip, _clip);
        while (openLayer != layer)
        {
            if (count == 0)
            {
                return;
            }
            ref readonly var open = ref _openLayers.UnsafeGetRefAt(--count);
            (openLayer, first, openClip) = (open.Layer, open.FirstClip, open.Clip);
        }
        if (clip == 0)
        {
            count--;
        }
        while (openClip != clip && clip != 0)
        {
            if (openClip == 0)
            {
                return;
            }
            openClip = _clips[first + openClip - 1].Parent;
        }

        EndLayers(count);
        if (clip != 0)
        {
            _marks?.EndInside(_openLayers.Count, clip, _commands.AsSpan());
            _clip = _clips[first + clip - 1].Parent;
        }
    }

    private void EndLayers(int count)
    {
        while (_openLayers.Count > count)
        {
            _marks?.EndInside(_openLayers.Count, 0, _commands.AsSpan());
            EndLayer();
        }
    }

    private void EndLayer()
    {
        var open = _openLayers.RemoveLast();
        if (open.Plane > 0)
        {
            EndPlane(open);
            _marks?.EndLayer(_openLayers.Count, open.Command, _commands.Count > open.Command ? _layers.Layers.Count : 0);
            return;
        }
        if (open.Plane < 0)
        {
            EndSpace(open);
            _marks?.EndLayer(_openLayers.Count, open.Command, _commands.Count > open.Command ? _layers.Layers.Count : 0, hasClips: false);
            return;
        }
        if (!open.Everything.IsEmpty && open.Style.Filter.HasGraph)
        {
            AddTransparentAround(open);
        }
        if ((_effects & PictureEffects.HasBackdrop) == 0 || open.Style.BlendMode != BlendMode.SourceOver || open.Style.Filter != default)
        {
            _effects &= ~PictureEffects.IsOpen; // It changes nothing, or a backdrop in it only sees the layer
        }
        var (firstClip, content, clipReach, style) = (_firstClip, OuterBounds, GetClipReach(_firstClip), open.Style with { Effects = _effects });
        var (bounds, outerBounds) = (GetFilteredBounds(open, _bounds), GetFilteredBounds(open, content));
        (_layer, _firstClip, _clip, _bounds, _glyphBounds, _clipReach, _effects) = (open.Layer, open.FirstClip, open.Clip, open.Bounds, open.GlyphBounds, open.ClipReach, open.Style.Effects);

        // A command that is alone gets the opacity itself, and keeps the clips that it has in the layer.
        var commands = _commands.AsSpan()[(open.Command + 1)..];
        var clips = _clips.AsSpan()[firstClip..];
        var isOneShape = !style.HasSharpEdges && style.Filter == default && commands is [{ CanHaveOpacityOfLayer: true }];
        if (isOneShape && !MixesColors(commands[0]))
        {
            style = style with { BlendSpace = null };
        }
        var isAlone = isOneShape && style.BlendMode == BlendMode.SourceOver && style.BlendSpace is null;
        var hasContent = open.Opacity >= Paint.MinAlpha && commands.Length > 0 && style.BlendMode != BlendMode.Clear
            && (!isAlone || commands[0].Opacity * open.Opacity >= Paint.MinAlpha)
            && (TryAddGlyphBounds(open.Transform.TransformBounds(bounds), open.Transform.TransformBounds(outerBounds))
                || (style.HasSharpEdges && CanReachOut(style.Effects, open.Transform)));
        if (hasContent)
        {
            var hasBackdrop = commands[0].Kind == PictureCommandKind.BackdropOfLayer;
            _effects |= style.OuterEffects | (hasBackdrop ? GetEffectsOfBackdrop(commands[0], style.Filter) : PictureEffects.None);
            _clipReach = ClipReach.Union(_clipReach, clipReach.Transform(open.Transform));
            if (style.Filter.HasGraph)
            {
                GetNumbersOfGraph(style.Filter, out var graph);
                _effects |= (graph.LeavesBounds ? PictureEffects.LeavesBounds : PictureEffects.None) | (graph.EffectsOfPictures & (PictureEffects.HasBlurredBackdrop | PictureEffects.HasPlanes | PictureEffects.HasLimits));
                SetOuterBounds(style.Filter, outerBounds);
            }
            if (isAlone)
            {
                commands[0] = commands[0].MultiplyOpacity(open.Opacity);
                if (!PictureClip.CanHide(commands[0].Clip, clips))
                {
                    commands[0] = commands[0].WithClip(0);
                    clips = [];
                    _clips.UnsafeSetCount(firstClip);
                }
                if (!open.Transform.IsIdentity)
                {
                    MoveContent(commands, clips, open.Transform);
                }
            }
            if (isAlone || (open.Opacity >= 1 && style.ChangesNothing && (hasBackdrop || open.Transform.IsIdentity)))
            {
                if (hasBackdrop)
                {
                    commands[0] = commands[0].WithKind(PictureCommandKind.Backdrop);
                    if (!open.Transform.IsIdentity)
                    {
                        MoveContent(commands, clips, open.Transform);
                    }
                }
                _marks?.FoldLayer(_openLayers.Count, _clip, firstClip - _firstClip, !clips.IsEmpty);
                RemoveLayer(open.Command, firstClip);
                return;
            }
        }
        else
        {
            _effects |= open.Opacity >= Paint.MinAlpha ? style.Effects & PictureEffects.LacksPicture : PictureEffects.None;
            commands = [];
            clips = [];
            // Only the blend mode can still change pixels. Discarded draws have no effects to compare.
            style = style with { Filter = default, Effects = PictureEffects.None, BlendSpace = null };
            RemoveData(open.Data);
        }

        _commands.UnsafeSetCount(open.Command);
        if (hasContent || CanReachOut(style.BlendMode.GetEffects(), open.Transform))
        {
            _commands.Add(new(_layers.Add(hasContent ? content : default, commands, clips, hasContent ? clipReach : default, style), hasContent ? open.Opacity : 1, hasContent ? AddTransform(open.Transform) : 0, _clip));
            _depth = Math.Max(_depth, 1);
            _effects |= style.BlendMode.GetEffects();
        }
        _marks?.EndLayer(_openLayers.Count, open.Command, hasContent ? _layers.Layers.Count : 0);
        _clips.UnsafeSetCount(firstClip);
    }

    // Gets whether the pixels of a shape depend on the space in which it is drawn. Where a gradient repeats within a pixel, this one gets the mean of its colors.
    private bool MixesColors(in PictureCommand shape)
        => shape.HasSource && _objects.UnsafeGetRefAt(shape.Source) is Gradient { Spread: not GradientSpread.Pad } and not SweepGradient;

    private PicturePaths CopiedPaths => _layers.Paths!;

    private PictureRuns CopiedRuns => _layers.Runs!;

    private DataCounts GetDataCounts() => new(
        _numbers.Count, _transforms.Count, _strokes.Count, _objects.Count, CopiedPaths.Count, CopiedRuns.Count, _source, _layers.Layers.Count, _layers.PlanesCount, _layers.SpacesCount, _depth, _hasImages,
        _hasLiveImages);

    // Forgets what only the commands of a layer needed that is not drawn. So it keeps no image alive, and no later picture is too deep because of it.
    private void RemoveData(in DataCounts counts)
    {
        _numbers.UnsafeSetCount(counts.Numbers);
        _transforms.UnsafeSetCount(counts.Transforms);
        _strokes.AsSpan()[counts.Strokes..].Clear(); // Their dashes are an array
        _strokes.UnsafeSetCount(counts.Strokes);
        _objects.AsSpan()[counts.Objects..].Clear();
        _objects.UnsafeSetCount(counts.Objects);
        CopiedPaths.RemoveFrom(counts.Paths);
        CopiedRuns.RemoveFrom(counts.Runs);
        (_source, _depth, _hasImages, _hasLiveImages) = (counts.Source, counts.Depth, counts.HasImages, counts.HasLiveImages);
        _layers.RemoveFrom(counts.Layers, counts.Planes, counts.Spaces);
    }

    // Moves the content of a layer from its space to the one around it.
    private void MoveContent(Span<PictureCommand> commands, Span<PictureClip> clips, in Matrix3x2F64 transform)
    {
        foreach (ref var command in commands)
        {
            command = command.WithTransform(Move(command.Transform, transform));
        }
        foreach (ref var clip in clips)
        {
            var bounds = clip.Bounds.IsFinite ? transform.TransformBounds(clip.Bounds) : s_everything;
            if (clip.ShapeKind == PictureCommandKind.Paths)
            {
                // Each of its shapes has a matrix of its own, the last one of the numbers.
                var numbers = _numbers.AsSpan()[clip.Shape..];
                for (var i = 1; i <= (int)numbers[0]; i++)
                {
                    numbers[i * 4] = Move((int)numbers[i * 4], transform);
                }
            }
            clip = clip.WithTransform(clip.ShapeKind == PictureCommandKind.Paths ? 0 : Move(clip.Transform, transform), clip.Bounds.IsEmpty ? default : bounds);
        }

        int Move(int index, in Matrix3x2F64 transform) => AddTransform(index == 0 ? transform : _transforms[index - 1] * transform);
    }

    // Moves the commands and the clips of the last layer to what is around it.
    private void RemoveLayer(int layer, int firstClip)
    {
        var (added, outerBounds) = (firstClip - _firstClip, GetClipBounds());
        foreach (ref var clip in _clips.AsSpan()[firstClip..])
        {
            clip = clip.WithParent(GetClip(clip.Parent, _clip), RectF64.Intersect(clip.Bounds, outerBounds));
        }
        var commands = _commands.AsSpan()[layer..];
        for (var i = 1; i < commands.Length; i++)
        {
            commands[i - 1] = commands[i].WithClip(GetClip(commands[i].Clip, _clip));
        }
        _commands.UnsafeSetCount(_commands.Count - 1);

        int GetClip(int clip, int outerClip) => clip == 0 ? outerClip : clip + added;
    }

    // Whether something without bounds can change a pixel.
    private bool CanReachOut(PictureEffects effects, in Matrix3x2F64 transform) => (effects & PictureEffects.ReachesOut) != 0 && transform.IsFinite && !GetClipBounds().IsEmpty;

    // Whether the open layers change a pixel although nothing is in them. A layer inside of the first one only changes what this one has, if it is a group.
    private bool HasOpenLayerThatReachesOut()
    {
        foreach (ref readonly var layer in _openLayers.AsSpan())
        {
            if (!layer.Transform.IsFinite || (layer.Clip != 0 && _clips[layer.FirstClip + layer.Clip - 1].Bounds.IsEmpty))
            {
                return false;
            }
            if (!layer.Style.HasSharpEdges)
            {
                return layer.Style.BlendMode.ReachesOut();
            }
        }
        return false;
    }

    // What was recorded if all layers ended here. They stay open: they only end in a copy, and by the same code. So the pixels are the same as later.
    private PictureContent GetContentWithOpenLayers() => GetEnded(withMarks: false).Content;

    // Renderers need no marks.
    private PictureRecorder GetEnded(bool withMarks)
    {
        _ended ??= new();
        _ended.Set(this);
        if (withMarks && _marks is { IsEmpty: false } marks)
        {
            (_ended._marks ??= new()).Set(marks);
        }
        _ended.EndLayers(0);
        _ended._marks?.End(0, _ended._commands.AsSpan());
        return _ended;
    }

    private void Set(PictureRecorder other)
    {
        Clear();
        PictureLayers.Append(ref _commands, other._commands.AsSpan());
        PictureLayers.Append(ref _numbers, other._numbers.AsSpan());
        PictureLayers.Append(ref _transforms, other._transforms.AsSpan());
        PictureLayers.Append(ref _clips, other._clips.AsSpan());
        PictureLayers.Append(ref _strokes, other._strokes.AsSpan());
        PictureLayers.Append(ref _objects, other._objects.AsSpan());
        PictureLayers.Append(ref _openLayers, other._openLayers.AsSpan());
        PictureLayers.Append(ref _openPlanes, other._openPlanes.AsSpan());
        PictureLayers.Append(ref _openSpaces, other._openSpaces.AsSpan());
        PictureLayers.Append(ref _openSpaceChildren, other._openSpaceChildren.AsSpan());
        PictureLayers.Append(ref _openSpaceRunClips, other._openSpaceRunClips.AsSpan());
        _layers.Append(other._layers);
        (_bounds, _glyphBounds, _clipReach, _effects, _depth) = (other._bounds, other._glyphBounds, other._clipReach, other._effects, other._depth);
        (_hasImages, _hasLiveImages) = (other._hasImages, other._hasLiveImages);
        (_layer, _firstClip, _clip, _source) = (other._layer, other._firstClip, other._clip, other._source);
    }

    // The bounds with the ones of all open layers.
    private RectF64 GetBoundsWithOpenLayers()
    {
        var bounds = _bounds;
        for (var i = _openLayers.Count - 1; i >= 0; i--)
        {
            ref readonly var open = ref _openLayers.UnsafeGetRefAt(i);
            if (open.Plane < 0)
            {
                var spaceBounds = _openSpaces[-open.Plane - 1].SpaceBounds;
                bounds = bounds.IsEmpty ? spaceBounds : spaceBounds.IsEmpty ? bounds : RectF64.Union(spaceBounds, bounds);
                bounds = bounds.IsEmpty ? default : open.Transform.TransformBounds(bounds);
            }
            else
            {
                bounds = bounds.IsEmpty
                    ? default
                    : open.Plane > 0
                        ? PlaneMath.GetProjectedBounds(bounds, GetProjection(_openPlanes[open.Plane - 1].Transform, open.Transform), s_farthest)
                        : open.Transform.TransformBounds(GetFilteredBounds(open, bounds));
            }
            bounds = bounds.IsFinite ? bounds : default; // At its end, nothing of the layer is drawn
            bounds = RectF64.Union(open.Bounds, open.Clip == 0 ? bounds : RectF64.Intersect(bounds, _clips[open.FirstClip + open.Clip - 1].Bounds));
        }
        return bounds;
    }

    // How much of each kind there is in the recorder, and what this means for the picture.
    private readonly record struct DataCounts(
        int Numbers, int Transforms, int Strokes, int Objects, int Paths, int Runs, int Source, int Layers, int Planes, int Spaces, int Depth, bool HasImages, bool HasLiveImages);

    private struct OpenLayer
    {
        public float Opacity;

        /// <summary>How it is drawn. The effects are the ones of what was recorded around it until now.</summary>
        public PictureLayerStyle Style;

        /// <summary>From its space to the one of what is around it.</summary>
        public Matrix3x2F64 Transform;

        /// <summary>The place of its own command. The ones in it follow.</summary>
        public int Command;

        /// <summary>The layer around it, where its clips begin, and the clip around this one there.</summary>
        public int Layer;
        public int FirstClip;
        public int Clip;

        /// <summary>1-based index into <see cref="_openPlanes"/> if a plane, negative 1-based index into <see cref="_openSpaces"/> if a space, or 0 for a layer.</summary>
        public int Plane;

        /// <summary>The bounds of what was recorded around it.</summary>
        public RectF64 Bounds;
        public RectF64 GlyphBounds;
        public ClipReach ClipReach;

        /// <summary>If its filter can give a color to pixels at any distance, all that can be seen of them, in its space.</summary>
        public RectF64 Everything;

        /// <summary>What the recorder had before the layer began.</summary>
        public DataCounts Data;
    }
}
