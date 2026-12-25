// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Codecs;

/// <summary>Reads the one number of EXIF data that changes how an image is shown.</summary>
internal static class ExifReader
{
    private const ushort OrientationTag = 0x0112;

    /// <summary>Gets the orientation of an image.</summary>
    /// <param name="exif">The data, which starts with the byte order.</param>
    /// <returns><see cref="BitmapOrientation.Normal"/> if the data has none, or is damaged.</returns>
    public static BitmapOrientation ReadOrientation(ReadOnlySpan<byte> exif)
    {
        if (exif.Length < 8)
        {
            return BitmapOrientation.Normal;
        }

        bool isLittleEndian;
        if (exif.StartsWith("II*\0"u8))
        {
            isLittleEndian = true;
        }
        else if (exif.StartsWith("MM\0*"u8))
        {
            isLittleEndian = false;
        }
        else
        {
            return BitmapOrientation.Normal;
        }

        // The first directory describes the image, the others its thumbnail.
        var offset = ReadUInt32(exif[4..], isLittleEndian);
        if (offset > (uint)exif.Length - 2)
        {
            return BitmapOrientation.Normal;
        }
        var directory = exif[(int)offset..];
        var count = ReadUInt16(directory, isLittleEndian);
        for (var i = 0; i < count && directory.Length >= 2 + (i + 1) * 12; i++)
        {
            var entry = directory.Slice(2 + i * 12, 12);
            if (ReadUInt16(entry, isLittleEndian) == OrientationTag)
            {
                // One number with 16 bits.
                var value = ReadUInt16(entry[8..], isLittleEndian);
                return ReadUInt16(entry[2..], isLittleEndian) == 3 && value is >= 1 and <= 8 ? (BitmapOrientation)value : BitmapOrientation.Normal;
            }
        }
        return BitmapOrientation.Normal;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, bool isLittleEndian)
        => isLittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);

    private static uint ReadUInt32(ReadOnlySpan<byte> data, bool isLittleEndian)
        => isLittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
}
