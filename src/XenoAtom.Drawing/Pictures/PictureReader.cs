// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Reads a finished picture in drawing order, without allocating. Start with <see cref="Picture.Read"/>.</summary>
/// <remarks>
/// <para>Each item is one operation of the recorder. Each scope has a matching end. A folded layer can give just a shape with its opacity.
/// References to other pictures stay references. Read each of them separately if needed.</para>
/// <para>Call <see cref="MoveNext"/> before reading an item. A default reader is empty. Reading a property of the wrong kind throws
/// <see cref="InvalidOperationException"/>.</para>
/// </remarks>
public ref partial struct PictureReader
{
    private PictureContent _content;
    private ReadOnlySpan<PictureMark> _marks;
    private PictureItemKind _kind;
    private int _index;
    private int _clip;
    private int _targetClip;
    private int _closeTo;
    private ClipRuns _runs;
    private int _run;
    private int _runsLeft;
    private int _layer; // Index plus one, or zero in the picture itself
    private PictureSpace _space;
    private int _childEnd;
    private bool _flatRun;
    private bool _separator;
    private int _depth;
    private int _saved;
    private int _rootIndex;
    private Positions _parents;

    internal PictureReader(Picture picture)
    {
        _content = picture.Content;
        _marks = picture.Marks;
    }

    /// <summary>Gets the kind of this item, or <see cref="PictureItemKind.None"/> before the first or after the last.</summary>
    public readonly PictureItemKind Kind => _kind;

    /// <summary>Gets whether an application that does not know this kind can ignore the item without changing any pixel.</summary>
    public readonly bool CanSkip => _kind is PictureItemKind.Mark or PictureItemKind.EndMark;

    /// <summary>Gets the caller's identifier at either end of a mark.</summary>
    /// <exception cref="InvalidOperationException">The item is not a mark boundary.</exception>
    public readonly int MarkId => _kind is PictureItemKind.Mark or PictureItemKind.EndMark ? _marks[0].Id : throw InvalidItem();

    private readonly bool AtMark => !_marks.IsEmpty && _marks[0].Layer == _layer && _marks[0].Command == _index;

    /// <summary>Moves to the next item, including the ends of scopes.</summary>
    /// <returns>Whether there is an item to read.</returns>
    public bool MoveNext()
    {
        switch (_kind)
        {
            case PictureItemKind.Mark or PictureItemKind.EndMark:
                _marks = _marks[1..];
                break;
            case PictureItemKind.Layer when Command.Kind == PictureCommandKind.Backdrop:
                // A layer with only a backdrop left in place.
                _kind = PictureItemKind.EndLayer;
                return true;
            case PictureItemKind.Plane when _separator:
                _kind = PictureItemKind.EndPlane;
                return true;
            case PictureItemKind.EndPlane when _separator:
                _separator = false;
                break;
            case PictureItemKind.Layer when Command.Kind == PictureCommandKind.Plane:
                // A folded layer left this plane in a flat run. Without the layer it would cross the other planes.
                _kind = PictureItemKind.Plane;
                return true;
            case PictureItemKind.EndPlane when _space.ChildCount != 0 && _flatRun:
                _kind = PictureItemKind.EndLayer;
                return true;
            case PictureItemKind.Layer or PictureItemKind.SharpEdges or PictureItemKind.Plane or PictureItemKind.Space:
                Enter();
                break;
            case PictureItemKind.EndClip when _clip == 0 && _space.ChildCount != 0 && _index == _childEnd:
                break; // The previous child's clips are closed. Select the next child's clips.
            case PictureItemKind.ClipRect or PictureItemKind.ClipRoundedRect or PictureItemKind.ClipPath or PictureItemKind.ClipUnion or PictureItemKind.EndClip:
                return ReadNext();
            case PictureItemKind.None:
                break;
            default:
                _index++;
                break;
        }

        while (_index < _content.Commands.Length)
        {
            if (_space.ChildCount != 0 && _index >= _childEnd)
            {
                if (_clip != 0)
                {
                    PlanClips(0);
                    return ReadNext();
                }
                if (!SelectChild(out _separator, out var next))
                {
                    if (AtMark)
                    {
                        if (!SkipEmptyMark(next))
                        {
                            break;
                        }
                        continue;
                    }
                    // A run without bounds has no child. Skip its marks too. Descendants close
                    // before their parent, so their layer numbers are smaller.
                    var skipped = LayerNumber(_content, Command);
                    while (!_marks.IsEmpty && _marks[0].Layer > 0 && _marks[0].Layer <= skipped)
                    {
                        _marks = _marks[1..];
                    }
                    _index++;
                    continue;
                }
                if (_separator)
                {
                    _kind = PictureItemKind.Plane;
                    return true;
                }
            }
            // A filter can add transparent rectangles for its bounds. A layer gives its own backdrop with its options.
            if (AtMark || Command is not ({ Kind: PictureCommandKind.BackdropOfLayer } or { Kind: PictureCommandKind.Rect, Opacity: 0 }))
            {
                break;
            }
            _index++;
        }

        var target = 0;
        if (AtMark)
        {
            target = _marks[0].Clip;
        }
        else if (_index < _content.Commands.Length)
        {
            target = Command.Clip;
            if (Command.Kind == PictureCommandKind.Backdrop || (Command.Kind == PictureCommandKind.Shadow && IsInnerShadow))
            {
                target = _content.GetClip(target).Parent; // The recorder adds this clip itself
            }
        }
        if (_clip != target)
        {
            PlanClips(target);
        }
        return ReadNext();
    }

    // Parents have smaller indices. Climb the greater index until the two chains meet. Keep the last runs
    // of adjacent indices so that we can open them in reverse order, each run read forwards.
    private void PlanClips(int target)
    {
        _targetClip = target;
        var count = 0;
        _closeTo = _clip;
        while (_closeTo != target)
        {
            if (_closeTo > target)
            {
                _closeTo = _content.GetClip(_closeTo).Parent;
            }
            else
            {
                if (count != 0 && _runs[_run].First - 1 == target)
                {
                    _runs[_run].First = target;
                }
                else
                {
                    _run = count++ & (PositionCount - 1);
                    _runs[_run] = (target, target);
                }
                target = _content.GetClip(target).Parent;
            }
        }
        _runsLeft = Math.Min(PositionCount, count);
    }

    private bool ReadNext()
    {
        if (_clip != _closeTo)
        {
            _clip = Clip.Parent;
            _kind = PictureItemKind.EndClip;
            return true;
        }
        if (_runsLeft != 0)
        {
            ref var run = ref _runs[_run];
            _closeTo = _clip = run.First++;
            if (_clip == run.Last)
            {
                _run = (_run - 1) & (PositionCount - 1);
                if (--_runsLeft == 0 && _clip != _targetClip)
                {
                    PlanClips(_targetClip);
                }
            }
            _kind = Clip.ShapeKind switch
            {
                PictureCommandKind.Rect => PictureItemKind.ClipRect,
                PictureCommandKind.UniformRoundedRect or PictureCommandKind.RoundedRect => PictureItemKind.ClipRoundedRect,
                PictureCommandKind.Path => PictureItemKind.ClipPath,
                PictureCommandKind.Paths => PictureItemKind.ClipUnion,
                _ => throw InvalidItem(),
            };
            return true;
        }
        if (AtMark)
        {
            _kind = _marks[0].IsEnd ? PictureItemKind.EndMark : PictureItemKind.Mark;
            return true;
        }
        if (_index == _content.Commands.Length)
        {
            if (_depth == 0)
            {
                _kind = PictureItemKind.None;
                return false;
            }
            Leave();
            return true;
        }
        _kind = Command.Kind switch
        {
            PictureCommandKind.Rect => Command.Stroke == 0 ? PictureItemKind.FillRect : PictureItemKind.StrokeRect,
            PictureCommandKind.UniformRoundedRect or PictureCommandKind.RoundedRect
                => Command.Stroke == 0 ? PictureItemKind.FillRoundedRect : PictureItemKind.StrokeRoundedRect,
            PictureCommandKind.Ellipse => Command.Stroke == 0 ? PictureItemKind.FillEllipse : PictureItemKind.StrokeEllipse,
            PictureCommandKind.Line => PictureItemKind.StrokeLine,
            PictureCommandKind.Path => Command.Stroke == 0 ? PictureItemKind.Fill : PictureItemKind.Stroke,
            PictureCommandKind.Picture => PictureItemKind.Picture,
            PictureCommandKind.Glyphs => PictureItemKind.Glyphs,
            PictureCommandKind.Image or PictureCommandKind.ImageInParts => PictureItemKind.Image,
            PictureCommandKind.Shadow => PictureItemKind.Shadow,
            PictureCommandKind.Backdrop => _content.GetBackdrop(Command.Shape).HasGraph ? PictureItemKind.Layer : PictureItemKind.Backdrop,
            PictureCommandKind.Layer => _content.GetLayer(Command).Style.HasSharpEdges ? PictureItemKind.SharpEdges : PictureItemKind.Layer,
            PictureCommandKind.Plane => _space.ChildCount != 0 && _flatRun ? PictureItemKind.Layer : PictureItemKind.Plane,
            PictureCommandKind.Space => PictureItemKind.Space,
            _ => throw InvalidItem(),
        };
        return true;
    }

    private void Enter()
    {
        if (_depth == 0)
        {
            _rootIndex = _index; // Many deep trees can follow one another in a picture.
        }
        // Keep the innermost returns. Many siblings can share a parent at any depth.
        _parents[_depth & (PositionCount - 1)] = (_layer, _index);
        _saved = Math.Min(PositionCount, _saved + 1);
        _depth++;
        _space = Command.Kind == PictureCommandKind.Space ? _content.GetSpace(Command) : default;
        _childEnd = 0;
        _layer = LayerNumber(_content, Command);
        _content = GetContent(_layer);
        _index = _clip = _closeTo = 0;
    }

    private void Leave()
    {
        --_depth;
        if (_saved != 0)
        {
            _saved--;
            (_layer, _index) = _parents[_depth & (PositionCount - 1)];
        }
        else
        {
            (_layer, _index) = _depth == 0 ? (0, _rootIndex) : FindParent();
        }
        _content = GetContent(_layer);
        _space = FindSpace(_layer);
        if (_space.ChildCount != 0)
        {
            SelectChild(out _, out _);
        }
        _clip = _closeTo = Command.Clip;
        _kind = Command.Kind switch
        {
            PictureCommandKind.Plane => PictureItemKind.EndPlane,
            PictureCommandKind.Space => PictureItemKind.EndSpace,
            _ => _content.GetLayer(Command).Style.HasSharpEdges ? PictureItemKind.EndSharpEdges : PictureItemKind.EndLayer,
        };
    }

    // Both spaces and their backing layers are appended when they close. Find the enclosing space
    // on return from a child without growing the stack of positions for ordinary pictures.
    private readonly PictureSpace FindSpace(int layer)
    {
        if (layer == 0 || _content.Layers?.Planes is not { SpacesCount: > 0 } planes)
        {
            return default;
        }
        var spaces = planes.Spaces.AsSpan();
        var index = spaces.BinarySearch(new SpaceLayer(layer - 1));
        return index < 0 ? default : spaces[index];
    }

    // Command indices and marks count from the start of the whole space. Clip indices count
    // from the start of a flat run, or from the shared clips of the explicit planes.
    private bool SelectChild(out bool separator, out int next)
    {
        separator = false;
        next = _content.Commands.Length;
        var children = _content.GetSpaceChildren(_space);
        var index = children.BinarySearch(new ChildCommand(_index));
        if (index < 0)
        {
            if (~index < children.Length)
            {
                next = children[~index].FirstCommand;
            }
            return false;
        }
        ref readonly var child = ref children[index];
        _flatRun = !child.IsExplicitPlane;
        // Even a discarded plane ends a run. Replaying an empty plane keeps the two runs isolated.
        separator = _flatRun && index > 0 && !children[index - 1].IsExplicitPlane;
        _childEnd = child.FirstCommand + child.CommandCount;
        var content = _content.GetContent(_content.GetSpaceLayer(_space));
        _content = child.IsExplicitPlane ? content : content with { Clips = content.GetSpaceChildContent(_space, child).Clips };
        return true;
    }

    // A mark starting in a discarded run only survives if it extends into the next child.
    private bool SkipEmptyMark(int next)
    {
        if (!_marks[0].IsEnd)
        {
            var depth = 1;
            for (var i = 1; i < _marks.Length; i++)
            {
                ref readonly var mark = ref _marks[i];
                if (mark.Layer != _layer)
                {
                    continue;
                }
                if (mark.Command > next)
                {
                    break;
                }
                depth += mark.IsEnd ? -1 : 1;
                if (depth == 0)
                {
                    _marks = _marks[(i + 1)..];
                    return true;
                }
            }
        }
        return false;
    }

    private readonly struct SpaceLayer(int index) : IComparable<PictureSpace>
    {
        public int CompareTo(PictureSpace space) => index.CompareTo(space.LayerIndex);
    }

    private readonly struct ChildCommand(int index) : IComparable<PictureSpaceChild>
    {
        public int CompareTo(PictureSpaceChild child)
            => index < child.FirstCommand ? -1 : index < child.FirstCommand + child.CommandCount ? 0 : 1;
    }

    private readonly PictureContent GetContent(int layer)
        => layer == 0 ? _content.Owner!.Content : _content.GetContent(_content.Layers!.Layers.UnsafeGetRefAt(layer - 1));

    private static int LayerNumber(in PictureContent content, in PictureCommand command) => command.Kind switch
    {
        PictureCommandKind.Layer => command.Shape + 1,
        PictureCommandKind.Plane => content.GetPlane(command).LayerIndex + 1,
        PictureCommandKind.Space => content.GetSpace(command).LayerIndex + 1,
        _ => 0,
    };

    // Layers are stored as they close. Beyond the inline stack the parent is among the later layers,
    // usually the very next one. This also handles pictures deeper than a renderer can draw.
    private readonly (int Layer, int Index) FindParent()
    {
        var count = _content.Layers!.Layers.Count;
        for (var layer = _layer + 1; layer <= count; layer++)
        {
            var parent = GetContent(layer);
            for (var i = 0; i < parent.Commands.Length; i++)
            {
                if (LayerNumber(parent, parent.Commands[i]) == _layer)
                {
                    return (layer, i);
                }
            }
        }
        throw InvalidItem();
    }

    private const int PositionCount = 16;

    [InlineArray(PositionCount)]
    private struct ClipRuns
    {
        private (int First, int Last) _first;
    }

    [InlineArray(PositionCount)]
    private struct Positions
    {
        private (int Layer, int Index) _first;
    }

    private readonly ref readonly PictureCommand Command => ref _content.Commands[_index];
    private readonly ref readonly PictureClip Clip => ref _content.GetClip(_clip);
    private readonly bool IsInnerShadow => double.IsNegative(_content.Numbers[Command.Shape + 16]);
    private static InvalidOperationException InvalidItem() => new("This item does not have the requested value.");
}
