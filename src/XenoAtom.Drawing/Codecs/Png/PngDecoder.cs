// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Decodes the pixels of a PNG file.</summary>
internal static class PngDecoder
{
    // How many bytes of rows are decompressed at a time. They stay in the cache of a core.
    private const int BatchLength = 64 * 1024;

    // The best that Deflate can do: 258 bytes of the image from 2 bits of the file.
    private const int MaxCompression = 1032;

    /// <summary>The seven passes of an interlaced image: the first pixel, and the distance to the next one.</summary>
    private static ReadOnlySpan<(byte X, byte Y, byte StepX, byte StepY)> Passes => new (byte, byte, byte, byte)[]
    {
        (0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2),
    };

    public static Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        var header = PngHeader.Read(data);
        var size = header.Size;
        var layout = PngSamples.GetLayout(header);
        var interlacedLength = header.IsInterlaced ? (long)size.Width * size.Height * layout.BytesPerPixel : 0;
        options.ThrowIfTooLarge(size, UprightBitmapBuilder.GetMemory(size, options.Format) + interlacedLength);

        // Refuse a file that promises more pixels than its bytes can give, before memory is allocated for them.
        var (end, compressedLength) = header.CheckData(data);
        if (compressedLength * MaxCompression < GetRawLength(header))
        {
            throw Truncated();
        }

