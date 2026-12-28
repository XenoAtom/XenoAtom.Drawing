// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

internal enum MessageRecord : byte
{
    Frame, Picture, Path, Dashes, Gradient, Pattern, Bitmap, Writable, Slot, External, PictureImage, GainMap,
    Font, Text, Run, Filter, SetSlot, Pixels,
}

internal sealed class MessageResource(uint id, MessageRecord kind)
{
    internal readonly uint Id = id;
    internal readonly MessageRecord Kind = kind;
    internal long Bytes;
    internal long ReplayBytes;
    internal long Seen;
    internal long LastUse;

    internal UnsafeList<MessageResource> Children = new();

    internal MessageResource? Content;
    internal Rect32 Area;

    // The loader owns the value. The writer only needs a weak reference, even during the grace period.
    internal object? Value;
    internal WeakReference<object>? Source;
    internal long Revision;
    internal ulong Handle;
    internal long Updated;
    internal int PictureDepth;
    private int _filterSteps;
    private uint _countedFor;

    // A diamond in the graph uses one copy of the shared step's parameters per layer.
    // Filter constructors already bound the depth to 256 steps.
    internal int FilterSteps => _filterSteps == 0 ? _filterSteps = CountSteps(Id) : _filterSteps;

    private int CountSteps(uint root)
    {
        if (Kind != MessageRecord.Filter || _countedFor == root)
        {
            return 0;
        }
        _countedFor = root;
        var count = 1;
        foreach (var child in Children.AsSpan())
        {
            count += child.CountSteps(root);
        }
        return count;
    }

    internal void Link(MessageResource child)
    {
        Children.Add(child);
        if (Kind == MessageRecord.Filter)
        {
            PictureDepth = Math.Max(PictureDepth, child.PictureDepth);
        }
        else if (Kind == MessageRecord.Picture)
        {
            PictureDepth = Math.Max(PictureDepth, child.PictureDepth + 1);
        }
    }
}

// Both endpoints account for the decoded data, independently of what the recorder culls on replay.
internal sealed class MessageResources
{
    internal static readonly Guid Build = new(SHA256.HashData(Encoding.UTF8.GetBytes(PictureBuild.Name)).AsSpan(0, 16));

    private const int KeepFrames = 120;
    private const long KeepBytes = 64L << 20;
    // The dictionary and traversal arrays keep their capacity after a removal.
    private const int TableBytes = 384;

    private UnsafeDictionary<uint, MessageResource> _items = new();

    private UnsafeList<MessageResource> _active = new();

    private UnsafeList<MessageResource> _next = new();

    private UnsafeList<MessageResource> _idle = new();

    private UnsafeList<MessageResource> _live = new();

    private UnsafeList<ImageSlot> _detached = new();

    private int _firstIdle;
    private long _idleBytes;
    private uint _last;
    private uint _lastTrim;
    private int _capacity;
    private MessageResource? _root;
    private long _used;

    internal long Limit = long.MaxValue;
    internal long Sequence;
    internal bool Changed;
    internal bool TrimBuffers;

    internal int Count => _items.Count;

    internal ReadOnlySpan<MessageResource> Active => _active.AsSpan();

    internal ReadOnlySpan<MessageResource> Idle => _idle.AsSpan()[_firstIdle..];

    internal ReadOnlySpan<MessageResource> Live => _live.AsSpan();

    internal void Discard()
    {
        _items = default;
        _root = null;
        _active = default;
        _idle = default;
        _firstIdle = 0;
        _next = default;
        _live = default;
        _detached = default;
        TrimBuffers = true;
    }

    internal void DetachSlots()
    {
        foreach (var slot in _detached.AsSpan())
        {
            slot.SetContent(null);
        }
        _detached.Clear();
    }

    internal MessageResource Find(uint id)
    {
        if (!_items.TryGetValue(id, out var item))
        {
            throw new InvalidDataException("Unknown picture resource.");
        }
        return item;
    }

    internal MessageResource Add(MessageRecord kind)
    {
        // Includes the entry, object header, dictionary and traversal lists, with room for their growth.
        const int overhead = 1024;
        Reserve(_items.Count < _capacity ? overhead - TableBytes : overhead);
        var item = new MessageResource(checked(++_last), kind)
        {
            Bytes = overhead,
            PictureDepth = kind == MessageRecord.Picture ? 1 : 0,
        };
        _items.Add(item.Id, item);
        _capacity = Math.Max(_capacity, _items.Count);
        Changed = true;
        return item;
    }

