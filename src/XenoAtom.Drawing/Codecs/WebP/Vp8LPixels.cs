// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>
/// Decodes the pixels of a lossless image, or of one of the small images that say how it is coded. A pixel is new, comes from a cache of colors, or is
/// copied from pixels before it.
/// </summary>
internal sealed class Vp8LPixels : IDisposable
{
    /// <summary>The distance of the farthest pixel that can be copied.</summary>
    public const int MaxDistance = 1 << 20;

    /// <summary>The number of pixels that can be copied at once.</summary>
    public const int MaxLength = 4096;

    // The multiplier that finds the place of a color in the cache
    private const uint HashFactor = 0x1E35A7BD;

    // The first distances are places near the pixel: the rows above in the upper 4 bits, and 8 minus the columns to the left in the others.
    private static ReadOnlySpan<byte> NearPlaces =>
    [
        0x18, 0x07, 0x17, 0x19, 0x28, 0x06, 0x27, 0x29, 0x16, 0x1A, 0x26, 0x2A, 0x38, 0x05, 0x37, 0x39, 0x15, 0x1B, 0x36, 0x3A,
        0x25, 0x2B, 0x48, 0x04, 0x47, 0x49, 0x14, 0x1C, 0x35, 0x3B, 0x46, 0x4A, 0x24, 0x2C, 0x58, 0x45, 0x4B, 0x34, 0x3C, 0x03,
        0x57, 0x59, 0x13, 0x1D, 0x56, 0x5A, 0x23, 0x2D, 0x44, 0x4C, 0x55, 0x5B, 0x33, 0x3D, 0x68, 0x02, 0x67, 0x69, 0x12, 0x1E,
        0x66, 0x6A, 0x22, 0x2E, 0x54, 0x5C, 0x43, 0x4D, 0x65, 0x6B, 0x32, 0x3E, 0x78, 0x01, 0x77, 0x79, 0x53, 0x5D, 0x11, 0x1F,
        0x64, 0x6C, 0x42, 0x4E, 0x76, 0x7A, 0x21, 0x2F, 0x75, 0x7B, 0x31, 0x3F, 0x63, 0x6D, 0x52, 0x5E, 0x00, 0x74, 0x7C, 0x41,
        0x4F, 0x10, 0x20, 0x62, 0x6E, 0x30, 0x73, 0x7D, 0x51, 0x5F, 0x40, 0x72, 0x7E, 0x61, 0x6F, 0x50, 0x71, 0x7F, 0x60, 0x70,
    ];

    private readonly Vp8LCodes _codes = new();
    private uint[] _pixels = [];
    private uint[] _cache = [];
    private int _cacheBits;
    private bool[] _usedGroups = [];

    // The pixels until here are in the cache.
    private int _cachedEnd;

    // The image that tells the group of codes for each square of pixels, and the size of a square as a power of 2
    private uint[] _groups = [];
    private int _groupBits;
    private int _groupColumnCount;

    /// <summary>Gets the pixels, as blue, green, red and alpha from the lowest byte to the highest one.</summary>
    public Span<uint> Pixels => _pixels;

    /// <summary>Gets the number of pixels in a row.</summary>
    public int Width { get; private set; }

    /// <summary>Gets the number of pixels that were decoded, without those that <see cref="Forget"/> has removed.</summary>
    public int Position { get; private set; }

    /// <summary>Gets the number of rows that <see cref="Forget"/> has removed.</summary>
    public int ForgottenRowCount { get; private set; }

    /// <summary>Begins with an image.</summary>
    /// <param name="width">The number of pixels in a row.</param>
    /// <param name="length">The number of pixels that have to be in memory at once.</param>
    public void Start(int width, int length)
    {
        Width = width;
        Position = 0;
        ForgottenRowCount = 0;
        _cachedEnd = 0;
        Rent(ref _pixels, length);
    }

