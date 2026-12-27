// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// A boundary before a command or after the last one. Layer zero is the picture itself.
internal readonly record struct PictureMark(int Id, int Layer, int Command, int Clip, bool IsEnd);

/// <summary>Marks in reading order. Neither a command nor an open layer needs space for them.</summary>
internal sealed class PictureMarks
{
    private UnsafeList<PictureMark> _items = new();
    private UnsafeList<OpenMark> _open = new();
    private UnsafeList<(int First, int Place)> _layers = new();
    private UnsafeList<Placement> _places = new();
    private long _serial;
    private int _checkedCount = -1;
    private int _visibleEnd;

    public long RecordedBytes => (long)Unsafe.SizeOf<PictureMark>() * _items.Count + (long)Unsafe.SizeOf<OpenMark>() * _open.Count
        + (long)Unsafe.SizeOf<(int, int)>() * _layers.Count + (long)Unsafe.SizeOf<Placement>() * _places.Count;

    public void Clear()
    {
        _items.Clear();
        _open.Clear();
        _layers.Clear();
        _places.Clear();
        _checkedCount = -1;
        // The serial continues across recordings. A scope of the previous picture may still be disposed.
    }

    private int CurrentPlace => _layers.Count == 0 ? 0 : _layers[_layers.Count - 1].Place;

    public (long Serial, int Index) Begin(int id, int depth, int command, int clip)
    {
        // Only layers that contain marks need an entry. Their parents always come first.
        while (_layers.Count < depth)
        {
            _places.Add(default);
            _layers.Add((_items.Count, _places.Count));
        }
        var index = _open.Count;
        _open.Add(new(++_serial, depth, _items.Count));
        _items.Add(new(id, CurrentPlace, command, clip, false));
        return (_serial, index);
    }

    public bool TryGet(long serial, int index, out int depth, out int clip)
    {
        if ((uint)index >= (uint)_open.Count || _open[index].Serial != serial)
        {
            depth = clip = 0;
            return false;
        }
        var mark = _open[index];
        (depth, clip) = (mark.Depth, _items[mark.First].Clip);
        return true;
    }

    public void EndInside(int depth, int clip, ReadOnlySpan<PictureCommand> commands)
    {
        // Among open clips in one layer, larger numbers are farther inside.
        var index = _open.Count;
        while (index > 0)
        {
            var mark = _open[index - 1];
            if (mark.Depth != depth || _items[mark.First].Clip < clip)
            {
                break;
            }
            index--;
        }
        End(index, commands);
    }

    public void End(int index, ReadOnlySpan<PictureCommand> commands)
    {
        if (_checkedCount != commands.Length)
        {
            _checkedCount = _visibleEnd = commands.Length;
        }
        while (_open.Count > index)
        {
            var mark = _open.RemoveLast();
            var start = _items[mark.First];
            // A discarded filter can leave its transparent bounds. Nested marks share this scan.
            while (_visibleEnd > start.Command && commands[_visibleEnd - 1] is { Kind: PictureCommandKind.Rect, Opacity: 0 })
            {
                _visibleEnd--;
            }
            if (_visibleEnd <= start.Command)
            {
                _items.UnsafeSetCount(mark.First);
            }
            else
            {
                _items.Add(start with { Command = commands.Length, IsEnd = true });
            }
        }
    }

    public void EndLayer(int outerDepth, int command, int number, bool hasClips = true)
        => CloseLayer(outerDepth, number == 0, new(number, command + 1, 0, hasClips ? 0 : -1));

    public void FoldLayer(int outerDepth, int outerClip, int clipOffset, bool hasClips)
    {
        // A folded layer loses the placeholder for its command. Its clips join those of its parent.
        var parent = outerDepth == 0 || _layers.Count <= outerDepth ? 0 : _layers[outerDepth - 1].Place;
        CloseLayer(outerDepth, false, new(-parent, 1, outerClip, hasClips ? clipOffset : -1));
    }

    private void CloseLayer(int outerDepth, bool discard, Placement placement)
    {
        _checkedCount = -1;
        if (_layers.Count <= outerDepth)
        {
            return;
        }
        var (first, place) = _layers.RemoveLast();
        if (discard || first == _items.Count)
        {
            _items.UnsafeSetCount(first);
            _places.UnsafeSetCount(place - 1);
            return;
        }
        _places[place - 1] = placement;
    }

    public PictureMark[]? Finish(ReadOnlySpan<PictureCommand> commands)
    {
        End(0, commands);
        if (_items.Count == 0)
        {
            return null;
        }
        // Compose folded layers in opening order. Each layer and each boundary moves only once.
        foreach (ref var place in _places.AsSpan())
        {
            if (place.Layer < 0)
            {
                var parent = _places[~place.Layer];
                var offset = place.ClipOffset < 0 || parent.ClipOffset < 0 ? -1 : place.ClipOffset + parent.ClipOffset;
                place = new(parent.Layer, place.Skip + parent.Skip, parent.GetClip(place.OuterClip), offset);
            }
        }
        var items = _items.ToArray();
        foreach (ref var item in items.AsSpan())
        {
            if (item.Layer != 0)
            {
                var place = _places[item.Layer - 1];
                item = item with { Layer = place.Layer, Command = item.Command - place.Skip, Clip = place.GetClip(item.Clip) };
            }
        }
        return items;
    }

    private readonly record struct OpenMark(long Serial, int Depth, int First);

    // A negative layer refers to a parent placement. A negative clip offset means that all local clips disappeared.
    private readonly record struct Placement(int Layer, int Skip, int OuterClip, int ClipOffset)
    {
        public int GetClip(int clip) => clip == 0 || ClipOffset < 0 ? OuterClip : clip + ClipOffset;
    }
}
