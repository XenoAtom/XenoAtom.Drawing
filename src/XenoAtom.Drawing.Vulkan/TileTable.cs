// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What makes tiles.</summary>
internal interface ITileKey<TSelf> where TSelf : struct, ITileKey<TSelf>
{
    /// <summary>Gets a hash code of 64 bits, from everything that <see cref="HasSameTiles"/> compares.</summary>
    /// <param name="hash">What makes it.</param>
    ulong GetHash(in TileHash hash);

    /// <summary>Gets whether another key makes the same tiles.</summary>
    bool HasSameTiles(in TSelf other);
}

/// <summary>Finds the index of tiles by what makes them.</summary>
/// <remarks>
/// <para>
/// Most frames draw the shapes of the last one in the same order. So each key remembers which one came after it, and the next one is compared with that first.
/// This needs no hash code, and reads the memory from its start to its end.
/// </para>
/// <para>
/// Otherwise a dictionary finds the key. It only has the hash codes, because the keys are large, and it reads some that are not the right one. An equal hash code
/// does not mean an equal key: the whole key is always compared, and each one has a place of its own.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal struct TileTable<TKey>() where TKey : struct, ITileKey<TKey>
{
    private UnsafeDictionary<ulong, int> _places = new();
    private UnsafeList<Item> _items = new();
    private readonly TileHash _hash = new();
    private int _last;

    /// <summary>Gets the place for the index of some tiles.</summary>
    /// <param name="key">What makes them.</param>
    /// <param name="exists">Gets whether there is an index. Otherwise the caller must write it.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref int GetIndex(in TKey key, out bool exists)
    {
        if (_items.Count > 0)
        {
            var next = _items.UnsafeGetRefAt(_last).Next;
            ref var item = ref _items.UnsafeGetRefAt(next);
            if (item.Key.HasSameTiles(key))
            {
                _last = next;
                exists = true;
                return ref item.Index;
            }
        }
        return ref Find(key, out exists);
    }

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        _places.Clear();
        _items.Clear();
        _last = 0;
    }

    /// <summary>Gives back the memory that nothing uses.</summary>
    public void TrimExcess()
    {
        _places.TrimExcess();
        ListUse.Shrink(ref _items);
    }

    /// <summary>Copies the keys whose tiles stay into an empty table.</summary>
    /// <param name="newIndices">The new index of all tiles, or -1 for those that go.</param>
    /// <param name="other">The other table.</param>
    public readonly void CopyTo(ReadOnlySpan<int> newIndices, ref TileTable<TKey> other)
    {
        foreach (ref readonly var item in _items.AsSpan())
        {
            if (newIndices[item.Index] is var index and >= 0)
            {
                other.Find(item.Key, out _) = index;
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ref int Find(in TKey key, out bool exists)
    {
        // Two keys with the same hash code have places one after the other. No key is ever removed alone, so there is no gap between them.
        for (var hash = key.GetHash(_hash); ; hash++)
        {
            ref var place = ref _places.GetValueRefOrAddDefault(hash, out exists);
            if (!exists)
            {
                place = _items.Count;
                _items.Add(new() { Key = key });
            }
            else if (!_items.UnsafeGetRefAt(place).Key.HasSameTiles(key))
            {
                continue;
            }
            _items.UnsafeGetRefAt(_last).Next = place;
            _last = place;
            return ref _items.UnsafeGetRefAt(place).Index;
        }
    }

    private struct Item
    {
        public TKey Key;
        public int Index;

        /// <summary>The place of the key that came after this one when it was last there.</summary>
        public int Next;
    }
}
