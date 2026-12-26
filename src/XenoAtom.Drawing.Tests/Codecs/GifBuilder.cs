// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>Writes GIF files for tests, straight from the specification.</summary>
internal sealed class GifBuilder
{
    private readonly List<byte> _bytes = [];

    /// <summary>Writes the start of a file.</summary>
    /// <param name="width">The width of the image.</param>
    /// <param name="height">The height of the image.</param>
    /// <param name="palette">Red, green and blue of each color, or nothing. The number of colors is a power of two.</param>
    public GifBuilder(int width, int height, ReadOnlySpan<byte> palette = default)
    {
        _bytes.AddRange("GIF89a"u8);
        Add16(width);
        Add16(height);
        _bytes.AddRange([GetPaletteFlags(palette), 0, 0]);
        _bytes.AddRange(palette);
    }

    public byte[] ToArray() => [.. _bytes, 0x3B];

    /// <summary>Gets the file without the mark of its end.</summary>
    public byte[] ToArrayWithoutEnd() => [.. _bytes];

    public GifBuilder Add(params ReadOnlySpan<byte> bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    public GifBuilder AddLoops(int count) => Add([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, (byte)count, (byte)(count >> 8), 0]);

    public GifBuilder AddControl(int disposal, int hundredths, int transparentIndex = -1)
        => Add(0x21, 0xF9, 4, (byte)(disposal << 2 | (transparentIndex >= 0 ? 1 : 0)), (byte)hundredths, (byte)(hundredths >> 8), (byte)Math.Max(transparentIndex, 0), 0);

    /// <summary>Writes a frame.</summary>
    /// <param name="area">The area.</param>
    /// <param name="pixels">The numbers of the colors. There can be fewer than the area has.</param>
    /// <param name="pixelSize">The number of bits of a pixel.</param>
    /// <param name="palette">The colors of the frame, or nothing.</param>
    /// <param name="isInterlaced">Whether the rows come in four passes.</param>
    /// <param name="clears">Whether the table of the codes is cleared when it is full.</param>
    /// <param name="storedCount">The number of pixels after which the frame ends, in the order of the file.</param>
    public GifBuilder AddFrame(Rect32 area, ReadOnlySpan<byte> pixels, int pixelSize = 8, ReadOnlySpan<byte> palette = default, bool isInterlaced = false, bool clears = true, int storedCount = int.MaxValue)
    {
        _bytes.Add(0x2C);
        Add16(area.Left);
        Add16(area.Top);
        Add16(area.Width);
        Add16(area.Height);
        _bytes.Add((byte)(GetPaletteFlags(palette) & 0x87 | (isInterlaced ? 0x40 : 0)));
        _bytes.AddRange(palette);
        _bytes.Add((byte)pixelSize);

        var stored = pixels.ToArray();
        if (isInterlaced)
        {
            var rows = Enumerable.Range(0, area.Height);
            stored = [.. rows.Where(y => y % 8 == 0).Concat(rows.Where(y => y % 8 == 4)).Concat(rows.Where(y => y % 4 == 2)).Concat(rows.Where(y => y % 2 == 1))
                .SelectMany(y => stored.AsSpan(y * area.Width, area.Width).ToArray())];
        }
        foreach (var block in Compress(stored[..Math.Min(stored.Length, storedCount)], pixelSize, clears).Chunk(255))
        {
            _bytes.Add((byte)block.Length);
            _bytes.AddRange(block);
        }
        _bytes.Add(0);
        return this;
    }

    private void Add16(int value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        _bytes.AddRange(bytes);
    }

    private static byte GetPaletteFlags(ReadOnlySpan<byte> palette) => palette.IsEmpty ? (byte)0 : (byte)(0x80 | int.Log2(palette.Length / 3) - 1);

    private static List<byte> Compress(byte[] pixels, int pixelSize, bool clears)
    {
        var result = new List<byte>();
        var (bits, bitCount) = (0, 0);
        var clearCode = 1 << pixelSize;
        var codes = new Dictionary<(int Prefix, byte Pixel), int>();
        var codeSize = pixelSize + 1;
        var next = clearCode + 2;
        Write(clearCode);
        var last = -1;
        foreach (var pixel in pixels)
        {
            if (last < 0)
            {
                last = pixel;
                continue;
            }
            if (codes.TryGetValue((last, pixel), out var code))
            {
                last = code;
                continue;
            }

            Write(last);
            if (next < 4096)
            {
                // The reader knows this code one step later, so the size grows when it does.
                codes.Add((last, pixel), next);
                if (next == 1 << codeSize)
                {
                    codeSize++;
                }
                next++;
            }
            else if (clears)
            {
                Write(clearCode);
                codes.Clear();
                codeSize = pixelSize + 1;
                next = clearCode + 2;
            }
            last = pixel;
        }
        if (last >= 0)
        {
            Write(last);

            // The reader adds a string for this code too
            if (next < 4096 && next == 1 << codeSize)
            {
                codeSize++;
            }
        }
        Write(clearCode + 1);
        if (bitCount > 0)
        {
            result.Add((byte)bits);
        }
        return result;

        void Write(int code)
        {
            bits |= code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                result.Add((byte)bits);
                bits >>= 8;
                bitCount -= 8;
            }
        }
    }
}
