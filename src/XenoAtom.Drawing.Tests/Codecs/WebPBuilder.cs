// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>Writes the chunks of WebP files for tests, straight from the specification.</summary>
internal sealed class WebPBuilder
{
    private readonly List<byte> _bytes = [];

    /// <summary>Begins a file with one image, or without a size.</summary>
    public WebPBuilder()
    {
    }

    /// <summary>Begins a file that tells its size.</summary>
    /// <param name="size">The size of the image.</param>
    /// <param name="flags">What the file says about its chunks.</param>
    public WebPBuilder(Size32 size, int flags = 0) => AddChunk("VP8X", [(byte)flags, 0, 0, 0, .. ToBytes(size.Width - 1), .. ToBytes(size.Height - 1)]);

    public WebPBuilder AddChunk(string type, params ReadOnlySpan<byte> content)
    {
        _bytes.AddRange(CreateChunk(type, content));
        return this;
    }

    public WebPBuilder AddLoops(int count) => AddChunk("ANIM", 1, 2, 3, 4, (byte)count, (byte)(count >> 8));

    /// <summary>Writes a frame.</summary>
    /// <param name="area">Where it is.</param>
    /// <param name="chunks">The chunks with its pixels.</param>
    /// <param name="milliseconds">Its duration.</param>
    /// <param name="replaces">Whether the pixels replace what is there, instead of being drawn over it.</param>
    /// <param name="clears">Whether the area is cleared afterwards.</param>
    public WebPBuilder AddFrame(Rect32 area, ReadOnlySpan<byte> chunks, int milliseconds = 100, bool replaces = false, bool clears = false) => AddChunk("ANMF",
        [.. ToBytes(area.Left / 2), .. ToBytes(area.Top / 2), .. ToBytes(area.Width - 1), .. ToBytes(area.Height - 1), .. ToBytes(milliseconds), (byte)((replaces ? 2 : 0) | (clears ? 1 : 0)), .. chunks]);

    public static byte[] CreateChunk(string type, ReadOnlySpan<byte> content)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, content.Length);
        return [.. Encoding.ASCII.GetBytes(type), .. length, .. content, .. new byte[content.Length & 1]];
    }

    public byte[] ToArray() => CreateChunk("RIFF", [.. "WEBP"u8, .. _bytes]);

    /// <summary>Gets the chunks of a file that somebody else has made, without its size.</summary>
    public static byte[] GetImageChunks(byte[] file)
    {
        var position = 12;
        if (file.AsSpan(position).StartsWith("VP8X"u8))
        {
            position += 18;
        }
        return file[position..];
    }

    private static byte[] ToBytes(int value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16)];
}
