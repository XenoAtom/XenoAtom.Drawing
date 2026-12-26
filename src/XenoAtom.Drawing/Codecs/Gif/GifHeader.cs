// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Codecs.Gif;

/// <summary>The start of a GIF file, until its first frame.</summary>
/// <param name="Size">The size of the image.</param>
/// <param name="PaletteLength">The number of colors for frames without colors of their own, or 0.</param>
/// <param name="Position">The position of the first block. The colors end there.</param>
internal readonly record struct GifHeader(Size32 Size, int PaletteLength, int Position)
{
    public const byte ExtensionMark = 0x21;
    public const byte FrameMark = 0x2C;

    /// <summary>The number of bytes that tell where a frame is, with the mark.</summary>
    public const int FrameLength = 10;

    /// <summary>The number of bytes of a color.</summary>
    public const int ColorLength = 3;

    private const int ScreenLength = 13;

    /// <summary>Gets whether data can be a GIF file. It has 6 bytes at least.</summary>
    public static bool HasSignature(ReadOnlySpan<byte> data) => data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8);

    public static BitmapDecodeException Damaged(string message) => new(BitmapDecodeError.Damaged, $"The GIF file is damaged. {message}");

    /// <summary>Reads the start of a file.</summary>
    /// <returns><c>false</c> if the data ends before the first frame.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged.</exception>
    public static bool TryRead(ReadOnlySpan<byte> data, out GifHeader header)
    {
        header = default;
        if (!HasSignature(data))
        {
            return data.Length < 6 && ("GIF87a"u8.StartsWith(data) || "GIF89a"u8.StartsWith(data)) ? false : throw Damaged("It does not start like one.");
        }
        if (data.Length < ScreenLength)
        {
            return false;
        }

        var paletteLength = GetPaletteLength(data[10]);
        var start = ScreenLength + paletteLength * ColorLength;
        var position = start;
        while (position < data.Length && data[position] == ExtensionMark)
        {
            if (!TrySkipBlocks(data, position + 2, out position))
            {
                return false;
            }
        }
        if (position >= data.Length)
        {
            return false;
        }
        if (data[position] != FrameMark)
        {
            throw Damaged("It has no image.");
        }
        if (data.Length - position < FrameLength)
        {
            return false;
        }

        // Some programs write a size of 0, or one that is too small for the first frame. Browsers show the frame then.
        var size = new Size32(BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]));
        var area = ReadArea(data[position..], size);
        size = new(Math.Max(size.Width, area.Right), Math.Max(size.Height, area.Bottom));
        if (size.IsEmpty)
        {
            throw Damaged("Its image is empty.");
        }
        header = new(size, paletteLength, start);
        return true;
    }

    /// <summary>Reads where a frame is.</summary>
    /// <param name="frame">The frame, from its mark on.</param>
    /// <param name="size">The size of the image, which a frame without a size has.</param>
    public static Rect32 ReadArea(ReadOnlySpan<byte> frame, Size32 size)
    {
        var left = BinaryPrimitives.ReadUInt16LittleEndian(frame[1..]);
        var top = BinaryPrimitives.ReadUInt16LittleEndian(frame[3..]);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(frame[5..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(frame[7..]);
        return width == 0 || height == 0 ? Rect32.FromSize(left, top, size.Width, size.Height) : Rect32.FromSize(left, top, width, height);
    }

    /// <summary>Gets the number of colors that the flags of the file or of a frame promise.</summary>
    public static int GetPaletteLength(byte flags) => (flags & 0x80) != 0 ? 2 << (flags & 7) : 0;

    /// <summary>Goes over blocks until the empty one that ends them.</summary>
    /// <param name="data">The file.</param>
    /// <param name="position">The position of the first block.</param>
    /// <param name="end">The position after the last one. If the data ends before, it is the position of the first block that is incomplete.</param>
    public static bool TrySkipBlocks(ReadOnlySpan<byte> data, int position, out int end)
    {
        end = position;
        while (end < data.Length)
        {
            var length = data[end];
            if (length == 0)
            {
                end++;
                return true;
            }
            if (data.Length - end <= length)
            {
                break;
            }
            end += 1 + length;
        }
        return false;
    }
}
