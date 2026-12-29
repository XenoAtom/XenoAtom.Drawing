// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Uses the memory of shaped texts again that nobody needs any more, for a <see cref="TextLayoutBuilder"/>.</summary>
/// <remarks>
/// A text that leaves the cache can still be a part of the paragraph that the builder works on, or of the line that it makes. So it waits, until
/// <see cref="Reclaim"/> says that the builder has let go of it. This is only right for a shaper whose texts do not leave its owner: a <see cref="ShapedText"/> of a caller stays valid forever.
/// </remarks>
internal sealed class ShapedGlyphsPool
{
    /// <summary>How many bytes the pool keeps at most, about.</summary>
    public const long MaximumSize = 4 * 1024 * 1024;

    // The room for units and for glyphs is a power of two from 8 to 65,536. The texts of a list have the same.
    private const int SmallestBits = 3;
    private const int LargestBits = 16;

    private ShapedGlyphs?[] _free = [];
    private ShapedGlyphs? _waiting;

    /// <summary>Gets how many bytes the texts take that wait or that are free, about.</summary>
    public long Size { get; private set; }

    /// <summary>Gets memory for a text. What was in it is still there, until <see cref="ShapedGlyphs.Start"/>.</summary>
    public ShapedGlyphs Rent(int length, int glyphCount)
    {
        var bits = GetBits(Math.Max(length, glyphCount));
        if (bits > LargestBits)
        {
            return new ShapedGlyphs(length, glyphCount);
        }
        if (bits - SmallestBits < _free.Length && _free[bits - SmallestBits] is { } found)
        {
            _free[bits - SmallestBits] = found.Next;
            found.Next = null;
            Size -= found.MemorySize;
            return found;
        }
        return new ShapedGlyphs(1 << bits, 1 << bits);
    }

    /// <summary>Takes a text that is not in the cache. It must come from <see cref="Rent"/>, and only once.</summary>
    public void Add(ShapedGlyphs glyphs)
    {
        var (length, glyphCount) = glyphs.Capacity;
        if (GetBits(Math.Max(length, glyphCount)) > LargestBits)
        {
            return;
        }
        Debug.Assert(length == glyphCount && BitOperations.IsPow2(length) && length >= 1 << SmallestBits, "Only memory of Rent has the room that its place in the pool promises.");
        glyphs.Next = _waiting;
        _waiting = glyphs;
        Size += glyphs.MemorySize;
        if (Size > MaximumSize)
        {
            // They are of other lengths than what is needed now, or the paragraph is very long. The garbage collector takes them.
            Array.Clear(_free);
            _waiting = null;
            Size = 0;
        }
    }

    /// <summary>
    /// Makes the texts free that wait, except those that are <see cref="ShapedGlyphs.IsInParagraph"/>. The caller has none of the others any more.
    /// </summary>
    public void Reclaim()
    {
        if (_waiting is null)
        {
            return;
        }
        if (_free.Length == 0)
        {
            _free = new ShapedGlyphs?[LargestBits - SmallestBits + 1];
        }
        var next = _waiting;
        _waiting = null;
        while (next is { } glyphs)
        {
            next = glyphs.Next;
            if (glyphs.IsInParagraph)
            {
                glyphs.Next = _waiting;
                _waiting = glyphs;
                continue;
            }
            glyphs.Forget();
            ref var first = ref _free[GetBits(glyphs.Capacity.Length) - SmallestBits];
            glyphs.Next = first;
            first = glyphs;
        }
    }

    private static int GetBits(int count) => Math.Max(BitOperations.Log2((uint)Math.Max(count, 1) - 1) + 1, SmallestBits);
}
