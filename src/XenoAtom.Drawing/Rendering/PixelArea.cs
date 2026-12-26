// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Some pixels of a target, as a few rectangles that do not overlap. The default value is all pixels.</summary>
/// <remarks>
/// It is for what has changed between two frames, so it can have more pixels than were added to it, but never fewer: two rectangles become one when
/// they overlap, when they are near each other, or when there are too many. The first pixel of a target is (0, 0), and what is left of it or above it
/// does not exist. Two areas are equal if they have the same rectangles in the same order. So they can differ and still have the same pixels.
/// </remarks>
/// <example>
/// <code>
/// var area = PixelArea.Empty.Union(new Rect32(10, 10, 12, 30)).Union(new Rect32(900, 700, 980, 720));
/// for (var i = 0; i &lt; area.Count; i++)
/// {
///     Console.WriteLine(area[i]);
/// }
/// </code>
/// </example>
public readonly struct PixelArea : IEquatable<PixelArea>
{
    // Each one costs a renderer all draw calls once more.
    internal const int MaxCount = 4;

    // One larger rectangle takes less time than two when it has at most so many pixels more.
    internal const int MaxPixelsBetween = 1 << 14;

    private static readonly Rect32 s_everything = new(0, 0, int.MaxValue, int.MaxValue);

    // One more than the count, or 0 for all pixels.
    private readonly int _state;
    private readonly Rectangles _rectangles; // The equality of .NET throws for this one.

    /// <summary>Creates an area with the pixels of a rectangle.</summary>
    /// <param name="rect">The rectangle. An empty one gives <see cref="Empty"/>.</param>
    public PixelArea(Rect32 rect) => this = Empty.Union(rect);

    private PixelArea(ReadOnlySpan<Rect32> rectangles)
    {
        _state = rectangles.Length + 1;
        rectangles.CopyTo(_rectangles);
    }

    /// <summary>Gets the area with all pixels of any target. It is the default value.</summary>
    public static PixelArea Everything => default;

    /// <summary>Gets the area without a pixel.</summary>
    public static PixelArea Empty { get; } = new([]);

    /// <summary>Gets whether there is no pixel in the area.</summary>
    public bool IsEmpty => _state == 1;

    /// <summary>Gets whether all pixels of any target are in the area.</summary>
    public bool IsEverything => _state == 0;

    /// <summary>Gets the number of rectangles. It is 0 for an empty area, and 1 for everything.</summary>
    public int Count => _state == 0 ? 1 : _state - 1;

    /// <summary>Gets one of the rectangles. None is empty, and they do not overlap.</summary>
    /// <param name="index">Its number, less than <see cref="Count"/>.</param>
    /// <value>
    /// For everything, a rectangle from (0, 0) with the largest size that there is. <see cref="Intersect"/> cuts it to the size of a target.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">There is no such rectangle.</exception>
    public Rect32 this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _state == 0 ? s_everything : _rectangles[index];
        }
    }

    /// <summary>Makes an area of the pixels of a rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    public static implicit operator PixelArea(Rect32 rect) => new(rect);

    /// <summary>Gets this area with the pixels of a rectangle.</summary>
    /// <param name="rect">The rectangle. An empty one changes nothing.</param>
    /// <returns>An area with all these pixels, and maybe some more between them.</returns>
    public PixelArea Union(Rect32 rect)
    {
        rect = Rect32.Intersect(rect, s_everything);
        if (rect.IsEmpty || _state == 0)
        {
            return this;
        }
        Span<Rect32> rectangles = stackalloc Rect32[MaxCount + 1];
        var count = _state - 1;
        ((ReadOnlySpan<Rect32>)_rectangles)[..count].CopyTo(rectangles);
        count = Add(rectangles, count, rect);
        return count == 1 && rectangles[0] == s_everything ? default : new(rectangles[..count]);
    }

    /// <summary>Gets this area with the pixels of another one.</summary>
    /// <param name="other">The other area.</param>
    /// <returns>An area with the pixels of both, and maybe some more between them.</returns>
    public PixelArea Union(in PixelArea other)
    {
        if (_state == 0 || other._state == 0)
        {
            return default;
        }
        var result = this;
        for (var i = 0; i < other._state - 1; i++)
        {
            result = result.Union(other._rectangles[i]);
        }
        return result;
    }

    /// <summary>Gets the pixels of this area that are in a rectangle, such as the one of a target.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <returns>Exactly these pixels.</returns>
    public PixelArea Intersect(Rect32 rect)
    {
        Span<Rect32> rectangles = stackalloc Rect32[MaxCount];
        var count = 0;
        for (var i = 0; i < Count; i++)
        {
            var part = Rect32.Intersect(this[i], rect);
            if (!part.IsEmpty)
            {
                rectangles[count++] = part;
            }
        }
        return count == 1 && rectangles[0] == s_everything ? default : new(rectangles[..count]);
    }

    /// <inheritdoc />
    public bool Equals(PixelArea other)
    {
        if (_state != other._state)
        {
            return false;
        }
        for (var i = 0; i < _state - 1; i++)
        {
            if (_rectangles[i] != other._rectangles[i])
            {
                return false;
            }
        }
        return true;
    }

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is PixelArea other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_state);
        for (var i = 0; i < _state - 1; i++)
        {
            hash.Add(_rectangles[i]);
        }
        return hash.ToHashCode();
    }

    /// <summary>Compares the rectangles of two areas.</summary>
    /// <param name="left">The first area.</param>
    /// <param name="right">The second area.</param>
    /// <returns><c>true</c> if they have the same rectangles in the same order.</returns>
    public static bool operator ==(in PixelArea left, in PixelArea right) => left.Equals(right);

    /// <summary>Compares the rectangles of two areas.</summary>
    /// <param name="left">The first area.</param>
    /// <param name="right">The second area.</param>
    /// <returns><c>true</c> if a rectangle or the order differs.</returns>
    public static bool operator !=(in PixelArea left, in PixelArea right) => !left.Equals(right);

    /// <summary>Gets the rectangles as a text.</summary>
    public override string ToString() => _state switch
    {
        0 => nameof(Everything),
        1 => nameof(Empty),
        _ => string.Join(", ", ((ReadOnlySpan<Rect32>)_rectangles)[..(_state - 1)].ToArray()),
    };

    // The list has a place more than an area. A rectangle that takes another one gets larger, and can then overlap any of the others.
    private static int Add(Span<Rect32> rectangles, int count, Rect32 rect)
    {
        while (true)
        {
            for (var i = 0; i < count;)
            {
                if (GetPixelsBetween(rectangles[i], rect) <= MaxPixelsBetween)
                {
                    rect = Rect32.Union(rectangles[i], rect);
                    rectangles[i] = rectangles[--count];
                    i = 0;
                }
                else
                {
                    i++;
                }
            }
            rectangles[count] = rect;
            if (count < MaxCount)
            {
                return count + 1;
            }

            // One too many: the two with the fewest pixels between them become one, and this starts again.
            var (first, second, fewest) = (0, 1, long.MaxValue);
            for (var i = 0; i < count; i++)
            {
                for (var j = i + 1; j <= count; j++)
                {
                    var pixels = GetPixelsBetween(rectangles[i], rectangles[j]);
                    if (pixels < fewest)
                    {
                        (first, second, fewest) = (i, j, pixels);
                    }
                }
            }
            rect = Rect32.Union(rectangles[first], rectangles[second]);
            rectangles[second] = rectangles[count--];
            rectangles[first] = rectangles[count];
        }
    }

    // How many pixels a rectangle around both has that are in none of them, or a number below 0 if they overlap.
    private static long GetPixelsBetween(Rect32 first, Rect32 second)
        => first.IntersectsWith(second) ? -1 : GetPixels(Rect32.Union(first, second)) - GetPixels(first) - GetPixels(second);

    private static long GetPixels(Rect32 rect) => (long)rect.Width * rect.Height;

    [InlineArray(MaxCount)]
    private struct Rectangles
    {
        private Rect32 _first;
    }
}
