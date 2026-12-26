// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Remembers the shaped texts that were used last, up to a number of bytes. Finding one does not allocate.</summary>
internal sealed class ShapingCache
{
    // The one of .NET: with it, a piece of a text is found without a string for the key.
    private readonly HashSet<Entry> _entries = new(EntryComparer.Instance);
    private readonly HashSet<Entry>.AlternateLookup<ShapingRequest> _lookup;
    private readonly long _budget;

    /// <summary>
    /// How many entries have each instance. An entry keeps its instance alive, and a font whose forms or spaces depend on the size has one for each
    /// size. So it counts too, once for all its entries.
    /// </summary>
    private UnsafeDictionary<InstanceKey, int> _instances = new();

    private readonly Entry _list = new(); // The start and the end of a ring. The entry after it was used last.

    /// <summary>Creates a cache.</summary>
    /// <param name="budget">The number of bytes that all texts together may take, about. With 0, nothing is kept.</param>
    public ShapingCache(long budget)
    {
        _budget = budget;
        _lookup = _entries.GetAlternateLookup<ShapingRequest>();
        _list.Next = _list.Previous = _list;
    }

    /// <summary>Gets the number of texts.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets the number of bytes that the texts take, about.</summary>
    public long Size { get; private set; }

    public bool TryGet(in ShapingRequest request, [NotNullWhen(true)] out ShapedText? result)
    {
        if (!_lookup.TryGetValue(request, out var entry))
        {
            result = null;
            return false;
        }

        if (_list.Next != entry)
        {
            entry.Remove();
            entry.InsertAfter(_list);
        }
        result = entry.Result;
        return true;
    }

    /// <summary>Adds a text that is not in the cache. A text that takes too much of the budget is left out.</summary>
    public void Add(in ShapingRequest request, ShapedText result)
    {
        var size = Entry.GetSize(request, result);
        if (size > _budget / 8)
        {
            return;
        }

        var entry = new Entry(request, result, size);
        _entries.Add(entry);
        entry.InsertAfter(_list);
        Size += entry.Size;
        ref var count = ref _instances.GetValueRefOrAddDefault(new(result.Instance), out var hasInstance);
        count++;
        if (!hasInstance)
        {
            Size += FontInstance.EstimatedSize;
        }
        while (Size > _budget)
        {
            var oldest = _list.Previous;
            _entries.Remove(oldest);
            oldest.Remove();
            Size -= oldest.Size;
            RemoveInstance(new(oldest.Result.Instance));
        }
    }

    private void RemoveInstance(InstanceKey instance)
    {
        ref var count = ref _instances.GetValueRefOrNullRef(instance, out _);
        if (--count == 0)
        {
            _instances.Remove(instance);
            Size -= FontInstance.EstimatedSize;
        }
    }

    /// <summary>An instance, compared by reference.</summary>
    private readonly struct InstanceKey(FontInstance instance) : IEquatable<InstanceKey>
    {
        private readonly FontInstance _instance = instance;

        public bool Equals(InstanceKey other) => ReferenceEquals(_instance, other._instance);

        public override bool Equals(object? obj) => obj is InstanceKey other && Equals(other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_instance);
    }

    private sealed class Entry
    {
        /// <summary>What an entry takes beside its arrays: the objects and the place in the table.</summary>
        private const int FixedSize = 320;

        private readonly string _context;
        private readonly int _start;
        private readonly int _length;
        private readonly bool _isParagraphStart;
        private readonly FontFeature[] _features;
        private readonly UnicodeScript _script;
        private readonly string _language;
        private readonly int _hashCode;

        public Entry()
        {
            _context = _language = "";
            _features = [];
            Result = null!;
            Next = Previous = this;
        }

        public static unsafe long GetSize(in ShapingRequest request, ShapedText result) =>
            FixedSize + 2L * request.Context.Length + 2L * request.Language.Length + (long)sizeof(FontFeature) * request.Features.Length
            + (long)sizeof(ShapedGlyph) * result.Glyphs.Length + (sizeof(long) + 1L) * result.Length;

        public Entry(in ShapingRequest request, ShapedText result, long size)
        {
            _context = request.Context.ToString();
            _start = request.Start;
            _length = request.Length;
            _isParagraphStart = request.IsParagraphStart;
            _features = request.Features;
            _script = request.Script;
            _language = request.Language;
            _hashCode = request.GetHashCode();
            Result = result;
            Next = Previous = this;
            Size = size;
        }

        public ShapedText Result { get; }

        public long Size { get; }

        public Entry Next { get; set; }

        public Entry Previous { get; set; }

        public void InsertAfter(Entry entry)
        {
            Next = entry.Next;
            Previous = entry;
            Next.Previous = this;
            entry.Next = this;
        }

        public void Remove()
        {
            Next.Previous = Previous;
            Previous.Next = Next;
        }

        public bool Matches(in ShapingRequest request) =>
            _start == request.Start
            && _length == request.Length
            && _isParagraphStart == request.IsParagraphStart
            && Result.IsRightToLeft == request.IsRightToLeft
            && Result.Instance == request.Instance
            && _script == request.Script
            && request.Context.SequenceEqual(_context)
            && _language == request.Language
            && request.Features.AsSpan().SequenceEqual(_features);

        public override int GetHashCode() => _hashCode;
    }

    /// <summary>Compares the entries by reference, because a text is only added when it was not found.</summary>
    private sealed class EntryComparer : IEqualityComparer<Entry>, IAlternateEqualityComparer<ShapingRequest, Entry>
    {
        public static readonly EntryComparer Instance = new();

        public bool Equals(Entry? x, Entry? y) => ReferenceEquals(x, y);

        public int GetHashCode(Entry entry) => entry.GetHashCode();

        public bool Equals(ShapingRequest request, Entry entry) => entry.Matches(request);

        public int GetHashCode(ShapingRequest request) => request.GetHashCode();

        public Entry Create(ShapingRequest request) => throw new NotSupportedException();
    }
}
