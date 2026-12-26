// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Everything in a WebP file that comes before the first pixels, checked.</summary>
internal sealed class WebPHeader
{
    public const uint VP8 = 0x56503820;
    public const uint VP8L = 0x5650384C;
    public const uint ALPH = 0x414C5048;
    public const uint ANMF = 0x414E4D46;

    private const uint VP8X = 0x56503858;
    private const uint ICCP = 0x49434350;
    private const uint ANIM = 0x414E494D;

    /// <summary>The number of bytes before the content of a chunk: its type and its length.</summary>
    public const int ChunkHeaderLength = 8;

    // "RIFF", the length of all that follows, and "WEBP"
    private const int FileHeaderLength = 12;

    // Where the next chunk starts
    private int _position = FileHeaderLength;

    // Whether the file has a chunk with the size, which all others than simple images need.
    private bool _isExtended;
    private ColorProfile? _profile;

    /// <summary>Gets the size of the image, or of all frames.</summary>
    public Size32 Size { get; private set; }

    /// <summary>Gets whether a pixel can be transparent.</summary>
    public bool HasAlpha { get; private set; }

    public ColorProfile Profile => _profile ?? ColorProfile.Srgb;

    /// <summary>Gets the image of a file without frames.</summary>
    public WebPImage Image { get; private set; }

    /// <summary>Gets the position of the first frame, or 0 if the file has an image instead.</summary>
    public int FrameStart { get; private set; }

    /// <summary>Gets how often the frames are played, where 0 means for ever.</summary>
    public int PlayCount { get; private set; } = 1;

    /// <summary>Gets the position after the last chunk.</summary>
    public int FileEnd { get; private set; }

    /// <summary>Gets whether a file starts as a WebP file.</summary>
    public static bool HasSignature(ReadOnlySpan<byte> data) => data.Length >= FileHeaderLength && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8);

    /// <summary>Reads all chunks before the first pixels.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <param name="header">The result.</param>
    /// <returns><c>false</c> if the data ends before the pixels start.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged.</exception>
    public static bool TryRead(ReadOnlySpan<byte> data, [NotNullWhen(true)] out WebPHeader? header)
    {
        var result = new WebPHeader();
        header = result.TryReadMore(data) ? result : null;
        return header is not null;
    }

    /// <summary>Reads the chunks before the pixels that have arrived since the last call.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <returns><c>false</c> if the data ends before the pixels start. Call it again with more.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged.</exception>
    public bool TryReadMore(ReadOnlySpan<byte> data)
    {
        if (data.Length < FileHeaderLength)
        {
            return false;
        }
        if (!HasSignature(data))
        {
            throw Damaged("The first bytes are not those of a WebP file.");
        }
        FileEnd = GetNextPosition(ChunkHeaderLength, GetLength(data, 0));

        while (TryReadChunk(data, _position, out var type, out var length))
        {
            if (type == ANMF && _isExtended)
            {
                // Frames can leave pixels of the image empty.
                FrameStart = _position;
                HasAlpha = true;
                return true;
            }
            if (type is VP8 or VP8L or ALPH)
            {
                if (!WebPImage.TryRead(data, _position, int.MaxValue, out var image))
                {
                    return false;
                }
                if (_isExtended && image.Size != Size)
                {
                    throw Damaged("Its image has another size than the file says.");
                }
                (Image, Size, HasAlpha) = (image, image.Size, image.HasAlpha);
                return true;
            }

            var start = _position + ChunkHeaderLength;
            if (length > data.Length - start)
            {
                return false;
            }
            ReadChunk(type, data.Slice(start, length));
            _position = GetNextPosition(start, length);
        }
        return false;
    }

    /// <summary>Reads the type and the length of a chunk.</summary>
    /// <returns><c>false</c> if they have not arrived.</returns>
    public static bool TryReadChunk(ReadOnlySpan<byte> data, int position, out uint type, out int length)
    {
        if (data.Length - ChunkHeaderLength < position)
        {
            (type, length) = (0, 0);
            return false;
        }
        type = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
        length = GetLength(data, position);
        return true;
    }

    /// <summary>Gets the position after the content of a chunk. All chunks start at an even one.</summary>
    public static int GetNextPosition(int start, int length) => (int)Math.Min(start + (length + 1L & ~1L), int.MaxValue);

    /// <summary>Reads a number of 24 bits.</summary>
    public static int ReadInt24(ReadOnlySpan<byte> data) => data[0] | data[1] << 8 | data[2] << 16;

    public static BitmapDecodeException Damaged(string message) => new(BitmapDecodeError.Damaged, $"The WebP file is damaged. {message}");

    // No data can have more bytes than the largest number, so nobody sees that a length was larger.
    private static int GetLength(ReadOnlySpan<byte> data, int position) => (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]), int.MaxValue);

    private void ReadChunk(uint type, ReadOnlySpan<byte> content)
    {
        switch (type)
        {
            case VP8X when !_isExtended && content.Length >= 10:
                // Bits that tell which chunks follow, 3 empty bytes, and the size
                _isExtended = true;
                Size = new(ReadInt24(content[4..]) + 1, ReadInt24(content[7..]) + 1);
                break;
            case ICCP:
                // The format allows only one. A small file with many large ones would take long.
                _profile ??= ColorProfile.FromIcc(content);
                break;
            case ANIM when content.Length >= 6:
                // Browsers ignore the color of the background.
                PlayCount = BinaryPrimitives.ReadUInt16LittleEndian(content[4..]);
                break;
        }
    }
}