    /// <summary>Reads what comes before the pixels: the cache, the groups of the squares, and the codes.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="data">The data of the image.</param>
    /// <param name="groups">Reads the groups of the squares, or <c>null</c> if the image cannot have several.</param>
    /// <param name="height">The number of rows of the image.</param>
    /// <param name="maxMemory">The number of bytes that the codes can have.</param>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">Something of it is damaged.</exception>
    public bool TryReadHeader(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, Vp8LPixels? groups, int height, long maxMemory)
    {
        _cacheBits = 0;
        if (reader.Read(data, 1) != 0)
        {
            _cacheBits = reader.Read(data, 4);
            if (_cacheBits is < 1 or > 11)
            {
                return reader.IsExhausted ? false : throw WebPHeader.Damaged("Its pixels have a cache with a wrong size.");
            }
            Rent(ref _cache, 1 << _cacheBits);
            _cache.AsSpan(0, 1 << _cacheBits).Clear();
        }

        var groupCount = 1;
        ReadOnlySpan<bool> usedGroups = default;
        _groupColumnCount = 0;
        if (groups is not null && reader.Read(data, 1) != 0)
        {
            _groupBits = 2 + reader.Read(data, 3);
            _groupColumnCount = GetSquareCount(Width, _groupBits);
            var length = _groupColumnCount * GetSquareCount(height, _groupBits);
            groups.Start(_groupColumnCount, length);
            if (!groups.TryReadHeader(ref reader, data, null, 0, maxMemory) || !groups.Read(ref reader, data, isComplete: true, length, length))
            {
                return false;
            }

            // The number is in green and red.
            Rent(ref _groups, length);
            foreach (var pixel in groups.Pixels[..length])
            {
                groupCount = Math.Max(groupCount, (int)(pixel >> 8 & 0xFFFF) + 1);
            }
            Rent(ref _usedGroups, groupCount);
            _usedGroups.AsSpan(0, groupCount).Clear();
            for (var i = 0; i < length; i++)
            {
                _groups[i] = groups._pixels[i] >> 8 & 0xFFFF;
                _usedGroups[_groups[i]] = true;
            }
            usedGroups = _usedGroups.AsSpan(0, groupCount);
        }
        return _codes.TryRead(ref reader, data, groupCount, usedGroups, _cacheBits > 0 ? 1 << _cacheBits : 0, maxMemory);
    }

    /// <summary>Gets the number of squares that cover a number of pixels.</summary>
    /// <param name="length">The number of pixels.</param>
    /// <param name="bits">The size of a square as a power of 2.</param>
    public static int GetSquareCount(int length, int bits) => (length + (1 << bits) - 1) >> bits;

    /// <summary>Decodes pixels.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="data">The data of the image.</param>
    /// <param name="isComplete">Whether nothing follows after the data. Otherwise, the pixels stop some bits before its end.</param>
    /// <param name="end">The position until which to decode. A copy can go beyond it.</param>
    /// <param name="imageEnd">The position after the last pixel of the image. The memory has all pixels until here, or 4096 more than <paramref name="end"/>.</param>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">The pixels are damaged.</exception>
    public bool Read(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, bool isComplete, int end, long imageEnd)
    {
        var position = Position;
        if (position >= end)
        {
            return true;
        }
        var bits = reader;
        var width = Width;
        var (y, x) = Math.DivRem(position, width);
        ref var pixels = ref MemoryMarshal.GetArrayDataReference(_pixels);
        ref var tables = ref MemoryMarshal.GetArrayDataReference(_codes.Tables);

        // Without squares, the codes stay the same. The mask then finds the start of each row, which does no harm.
        var squareMask = _groupColumnCount > 0 ? (1 << _groupBits) - 1 : int.MaxValue;
        ref readonly var group = ref _codes.GetGroup(GetGroupIndex(x, y));
        var isEnough = true;
        while (position < end)
        {
            if ((x & squareMask) == 0)
            {
                group = ref _codes.GetGroup(GetGroupIndex(x, y));
            }
            if (!isComplete && !bits.HasMany(data))
            {
                isEnough = false;
                break;
            }

            // Enough for green, red and blue, or for a length and the symbol of a distance
            bits.Fill(data);
            var symbol = Vp8LCodes.Read(ref bits, ref tables, group.Green);
            if (symbol < 256)
            {
                var color = (uint)symbol << 8;
                if (group.HasConstantColor)
                {
                    color |= group.ConstantColor;
                }
                else
                {
                    color |= (uint)Vp8LCodes.Read(ref bits, ref tables, group.Red) << 16;
                    color |= (uint)Vp8LCodes.Read(ref bits, ref tables, group.Blue);
                    if (bits.Count < 15)
                    {
                        bits.Fill(data);
                    }
                    color |= (uint)Vp8LCodes.Read(ref bits, ref tables, group.Alpha) << 24;
                }
                if (bits.IsExhausted)
                {
                    isEnough = false;
                    break;
                }
                Unsafe.Add(ref pixels, position++) = color;
                if (++x == width)
                {
                    (x, y) = (0, y + 1);
                }
                continue;
            }

            if (symbol >= Vp8LCodes.GreenCount)
            {
                if (bits.IsExhausted)
                {
                    isEnough = false;
                    break;
                }
                FillCache(position);
                Unsafe.Add(ref pixels, position++) = _cache[symbol - Vp8LCodes.GreenCount];
                if (++x == width)
                {
                    (x, y) = (0, y + 1);
                }
                continue;
            }

            var length = TakeNumber(ref bits, symbol - 256);
            symbol = Vp8LCodes.Read(ref bits, ref tables, group.Distance);
            bits.Fill(data);
            var distance = TakeNumber(ref bits, symbol);
            if (distance > NearPlaces.Length)
            {
                distance -= NearPlaces.Length;
            }
            else
            {
                var place = NearPlaces[distance - 1];
                distance = Math.Max(1, (place >> 4) * width + 8 - (place & 15));
            }
            if (bits.IsExhausted)
            {
                isEnough = false;
                break;
            }
            if (distance > position || length > imageEnd - position)
            {
                Position = position;
                throw WebPHeader.Damaged("It copies pixels from or to places outside of the image.");
            }
            Copy(ref Unsafe.Add(ref pixels, position), distance, length);
            position += length;
            x += length;
            if (x >= width)
            {
                (var rowCount, x) = Math.DivRem(x, width);
                y += rowCount;
            }
            if (position < end)
            {
                group = ref _codes.GetGroup(GetGroupIndex(x, y));
            }
        }
        reader = bits;
        Position = position;
        return isEnough;
    }

