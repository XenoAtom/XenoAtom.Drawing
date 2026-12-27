// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Writes a bitmap as a PNG file.</summary>
internal static class PngEncoder
{
    private const int ChunkLength = 64 * 1024;

    public static void Encode(Bitmap bitmap, PngEncodeOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var (colorType, bitDepth) = bitmap.Format switch
        {
            BitmapFormat.Gray8Srgb => (PngColorType.Gray, 8),
            BitmapFormat.Rgb10Srgb => (PngColorType.Rgb, 16),
            BitmapFormat.RgbaF16Linear => (bitmap.Alpha == BitmapAlpha.Opaque ? PngColorType.Rgb : PngColorType.Rgba, 16),
            _ => (bitmap.Alpha == BitmapAlpha.Opaque ? PngColorType.Rgb : PngColorType.Rgba, 8),
        };
        var bytesPerPixel = (colorType switch { PngColorType.Gray => 1, PngColorType.Rgb => 3, _ => 4 }) * bitDepth / 8;

        destination.Write(PngHeader.Signature);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, bitmap.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], bitmap.Height);
        header[8] = (byte)bitDepth;
        header[9] = (byte)colorType;
        header[10..].Clear();
        WriteChunk(destination, "IHDR"u8, header);

        if (bitmap.Format == BitmapFormat.Rgba8DisplayP3)
        {
            WriteChunk(destination, "cICP"u8, [12, 13, 0, 1]); // Its primaries, the curve of sRGB, red, green and blue, and the full range
        }
        else
        {
            // The colors are those of sRGB. The byte says to keep them as they look, not as they are measured.
            WriteChunk(destination, "sRGB"u8, [0]);
        }
        WritePixels(bitmap, colorType, bytesPerPixel, options, destination, cancellationToken);
        WriteChunk(destination, "IEND"u8, []);
    }

    private static void WritePixels(Bitmap bitmap, PngColorType colorType, int bytesPerPixel, PngEncodeOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        // Two rows, and the filtered one with the number of its filter: the best until now, and the next candidate.
        var length = checked(bitmap.Width * bytesPerPixel);
        var pool = ArrayPool<byte>.Shared;
        var row = pool.Rent(length);
        var above = pool.Rent(length);
        var best = pool.Rent(length + 1);
        var next = pool.Rent(length + 1);

        // A file has no linear light, and its colors are not multiplied by the alpha.
        var colors = bitmap.Format.IsLinear || bitmap.Alpha is BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded ? new Color[bitmap.Width] : null;
        try
        {
            above.AsSpan(0, length).Clear();
            using var chunks = new ChunkStream(destination);
            var compression = new ZLibCompressionOptions
            {
                CompressionLevel = options.CompressionLevel,
                CompressionStrategy = options.Filter == PngFilter.None ? ZLibCompressionStrategy.Default : ZLibCompressionStrategy.Filtered,
            };
            using (var stream = new ZLibStream(chunks, compression, leaveOpen: true))
            {
                for (var y = 0; y < bitmap.Height; y++)
                {
                    if (y % 16 == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    ReadRow(bitmap, y, colorType, colors, row.AsSpan(0, length));
                    if (options.Filter == PngFilter.Adaptive)
                    {
                        var smallest = long.MaxValue;
                        for (var filter = 0; filter < PngFilters.Count; filter++)
                        {
                            var sum = PngFilters.Apply(filter, row.AsSpan(0, length), above, bytesPerPixel, next.AsSpan(1));
                            if (sum < smallest)
                            {
                                smallest = sum;
                                next[0] = (byte)filter;
                                (best, next) = (next, best);
                            }
                        }
                    }
                    else
                    {
                        var filter = options.Filter - PngFilter.None;
                        best[0] = (byte)filter;
                        PngFilters.Apply(filter, row.AsSpan(0, length), above, bytesPerPixel, best.AsSpan(1));
                    }
                    stream.Write(best, 0, length + 1);
                    (row, above) = (above, row);
                }
            }
            chunks.Flush();
        }
        finally
        {
            pool.Return(row);
            pool.Return(above);
            pool.Return(best);
            pool.Return(next);
        }
    }

    // Writes the samples of a row as the file has them.
    private static void ReadRow(Bitmap bitmap, int y, PngColorType colorType, Color[]? colors, Span<byte> row)
    {
        var pixels = bitmap.GetRow(y);
        if (colors is not null)
        {
            ColorKernels.Read(pixels, bitmap.Format, bitmap.Alpha, colors);
            if (bitmap.Format.IsLinear)
            {
                Write16(colors, colorType == PngColorType.Rgba ? 4 : 3, row);
            }
            else
            {
                ColorKernels.Write(colors, bitmap.Format == BitmapFormat.Rgba8DisplayP3 ? bitmap.Format : BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, row);
            }
            return;
        }

        switch (bitmap.Format)
        {
            case BitmapFormat.Rgb10Srgb:
                var packed = MemoryMarshal.Cast<byte, uint>(pixels);
                for (var x = 0; x < packed.Length; x++)
                {
                    var color = packed[x];
                    var samples = row.Slice(x * 6, 6);
                    BinaryPrimitives.WriteUInt16BigEndian(samples, Widen(color & 1023));
                    BinaryPrimitives.WriteUInt16BigEndian(samples[2..], Widen(color >> 10 & 1023));
                    BinaryPrimitives.WriteUInt16BigEndian(samples[4..], Widen(color >> 20 & 1023));
                }
                break;
            case BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3 when colorType == PngColorType.Rgb:
                PixelKernels.Rgba8ToRgb8(pixels, row, isRedFirst: bitmap.Format != BitmapFormat.Bgra8Srgb);
                break;
            case BitmapFormat.Bgra8Srgb:
                PixelKernels.SwapRedBlue(pixels, row);
                break;
            default:
                pixels.CopyTo(row);
                break;
        }

        // 10 bits become 16, rounded.
        static ushort Widen(uint value) => (ushort)((value * 65535 + 511) / 1023);
    }

    // Encodes colors for sRGB with 16 bits.
    private static void Write16(ReadOnlySpan<Color> colors, int channels, Span<byte> row)
    {
        for (var x = 0; x < colors.Length; x++)
        {
            var (red, green, blue) = colors[x].ToEncodedSrgb();
            var samples = row.Slice(x * channels * 2, channels * 2);
            BinaryPrimitives.WriteUInt16BigEndian(samples, Round(red));
            BinaryPrimitives.WriteUInt16BigEndian(samples[2..], Round(green));
            BinaryPrimitives.WriteUInt16BigEndian(samples[4..], Round(blue));
            if (channels == 4)
            {
                BinaryPrimitives.WriteUInt16BigEndian(samples[6..], Round(colors[x].A));
            }
        }

        // NaN becomes 0.
        static ushort Round(float value) => (ushort)(Math.Clamp(value, 0.0, 1.0) * 65535 + 0.5);
    }

    private static void WriteChunk(IBufferWriter<byte> destination, ReadOnlySpan<byte> type, ReadOnlySpan<byte> content)
    {
        Debug.Assert(type.Length == 4);
        var chunk = destination.GetSpan(content.Length + 12);
        BinaryPrimitives.WriteInt32BigEndian(chunk, content.Length);
        type.CopyTo(chunk[4..]);
        content.CopyTo(chunk[8..]);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[(content.Length + 8)..], Crc32.Compute(chunk.Slice(4, content.Length + 4)));
        destination.Advance(content.Length + 12);
    }

    /// <summary>Cuts what is written into it into chunks with pixels.</summary>
    private sealed class ChunkStream(IBufferWriter<byte> destination) : Stream
    {
        private readonly byte[] _buffer = ArrayPool<byte>.Shared.Rent(ChunkLength);
        private int _length;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                var count = Math.Min(buffer.Length, ChunkLength - _length);
                buffer[..count].CopyTo(_buffer.AsSpan(_length));
                buffer = buffer[count..];
                _length += count;
                if (_length == ChunkLength)
                {
                    WriteChunk();
                }
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        /// <summary>Writes the last chunk. The stream above also calls it, but only at its end.</summary>
        public override void Flush() => WriteChunk();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ArrayPool<byte>.Shared.Return(_buffer);
            }
            base.Dispose(disposing);
        }

        private void WriteChunk()
        {
            if (_length > 0)
            {
                PngEncoder.WriteChunk(destination, "IDAT"u8, _buffer.AsSpan(0, _length));
                _length = 0;
            }
        }
    }
}