    internal void Charge(MessageResource item, long bytes)
    {
        Reserve(bytes);
        item.Bytes += bytes;
    }

    // Folding a transformed layer can append a matrix per command and per clip shape. An outer layer
    // can move them again. Check room before closing the scope, allowing for list growth and Finish.
    // Keep the replay high-water mark separate from the common size used to order evictions.
    internal void AllowReplay(MessageResource item, long projectedBytes)
    {
        var extra = 6 * projectedBytes - item.Bytes - item.ReplayBytes;
        if (extra > 0)
        {
            Reserve(extra);
            item.ReplayBytes += extra;
        }
    }

    private void Reserve(long bytes)
    {
        CheckRoom(bytes);
        _used += bytes;
    }

    internal void CheckRoom(long bytes)
    {
        if (bytes < 0 || bytes > Limit - _used)
        {
            throw new InvalidDataException("The picture and its resources exceed MaxBytes.");
        }
    }

    internal void Finish(MessageResource root, PictureWriter? writer)
    {
        if (root == _root && !Changed && writer is not null)
        {
            foreach (var item in _live.AsSpan())
            {
                writer.Update(item);
                // A slot may have just released the last reference to the next live image.
                if (Changed)
                {
                    break;
                }
            }
        }
        if (root != _root || Changed)
        {
            Trace(root, writer);
            _root = root;
            Changed = false;
        }
        var idle = _idle.AsSpan();
        while (_firstIdle < idle.Length)
        {
            var item = idle[_firstIdle];
            if (_idleBytes <= KeepBytes && Sequence - item.LastUse <= KeepFrames)
            {
                break;
            }
            _firstIdle++;
            _items.Remove(item.Id);
            _used -= item.Bytes + item.ReplayBytes - TableBytes;
            if (item.Id > _lastTrim)
            {
                // Discard the recorder once for the whole generation that shared its storage.
                TrimBuffers = true;
                _lastTrim = _last;
            }
            _idleBytes -= item.Bytes;
            writer?.Forget(item);
            item.Value = null;
            item.Children = new();
        }
    }

    private void Trace(MessageResource root, PictureWriter? writer)
    {
        _live.Clear();
        Visit(root);
        for (var i = 0; i < _next.Count; i++)
        {
            var item = _next[i];
            if (item.Kind is MessageRecord.Slot or MessageRecord.Writable or MessageRecord.External)
            {
                _live.Add(item);
                writer?.Update(item);
            }
            foreach (var child in item.Children.AsSpan())
            {
                Visit(child);
            }
            if (item.Content is { } content)
            {
                Visit(content);
            }
        }

        // Compact the queue, removing anything that returned. New departures all have the same age.
        var kept = 0;
        var idle = _idle.AsSpan();
        _idleBytes = 0;
        for (var i = _firstIdle; i < idle.Length; i++)
        {
            var item = idle[i];
            if (item.Seen != Sequence)
            {
                idle[kept++] = item;
                _idleBytes += item.Bytes;
            }
        }
        _firstIdle = 0;
        while (_idle.Count > kept)
        {
            _idle.RemoveLast();
        }
        foreach (var item in _active.AsSpan())
        {
            if (item.Seen == Sequence)
            {
                continue;
            }
            // Only a slot can point to a newer id, even back to its own picture. Relink it when it returns.
            if (item.Kind == MessageRecord.Slot)
            {
                item.Content = null;
                item.Area = default;
                if (item.Value is ImageSlot slot)
                {
                    _detached.Add(slot);
                }
            }
            item.LastUse = Sequence - 1;
            _idle.Add(item);
            _idleBytes += item.Bytes;
        }
        var order = new ParentsFirst();
        _idle.AsSpan()[kept..].SortByRef(in order);
        _active.Clear();
        (_active, _next) = (_next, _active);
        Require(_items.Count == _active.Count + _idle.Count);
    }

    private void Visit(MessageResource item)
    {
        if (item.Seen != Sequence)
        {
            item.Seen = Sequence;
            item.LastUse = 0;
            _next.Add(item);
        }
    }

    private readonly struct ParentsFirst : IComparerByRef<MessageResource>
    {
        public bool LessThan(in MessageResource left, in MessageResource right) => left.Id > right.Id;
    }

    internal static void Require([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid)
        {
            throw new InvalidDataException("Invalid picture data.");
        }
    }
}