    /// <summary>Removes rows from the start of the memory. Those that can still be copied have to stay.</summary>
    public void Forget(int rowCount)
    {
        FillCache(Position);
        var length = rowCount * Width;
        _pixels.AsSpan(length, Position - length).CopyTo(_pixels);
        Position -= length;
        _cachedEnd -= length;
        ForgottenRowCount += rowCount;
    }

    public void Dispose()
    {
        _codes.Dispose();
        Return(ref _pixels);
        Return(ref _cache);
        Return(ref _groups);
        Return(ref _usedGroups);
    }

    /// <summary>Gets memory of the pool that has at least a length. Its content is lost.</summary>
    public static void Rent<T>(ref T[] memory, int length)
    {
        if (memory.Length < length)
        {
            Return(ref memory);
            memory = ArrayPool<T>.Shared.Rent(length);
        }
    }

    public static void Return<T>(ref T[] memory)
    {
        if (memory.Length > 0)
        {
            ArrayPool<T>.Shared.Return(memory);
            memory = [];
        }
    }

    // A symbol has the highest bits of a number and how many others follow.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int TakeNumber(ref Vp8LBitReader bits, int symbol)
    {
        if (symbol < 4)
        {
            return symbol + 1;
        }
        var count = (symbol - 2) >> 1;
        return ((2 + (symbol & 1)) << count) + bits.Take(count) + 1;
    }

    // The pixels can overlap, and then repeat those before them.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Copy(ref uint target, int distance, int length)
    {
        ref var source = ref Unsafe.Subtract(ref target, distance);
        if (length <= 8)
        {
            for (var i = 0; i < length; i++)
            {
                Unsafe.Add(ref target, i) = Unsafe.Add(ref source, i);
            }
            return;
        }
        CopyMany(ref source, ref target, distance, length);
    }

    private static void CopyMany(ref uint source, ref uint target, int distance, int length)
    {
        // What was copied can be copied again, so each step is two times as long.
        for (var done = 0; done < length;)
        {
            var count = Math.Min(length - done, distance + done);
            MemoryMarshal.CreateReadOnlySpan(ref source, count).CopyTo(MemoryMarshal.CreateSpan(ref Unsafe.Add(ref target, done), count));
            done += count;
        }
    }

    private int GetGroupIndex(int x, int y)
        => _groupColumnCount > 0 ? (int)_groups[((y + ForgottenRowCount) >> _groupBits) * _groupColumnCount + (x >> _groupBits)] : 0;

    // The colors go into the cache only when something is read from it.
    private void FillCache(int end)
    {
        if (_cacheBits == 0)
        {
            return;
        }
        var cache = _cache;
        var shift = 32 - _cacheBits;
        foreach (var pixel in _pixels.AsSpan(_cachedEnd, end - _cachedEnd))
        {
            cache[pixel * HashFactor >> shift] = pixel;
        }
        _cachedEnd = end;
    }
}