        var orientation = options.IgnoreOrientation ? BitmapOrientation.Normal : header.Orientation;
        var profile = options.GetProfile(header.Profile, layout.IsGray);
        using var writer = new RowWriter(size, layout, orientation, options.Format, profile);
        DecodeRows(data[..end], header, writer, cancellationToken);
        return writer.ToBitmap();
    }

    /// <summary>Decodes the samples as they are in the file, in the layout of <see cref="PngSamples.GetLayout"/>.</summary>
    /// <param name="data">The file up to the end that <see cref="PngHeader.CheckData"/> gives. Only chunks with pixels follow the header.</param>
    /// <param name="header">The header of the file.</param>
    /// <param name="sink">Where the rows go.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    internal static unsafe void DecodeRows(ReadOnlySpan<byte> data, PngHeader header, RowSink sink, CancellationToken cancellationToken)
    {
        fixed (byte* start = data)
        {
            using var stream = new ZLibStream(new PngDataStream(start, data.Length, header.DataStart), CompressionMode.Decompress);
            try
            {
                if (header.IsInterlaced)
                {
                    DecodeInterlaced(header, stream, sink, cancellationToken);
                }
                else
                {
                    foreach (var row in new RowReader(header, header.Size, stream, cancellationToken))
                    {
                        PngSamples.Expand(header, row, sink.GetRow());
                        sink.EndRow();
                    }
                }

                // Only at its end, the decompression compares its checksum.
                stream.ReadByte();
            }
            catch (Exception e) when (e is InvalidDataException or IOException)
            {
                // The file is in memory, so an IOException comes only from zlib, such as when it wants a dictionary.
                throw PngHeader.Damaged("Its pixels cannot be decompressed.", e);
            }
        }
    }

    private static BitmapDecodeException Truncated() => PngHeader.Damaged("Some of its pixels are missing.");

    private static void DecodeInterlaced(PngHeader header, Stream stream, RowSink sink, CancellationToken cancellationToken)
    {
        var (width, height) = header.Size;
        var bytesPerPixel = PngSamples.GetLayout(header).BytesPerPixel;
        var stride = width * bytesPerPixel;
        var length = (long)stride * height;
        if (length > Array.MaxLength)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, "An interlaced PNG file cannot be so large.");
        }

        var image = ArrayPool<byte>.Shared.Rent((int)length);
        var passRow = ArrayPool<byte>.Shared.Rent(stride);
        try
        {
            foreach (var (startX, startY, stepX, stepY) in Passes)
            {
                var passSize = GetPassSize(header.Size, startX, startY, stepX, stepY);
                if (passSize.IsEmpty)
                {
                    continue;
                }

                var y = startY * stride;
                foreach (var row in new RowReader(header, passSize, stream, cancellationToken))
                {
                    var pixels = passRow.AsSpan(0, passSize.Width * bytesPerPixel);
                    PngSamples.Expand(header, row, pixels);
                    Scatter(pixels, image.AsSpan(y, stride), startX * bytesPerPixel, stepX * bytesPerPixel, bytesPerPixel);
                    y += stepY * stride;
                }
            }

            for (var y = 0; y < height; y++)
            {
                image.AsSpan(y * stride, stride).CopyTo(sink.GetRow());
                sink.EndRow();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(passRow);
            ArrayPool<byte>.Shared.Return(image);
        }
    }

    private static void Scatter(ReadOnlySpan<byte> pixels, Span<byte> row, int start, int step, int bytesPerPixel)
    {
        for (var from = 0; from < pixels.Length; from += bytesPerPixel)
        {
            pixels.Slice(from, bytesPerPixel).CopyTo(row[start..]);
            start += step;
        }
    }

    private static Size32 GetPassSize(Size32 size, int startX, int startY, int stepX, int stepY)
        => new((size.Width - startX + stepX - 1) / stepX, (size.Height - startY + stepY - 1) / stepY);

    // The number of bytes of all rows with the names of their filters.
    private static long GetRawLength(PngHeader header)
    {
        if (!header.IsInterlaced)
        {
            return (header.GetRowLength(header.Size.Width) + 1L) * header.Size.Height;
        }

        var length = 0L;
        foreach (var (startX, startY, stepX, stepY) in Passes)
        {
            var size = GetPassSize(header.Size, startX, startY, stepX, stepY);
            if (!size.IsEmpty)
            {
                length += (header.GetRowLength(size.Width) + 1L) * size.Height;
            }
        }
        return length;
    }

    /// <summary>Decompresses the rows of an image, or of one pass of it, and removes their filters.</summary>
    private ref struct RowReader : IDisposable
    {
        private readonly Stream _stream;
        private readonly CancellationToken _cancellationToken;
        private readonly int _bytesPerPixel;

        // The filter and the bytes of a row.
        private readonly int _rowLength;
        private readonly int _rowsPerBatch;

        // The row above the first one, and then the rows of a batch.
        private readonly byte[] _buffer;
        private int _remainingRows;
        private int _rowsInBatch;
        private int _row;

        public RowReader(PngHeader header, Size32 size, Stream stream, CancellationToken cancellationToken)
        {
            _stream = stream;
            _cancellationToken = cancellationToken;
            _bytesPerPixel = Math.Max(1, header.Channels * header.BitDepth / 8);
            _rowLength = header.GetRowLength(size.Width) + 1;
            _rowsPerBatch = Math.Clamp(BatchLength / _rowLength, 1, size.Height);
            _remainingRows = size.Height;
            _buffer = ArrayPool<byte>.Shared.Rent((_rowsPerBatch + 1) * _rowLength);
            _buffer.AsSpan(0, _rowLength).Clear();
        }

        public readonly RowReader GetEnumerator() => this;

        public readonly ReadOnlySpan<byte> Current => _buffer.AsSpan(_row * _rowLength + 1, _rowLength - 1);

        public bool MoveNext()
        {
            if (_row == _rowsInBatch)
            {
                if (_remainingRows == 0)
                {
                    return false;
                }
                _cancellationToken.ThrowIfCancellationRequested();

                // The last row of a batch is above the first one of the next.
                _buffer.AsSpan(_row * _rowLength, _rowLength).CopyTo(_buffer);
                _row = 0;
                _rowsInBatch = Math.Min(_rowsPerBatch, _remainingRows);
                _remainingRows -= _rowsInBatch;
                var batch = _buffer.AsSpan(_rowLength, _rowsInBatch * _rowLength);
                if (_stream.ReadAtLeast(batch, batch.Length, throwOnEndOfStream: false) != batch.Length)
                {
                    throw Truncated();
                }
            }

            _row++;
            var row = _buffer.AsSpan(_row * _rowLength, _rowLength);
            var above = _buffer.AsSpan((_row - 1) * _rowLength + 1, _rowLength - 1);
            if (!PngFilters.TryRemove(row[0], row[1..], above, _bytesPerPixel))
            {
                throw PngHeader.Damaged($"A row has the filter {row[0]}, which does not exist.");
            }
            return true;
        }

        public readonly void Dispose() => ArrayPool<byte>.Shared.Return(_buffer);
    }

    /// <summary>The contents of the chunks with pixels, one after the other. <see cref="PngHeader.CheckData"/> has checked them.</summary>
    private sealed unsafe class PngDataStream(byte* data, int length, int position) : Stream
    {
        // The position of the next chunk, and what is left of the current one.
        private int _nextChunk = position;
        private int _contentStart;
        private int _contentLength;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(Span<byte> buffer)
        {
            var file = new ReadOnlySpan<byte>(data, length);
            while (_contentLength == 0)
            {
                if (_nextChunk == file.Length)
                {
                    return 0;
                }
                _contentStart = _nextChunk + 8;
                _contentLength = PngHeader.GetChunk(file, _nextChunk).Length;
                _nextChunk = _contentStart + _contentLength + 4;
            }

            var count = Math.Min(buffer.Length, _contentLength);
            file.Slice(_contentStart, count).CopyTo(buffer);
            _contentStart += count;
            _contentLength -= count;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
