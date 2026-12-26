// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using XenoAtom.Drawing.Codecs.Png;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>Writes animated PNG files for tests, straight from the specification.</summary>
internal sealed class ApngBuilder
{
    private readonly List<byte> _bytes = [.. PngHeader.Signature];
    private readonly int _bitsPerPixel;
    private readonly bool _isInterlaced;

    /// <summary>Writes the start of a file.</summary>
    /// <param name="size">The size of the image.</param>
    /// <param name="colorType">What a pixel has, as the number of the format.</param>
    /// <param name="bitDepth">The number of bits of a sample.</param>
    /// <param name="isInterlaced">Whether the pixels come in seven passes.</param>
    public ApngBuilder(Size32 size, int colorType = 6, int bitDepth = 8, bool isInterlaced = false)
    {
        _bitsPerPixel = bitDepth * colorType switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        _isInterlaced = isInterlaced;
        AddChunk("IHDR", [.. ToBytes(size.Width), .. ToBytes(size.Height), (byte)bitDepth, (byte)colorType, 0, 0, isInterlaced ? (byte)1 : (byte)0]);
    }

    /// <summary>Gets or sets the number that the next chunk of a frame gets.</summary>
    public int Number { get; set; }

    public byte[] ToArray() => [.. _bytes, .. CreateChunk("IEND", [])];

    public ApngBuilder AddChunk(string type, params ReadOnlySpan<byte> content)
    {
        _bytes.AddRange(CreateChunk(type, content));
        return this;
    }

    public ApngBuilder AddAnimation(int frameCount, int playCount = 0) => AddChunk("acTL", [.. ToBytes(frameCount), .. ToBytes(playCount)]);

    /// <summary>Writes what a frame does. Its pixels come next.</summary>
    /// <param name="area">Where it is.</param>
    /// <param name="above">The duration in seconds is this number.</param>
    /// <param name="below">And it is divided by this one.</param>
    /// <param name="disposal">What happens to the area afterwards.</param>
    /// <param name="blending">Whether the pixels are drawn over what is there.</param>
    public ApngBuilder AddControl(Rect32 area, int above = 1, int below = 10, int disposal = 0, int blending = 0) => AddChunk("fcTL",
        [.. ToBytes(Number++), .. ToBytes(area.Width), .. ToBytes(area.Height), .. ToBytes(area.Left), .. ToBytes(area.Top), (byte)(above >> 8), (byte)above, (byte)(below >> 8), (byte)below, (byte)disposal, (byte)blending]);

    /// <summary>Writes the pixels of the image, or of a frame.</summary>
    /// <param name="size">Its size.</param>
    /// <param name="pixels">Its rows, each of which begins with a new byte.</param>
    /// <param name="isFrame">Whether it is a frame that is not the image of the file.</param>
    /// <param name="partLength">The largest number of compressed bytes for a chunk.</param>
    public ApngBuilder AddPixels(Size32 size, byte[] pixels, bool isFrame, int partLength = 50)
    {
        var compressed = new MemoryStream();
        using (var stream = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            if (_isInterlaced)
            {
                foreach (var (x, y, stepX, stepY) in ((int, int, int, int)[])[(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)])
                {
                    WriteRows(stream, x, y, stepX, stepY);
                }
            }
            else
            {
                WriteRows(stream, 0, 0, 1, 1);
            }
        }
        foreach (var part in compressed.ToArray().Chunk(partLength))
        {
            AddChunk(isFrame ? "fdAT" : "IDAT", isFrame ? [.. ToBytes(Number++), .. part] : part);
        }
        return this;

        void WriteRows(Stream stream, int firstX, int firstY, int stepX, int stepY)
        {
            var stride = (size.Width * _bitsPerPixel + 7) / 8;
            for (var y = firstY; y < size.Height && firstX < size.Width; y += stepY)
            {
                // The first byte names the filter: none.
                var row = new byte[1 + ((size.Width - firstX + stepX - 1) / stepX * _bitsPerPixel + 7) / 8];
                var to = 8;
                for (var x = firstX; x < size.Width; x += stepX)
                {
                    for (var bit = x * _bitsPerPixel; bit < (x + 1) * _bitsPerPixel; bit++, to++)
                    {
                        row[to / 8] |= (byte)((pixels[y * stride + bit / 8] >> (7 - bit % 8) & 1) << (7 - to % 8));
                    }
                }
                stream.Write(row);
            }
        }
    }

    private static byte[] CreateChunk(string type, ReadOnlySpan<byte> content)
    {
        byte[] chunk = [.. ToBytes(content.Length), .. type.Select(letter => (byte)letter), .. content];
        return [.. chunk, .. ToBytes((int)Crc32.Compute(chunk.AsSpan(4)))];
    }

    private static byte[] ToBytes(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
