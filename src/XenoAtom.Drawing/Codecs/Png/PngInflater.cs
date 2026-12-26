// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Decompresses the pixels of a file, whose compressed bytes can be split into chunks at any place, and can arrive in parts.</summary>
/// <remarks>
/// This does what a <see cref="ZLibStream"/> does, but reads the chunks where they are, and its checksum takes much less time. For an image
/// with large areas of one color, the checksum of the stream takes longer than everything else.
/// </remarks>
/// <param name="hasChecks">Whether wrong checksums are a fault.</param>
internal sealed class PngInflater(bool hasChecks) : IDisposable
{
    private readonly DeflateDecoder _decoder = new();

    // The type of the chunks, and how many bytes of each come before the compressed ones
    private uint _type;
    private int _prefixLength;

    // The current chunk, whose content ends where the next byte would be, or before. All positions are those of the file.
    private int _chunk;
    private int _position;
    private long _contentEnd;
    private bool _isChecked;

    // The two bytes in front of the compressed ones
    private int _headerLength;
    private int _header;

    private OperationStatus _status;
    private bool _isDamaged;
    private uint _checksum;

    // The checksum at the end of the compressed bytes
    private int _expectedLength;
    private uint _expected;

    /// <summary>Gets whether another chunk follows the pixels, so that no more of them can arrive.</summary>
    public bool IsAtEnd { get; private set; }

    /// <summary>Begins with an image or with a frame. This comes before everything else.</summary>
    /// <param name="chunk">The position of its first chunk.</param>
    /// <param name="type">The type of this chunk. All that follow with the same type belong to it.</param>
    public void Start(int chunk, uint type)
    {
        _decoder.Reset();
        _type = type;

        // The chunks of frames start with a number, which tells their order.
        _prefixLength = _type == PngHeader.fdAT ? 4 : 0;
        (_chunk, _position, _contentEnd, _isChecked) = (chunk, 0, -1, true);
        (_headerLength, _header, _expectedLength, _expected) = (0, 0, 0, 0);
        (_status, _isDamaged, _checksum, IsAtEnd) = (OperationStatus.NeedMoreData, false, Adler32.Start, false);
    }

    /// <summary>Decompresses the next bytes, as many as there is place for and as have arrived.</summary>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <param name="destination">Where the bytes go.</param>
    /// <returns>The number of bytes that were written. After fewer than there is place for, call it again when there is more of the file.</returns>
    /// <exception cref="BitmapDecodeException">The next byte is damaged. What was right before it has already been given.</exception>
    public int Read(ReadOnlySpan<byte> file, Span<byte> destination)
    {
        CheckChunk(file);
        if (!TryReadHeader(file))
        {
            return 0;
        }

        var length = 0;
        while (length < destination.Length && TryDecompress(file, destination[length..], hasOutput: length > 0, out var count))
        {
            length += count;
        }
        if (hasChecks)
        {
            _checksum = Adler32.Append(_checksum, destination[..length]);
        }
        return length;
    }

    /// <summary>Checks the end, after all pixels were read.</summary>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <returns><c>false</c> if the end has not arrived.</returns>
    /// <exception cref="BitmapDecodeException">The checksum is not that of the pixels.</exception>
    public bool TryCheckEnd(ReadOnlySpan<byte> file)
    {
        CheckChunk(file);
        Span<byte> more = stackalloc byte[1];
        while (_status != OperationStatus.Done && _expectedLength == 0)
        {
            if (!TryDecompress(file, more, hasOutput: false, out var count))
            {
                if (_status == OperationStatus.Done)
                {
                    break;
                }
                return false;
            }
            if (count > 0)
            {
                // More bytes than the image needs do no harm.
                (_expected, _expectedLength) = (_checksum, 4);
            }
        }

        for (; _expectedLength < 4; _expectedLength++)
        {
            if (!TryReadByte(file, out var value))
            {
                return false;
            }
            _expected = _expected << 8 | value;
        }
        return _expected == _checksum ? _isChecked : throw Damaged();
    }

