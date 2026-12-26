// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>Writes BMP files for tests, straight from the documentation of Windows and of OS/2.</summary>
internal sealed class BmpBuilder(Size32 size, int bitCount)
{
    /// <summary>The number of bytes of the header: 12, 16, 40, 52, 56, 64, 108 or 124.</summary>
    public int HeaderLength { get; init; } = 40;

    public int Compression { get; init; }

    public bool IsTopDown { get; init; }

    /// <summary>Red, green and blue of each color.</summary>
    public byte[] Palette { get; init; } = [];

    /// <summary>The bits of red, green, blue and alpha.</summary>
    public uint[] Masks { get; init; } = [];

    /// <summary>The pixels per meter.</summary>
    public (int X, int Y) Density { get; init; }

    /// <summary>What a long header has after the masks: the kind of the colors, their places, three gammas, and more.</summary>
    public byte[] ColorSpace { get; init; } = [];

    /// <summary>The rows as they are in the file.</summary>
    public byte[] Pixels { get; init; } = [];

    /// <summary>What comes after the pixels, such as the mask of an icon.</summary>
    public byte[] End { get; set; } = [];

    /// <summary>How many bytes are between the header and the pixels that nobody needs.</summary>
    public int GapLength { get; init; }

    /// <summary>The number of bytes of a row with a width.</summary>
    public static int GetStride(int width, int bitCount) => (width * bitCount + 31) / 32 * 4;

    public byte[] ToArray()
    {
        var image = ToImage(size.Height);
        var file = new byte[14 + image.Length];
        "BM"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), file.Length - Pixels.Length - End.Length);
        image.CopyTo(file, 14);
        return file;
    }

    /// <summary>Gets the image without the start of the file, as an icon has it.</summary>
    /// <param name="height">The height that the header has. For an icon it is the double one.</param>
    public byte[] ToImage(int height)
    {
        var bytes = new List<byte>();
        if (IsTopDown)
        {
            height = -height;
        }
        if (HeaderLength == 12)
        {
            Add32(12);
            bytes.AddRange([(byte)size.Width, (byte)(size.Width >> 8), (byte)height, (byte)(height >> 8), 1, 0, (byte)bitCount, 0]);
        }
        else
        {
            Add32(HeaderLength);
            Add32(size.Width);
            Add32(height);
            bytes.AddRange([1, 0, (byte)bitCount, 0]);
            Add32(Compression);
            Add32(0);
            Add32(Density.X);
            Add32(Density.Y);
            Add32(Palette.Length / 3);
            Add32(0);
            foreach (var mask in Masks)
            {
                Add32((int)mask);
            }
            bytes.AddRange(ColorSpace);

            // Shorter headers end earlier. The masks of the usual one come after it.
            while (bytes.Count < HeaderLength)
            {
                bytes.Add(0);
            }
            if (HeaderLength != 40)
            {
                bytes.RemoveRange(HeaderLength, bytes.Count - HeaderLength);
            }
        }
        for (var i = 0; i < Palette.Length; i += 3)
        {
            bytes.AddRange([Palette[i + 2], Palette[i + 1], Palette[i]]);
            if (HeaderLength != 12)
            {
                bytes.Add(0);
            }
        }
        return [.. bytes, .. new byte[GapLength], .. Pixels, .. End];

        void Add32(int value)
        {
            Span<byte> data = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(data, value);
            bytes.AddRange(data);
        }
    }
}
