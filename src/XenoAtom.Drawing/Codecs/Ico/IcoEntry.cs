// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Codecs.Ico;

/// <summary>One of the images in an icon file.</summary>
/// <param name="Position">Where it starts in the file.</param>
/// <param name="Length">The number of its bytes, as the file says it.</param>
/// <param name="HotSpot">The pixel of a cursor that points, or <c>null</c> for an icon.</param>
internal readonly record struct IcoEntry(int Position, int Length, Point32? HotSpot)
{
    private const int HeaderLength = 6;
    private const int EntryLength = 16;

    /// <summary>Gets whether data can be an icon or a cursor file. It has 6 bytes at least.</summary>
    public static bool HasSignature(ReadOnlySpan<byte> data) => data.Length >= HeaderLength && data[..4] is [0, 0, 1 or 2, 0] && (data[4] | data[5]) != 0;

    public static BitmapDecodeException Damaged(string message) => new(BitmapDecodeError.Damaged, $"The icon file is damaged. {message}");

    /// <summary>Finds the image that fits best.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <param name="minSize">The size that is enough, or 0, 0 for the largest image. A single 0 leaves the choice to the other direction.</param>
    /// <param name="entry">The smallest image that is large enough, or the largest one. Of several with the same size, it is the one with the most colors.</param>
    /// <returns><c>false</c> if the data ends before the end of the list.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged.</exception>
    public static bool TryFind(ReadOnlySpan<byte> data, Size32 minSize, out IcoEntry entry)
    {
        entry = default;
        if (data.Length < HeaderLength)
        {
            return false;
        }
        if (!HasSignature(data))
        {
            throw Damaged("It does not start like one.");
        }
        var isCursor = data[2] == 2;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        if (data.Length < HeaderLength + count * EntryLength)
        {
            return false;
        }

        var best = default(ReadOnlySpan<byte>);
        for (var i = 0; i < count; i++)
        {
            var other = data.Slice(HeaderLength + i * EntryLength, EntryLength);
            if (best.IsEmpty || IsBetter(other, best, minSize, isCursor))
            {
                best = other;
            }
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(best[8..]);
        var position = BinaryPrimitives.ReadUInt32LittleEndian(best[12..]);
        if (length + (ulong)position > int.MaxValue)
        {
            throw Damaged("An image is outside of the file.");
        }
        entry = new((int)position, (int)length, isCursor ? new Point32(BinaryPrimitives.ReadUInt16LittleEndian(best[4..]), BinaryPrimitives.ReadUInt16LittleEndian(best[6..])) : null);
        return true;
    }

    private static bool IsBetter(ReadOnlySpan<byte> entry, ReadOnlySpan<byte> best, Size32 minSize, bool isCursor)
    {
        var (size, bestSize) = (GetSize(entry), GetSize(best));
        if (size == bestSize)
        {
            // A cursor has its hot spot instead of the number of bits.
            return !isCursor && BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]) > BinaryPrimitives.ReadUInt16LittleEndian(best[6..]);
        }
        var isLarger = size.Width * size.Height > bestSize.Width * bestSize.Height;
        var (isEnough, isBestEnough) = (IsEnough(size), IsEnough(bestSize));
        return isEnough != isBestEnough ? isEnough : isLarger != isEnough;

        bool IsEnough(Size32 size) => minSize != default && size.Width >= minSize.Width && size.Height >= minSize.Height;
    }

    // A size of 256 does not fit into a byte, and is 0.
    private static Size32 GetSize(ReadOnlySpan<byte> entry) => new(entry[0] == 0 ? 256 : entry[0], entry[1] == 0 ? 256 : entry[1]);
}