    public void Dispose() => _decoder.Dispose();

    // The method, the size of the window, and a check of both bytes. PNG knows no dictionary, which the bit 0x20 asks for.
    private bool TryReadHeader(ReadOnlySpan<byte> file)
    {
        if (_headerLength == 2)
        {
            return true;
        }
        for (; _headerLength < 2; _headerLength++)
        {
            if (!TryReadByte(file, out var value))
            {
                return false;
            }
            _header = _header << 8 | value;
        }
        _isDamaged = (_header >> 8 & 15) != 8 || _header >> 12 > 7 || _header % 31 != 0 || (_header & 0x20) != 0;
        return true;
    }

    // Returns false at the end of the compressed bytes, also of those that have arrived.
    private bool TryDecompress(ReadOnlySpan<byte> file, Span<byte> destination, bool hasOutput, out int count)
    {
        count = 0;
        if (_isDamaged)
        {
            // The caller gets what came before the damage first.
            return hasOutput ? false : throw Damaged();
        }
        if (_status == OperationStatus.Done)
        {
            return false;
        }

        // Without place for more, the decoder can still have bytes from the last chunk.
        var hasMore = _status == OperationStatus.DestinationTooSmall;
        ReadOnlySpan<byte> content;
        try
        {
            if (!TryGetContent(file, out content) && !hasMore)
            {
                return false;
            }
        }
        catch (BitmapDecodeException) when (hasOutput || hasMore)
        {
            // The next chunk is damaged, which the next call finds again. The caller gets what came before it first.
            content = default;
            if (!hasMore)
            {
                return false;
            }
        }
        _status = _decoder.Decompress(content, destination, out var consumed, out count);
        _position += consumed;
        if (_status == OperationStatus.InvalidData && !content.IsEmpty)
        {
            _isDamaged = true;
            return count > 0 || TryDecompress(file, destination, hasOutput, out count);
        }

        // Nothing went in and nothing came out: there is no more.
        return consumed > 0 || count > 0;
    }

    private bool TryReadByte(ReadOnlySpan<byte> file, out byte value)
    {
        value = 0;
        if (!TryGetContent(file, out var content))
        {
            return false;
        }
        value = content[0];
        _position++;
        return true;
    }

    // Gets what has arrived of the current chunk, or of the next one if all of it was read.
    private bool TryGetContent(ReadOnlySpan<byte> file, out ReadOnlySpan<byte> content)
    {
        content = default;
        while (_position >= _contentEnd)
        {
            if (_contentEnd >= 0)
            {
                // The next chunk begins after the checksum.
                if (_contentEnd + 4 > file.Length)
                {
                    return false;
                }
                _chunk = (int)_contentEnd + 4;
                _contentEnd = -1;
            }
            if (file.Length - _chunk < 8)
            {
                return false;
            }
            if (PngHeader.GetType(file, _chunk) != _type)
            {
                IsAtEnd = true;
                return false;
            }
            _position = _chunk + 8 + _prefixLength;
            _contentEnd = _chunk + 8L + PngHeader.GetLength(file, _chunk);
            _isChecked = !hasChecks;
            CheckChunk(file);
        }
        var end = (int)Math.Min(_contentEnd, file.Length);
        content = _position < end ? file[_position..end] : default;
        return !content.IsEmpty;
    }

    // Compares the checksum as soon as all of the chunk is there. Its bytes can be used before, because a file can have a single chunk.
    private void CheckChunk(ReadOnlySpan<byte> file)
    {
        if (!_isChecked && _contentEnd + 4 <= file.Length)
        {
            if (!PngHeader.IsChecksumRight(file, _chunk, (int)_contentEnd - _chunk - 8))
            {
                throw PngHeader.Damaged($"The checksum of the pixels, in a chunk {PngHeader.GetName(_type)}, is wrong.");
            }
            _isChecked = true;
        }
    }

    private static BitmapDecodeException Damaged() => PngHeader.Damaged("Its pixels cannot be decompressed.");
}
