// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Decompresses the pixels of a file, whose compressed bytes can be split into chunks at any place.</summary>
/// <remarks>
/// This does what a <see cref="ZLibStream"/> does, but reads the chunks where they are, and its checksum takes much less time. For an image
/// with large areas of one color, the checksum of the stream takes longer than everything else.
/// </remarks>
internal ref struct PngInflater : IDisposable
{
    private readonly ReadOnlySpan<byte> _file;
    private readonly DeflateDecoder _decoder;

    // The position of the next chunk, and what is left of the current one.
    private int _nextChunk;
    private ReadOnlySpan<byte> _content;

    private OperationStatus _status = OperationStatus.NeedMoreData;
    private uint _checksum = Adler32.Start;

    /// <summary>Starts to decompress.</summary>
    /// <param name="file">The file up to the end that <see cref="PngHeader.CheckData"/> gives. Only chunks with pixels follow the header.</param>
    /// <param name="start">The position of the first chunk with pixels.</param>
    /// <exception cref="BitmapDecodeException">The compressed bytes do not start as those of zlib.</exception>
    public PngInflater(ReadOnlySpan<byte> file, int start)
    {
        _file = file;
        _nextChunk = start;

        // The method, the size of the window, and a check of both bytes. PNG knows no dictionary, which the bit 0x20 asks for.
        var (method, flags) = (ReadByte(), ReadByte());
        if ((method & 15) != 8 || method >> 4 > 7 || (method << 8 | flags) % 31 != 0 || (flags & 0x20) != 0)
        {
            throw Damaged();
        }

        // It has memory of its own, which nobody would free after an exception above.
        _decoder = new();
    }

    /// <summary>Decompresses the next bytes, as many as there is place for.</summary>
    /// <exception cref="BitmapDecodeException">There are not so many, or they are damaged.</exception>
    public void Read(scoped Span<byte> destination)
    {
        var rest = destination;
        while (!rest.IsEmpty)
        {
            if (!TryDecompress(rest, out var count))
            {
                throw Truncated();
            }
            rest = rest[count..];
        }
        _checksum = Adler32.Append(_checksum, destination);
    }

    /// <summary>Checks the end, after all pixels were read.</summary>
    /// <exception cref="BitmapDecodeException">The end is missing, or the checksum is not that of the pixels.</exception>
    public void CheckEnd()
    {
        Span<byte> more = stackalloc byte[1];
        while (TryDecompress(more, out var count))
        {
            if (count > 0)
            {
                // More bytes than the image needs do no harm.
                return;
            }
        }
        if (_status != OperationStatus.Done)
        {
            throw Truncated();
        }

        var checksum = 0u;
        for (var i = 0; i < 4; i++)
        {
            checksum = checksum << 8 | (uint)ReadByte();
        }
        if (checksum != _checksum)
        {
            throw Damaged();
        }
    }

    public readonly void Dispose() => _decoder.Dispose();

    // Returns false at the end of the compressed bytes, and also if they stop before it.
    private bool TryDecompress(scoped Span<byte> destination, out int count)
    {
        count = 0;
        if (_status == OperationStatus.Done)
        {
            return false;
        }

        // Without place for more, the decoder can still have bytes from the last chunk.
        var hasMore = _status == OperationStatus.DestinationTooSmall;
        if (!MoveToContent() && !hasMore)
        {
            return false;
        }
        _status = _decoder.Decompress(_content, destination, out var consumed, out count);
        if (_status == OperationStatus.InvalidData && !_content.IsEmpty)
        {
            throw Damaged();
        }
        _content = _content[consumed..];

        // Nothing went in and nothing came out: there is no more.
        return consumed > 0 || count > 0;
    }

    private bool MoveToContent()
    {
        while (_content.IsEmpty)
        {
            if (_nextChunk == _file.Length)
            {
                return false;
            }
            _content = PngHeader.GetChunk(_file, _nextChunk);
            _nextChunk += _content.Length + 12;
        }
        return true;
    }

    private int ReadByte()
    {
        if (!MoveToContent())
        {
            throw Truncated();
        }
        var value = _content[0];
        _content = _content[1..];
        return value;
    }

    private static BitmapDecodeException Damaged() => PngHeader.Damaged("Its pixels cannot be decompressed.");

    private static BitmapDecodeException Truncated() => PngHeader.Damaged("Some of its pixels are missing.");
}
