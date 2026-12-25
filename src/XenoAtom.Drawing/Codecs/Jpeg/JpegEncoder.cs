// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Writes a bitmap as a JPEG file.</summary>
/// <remarks>It is the baseline method with the standard tables. All bytes are those that <c>cjpeg</c> writes for the same pixels and options.</remarks>
internal static class JpegEncoder
{
    /// <summary>The largest width and height that a file can have.</summary>
    private const int MaxSize = 65500;

    public static void Encode(Bitmap bitmap, JpegEncodeOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        if (bitmap.Alpha != BitmapAlpha.Opaque)
        {
            throw new NotSupportedException($"JPEG has no transparency, but the bitmap has the alpha {bitmap.Alpha}. Draw it over a color first, or create an opaque bitmap from its pixels.");
        }
        if (bitmap.Format is not (BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Gray8Srgb or BitmapFormat.Rgb10Srgb))
        {
            throw new NotSupportedException($"A bitmap with the format {bitmap.Format} cannot be written as JPEG yet.");
        }
        if (bitmap.Width > MaxSize || bitmap.Height > MaxSize)
        {
            throw new NotSupportedException($"The bitmap has {bitmap.Width} × {bitmap.Height} pixels. JPEG allows {MaxSize} × {MaxSize}.");
        }

        var isGray = bitmap.Format == BitmapFormat.Gray8Srgb;
        var (horizontal, vertical) = isGray ? (1, 1) : options.Subsampling switch
        {
            JpegSubsampling.Chroma420 => (2, 2),
            JpegSubsampling.Chroma422 => (2, 1),
            _ => (1, 1),
        };
        ReadOnlySpan<JpegStandardTables> tables = isGray ? [JpegStandardTables.Luminance] : [JpegStandardTables.Luminance, JpegStandardTables.Chrominance];

        // No density, but square pixels.
        destination.Write((ReadOnlySpan<byte>)[0xFF, 0xD8]);
        WriteSegment(destination, 0xE0, [.. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        var transforms = new JpegForwardTransform[tables.Length];
        for (var i = 0; i < tables.Length; i++)
        {
            var factors = tables[i].GetFactors(options.Quality);
            WriteSegment(destination, 0xDB, [(byte)i, .. factors]);
            transforms[i] = new(factors);
        }

        var (width, height) = bitmap.Size;
        var sampling = (byte)(horizontal << 4 | vertical);
        ReadOnlySpan<byte> frame = [8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width];
        WriteSegment(destination, 0xC0, isGray ? [.. frame, 1, 1, sampling, 0] : [.. frame, 3, 1, sampling, 0, 2, 0x11, 1, 3, 0x11, 1]);
        for (var i = 0; i < tables.Length; i++)
        {
            WriteSegment(destination, 0xC4, [(byte)i, .. tables[i].DcCounts, .. JpegStandardTables.DcSymbols]);
            WriteSegment(destination, 0xC4, [(byte)(0x10 | i), .. tables[i].AcCounts, .. tables[i].AcSymbols]);
        }
        WriteSegment(destination, 0xDA, isGray ? [1, 1, 0, 0, 63, 0] : [3, 1, 0, 2, 0x11, 3, 0x11, 0, 63, 0]);
        WritePixels(bitmap, horizontal, vertical, tables, transforms, destination, cancellationToken);
        destination.Write((ReadOnlySpan<byte>)[0xFF, 0xD9]);
    }

    private static void WriteSegment(IBufferWriter<byte> destination, byte marker, scoped ReadOnlySpan<byte> content)
    {
        var segment = destination.GetSpan(content.Length + 4);
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment[2..], (ushort)(content.Length + 2));
        content.CopyTo(segment[4..]);
        destination.Advance(content.Length + 4);
    }

    private static void WritePixels(Bitmap bitmap, int horizontal, int vertical, ReadOnlySpan<JpegStandardTables> tables, JpegForwardTransform[] transforms,
        IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        // The samples of a row of units, for each component. All rows have the same length, also if a component needs only a half.
        var unitCount = JpegComponent.DivideUp(bitmap.Width, 8 * horizontal);
        var unitRowCount = JpegComponent.DivideUp(bitmap.Height, 8 * vertical);
        var componentCount = bitmap.Format == BitmapFormat.Gray8Srgb ? 1 : 3;
        var stride = unitCount * 8 * horizontal;
        var planeLength = stride * 8 * vertical;
        var pool = ArrayPool<byte>.Shared;
        var samples = pool.Rent(planeLength * componentCount);
        var wideRows = pool.Rent(stride * 4);
        var pixels = pool.Rent(bitmap.Width * 4);
        try
        {
            var bits = new JpegBitWriter(destination);
            Span<int> previousDc = [0, 0, 0];
            Span<short> block = stackalloc short[64];
            for (var unitRow = 0; unitRow < unitRowCount; unitRow++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadRows(bitmap, unitRow * 8 * vertical, horizontal, vertical, stride, samples, planeLength, wideRows, pixels);
                for (var unit = 0; unit < unitCount; unit++)
                {
                    for (var i = 0; i < componentCount; i++)
                    {
                        var isLuminance = i == 0;
                        var (blocksX, blocksY) = isLuminance ? (horizontal, vertical) : (1, 1);
                        var table = tables[isLuminance ? 0 : 1];
                        var transform = transforms[isLuminance ? 0 : 1];
                        for (var y = 0; y < blocksY; y++)
                        {
                            for (var x = 0; x < blocksX; x++)
                            {
                                var column = unit * blocksX + x;
                                if (isLuminance && (column * 8 >= bitmap.Width || (unitRow * blocksY + y) * 8 >= bitmap.Height))
                                {
                                    // Nobody sees this block. It costs the least when it is like the one before.
                                    block.Clear();
                                    block[0] = (short)previousDc[i];
                                }
                                else
                                {
                                    transform.Transform(samples.AsSpan(i * planeLength + (y * stride + column) * 8), stride, block);
                                }
                                bits.WriteBlock(block, ref previousDc[i], table.DcCodes, table.AcCodes);
                            }
                        }
                    }
                }
            }
            bits.Complete();
        }
        finally
        {
            pool.Return(samples);
            pool.Return(wideRows);
            pool.Return(pixels);
        }
    }

    // Makes the samples of a row of units. Those outside of the image are copies of the nearest ones.
    private static void ReadRows(Bitmap bitmap, int firstRow, int horizontal, int vertical, int stride, Span<byte> samples, int planeLength, Span<byte> wideRows, Span<byte> pixels)
    {
        var width = bitmap.Width;
        var count = Math.Min(8 * vertical, bitmap.Height - firstRow);
        var isGray = bitmap.Format == BitmapFormat.Gray8Srgb;
        for (var y = 0; y < count; y++)
        {
            var row = samples.Slice(y * stride, stride);
            var source = bitmap.GetRow(firstRow + y);
            if (isGray)
            {
                source.CopyTo(row);
                row[width..].Fill(row[width - 1]);
                continue;
            }

            if (bitmap.Format == BitmapFormat.Rgb10Srgb)
            {
                PixelKernels.Rgb10ToRgba8(source, pixels);
                source = pixels[..(4 * width)];
            }

            // Two rows of colors at most become a single one.
            var isWide = horizontal == 1;
            var cb = isWide ? samples.Slice(planeLength + y * stride, stride) : wideRows.Slice(y % vertical * stride, stride);
            var cr = isWide ? samples.Slice(2 * planeLength + y * stride, stride) : wideRows.Slice((2 + y % vertical) * stride, stride);
            JpegKernels.RgbxToYCbCr(source, bitmap.Format != BitmapFormat.Bgra8Srgb, row, cb, cr);
            row[width..].Fill(row[width - 1]);
            cb[width..].Fill(cb[width - 1]);
            cr[width..].Fill(cr[width - 1]);
            if (isWide)
            {
                continue;
            }

            for (var i = 0; i < 2; i++)
            {
                var wide = wideRows.Slice(2 * i * stride, 2 * stride);
                var target = samples.Slice((1 + i) * planeLength + y / vertical * stride, stride / 2);
                if (vertical == 1)
                {
                    JpegKernels.HalveWidth(wide[..stride], target);
                }
                else if (y % 2 == 1)
                {
                    JpegKernels.HalveBoth(wide[..stride], wide[stride..], target);
                }
                else if (y == count - 1)
                {
                    JpegKernels.HalveBoth(wide[..stride], wide[..stride], target);
                }
            }
        }

        for (var i = 0; i < (isGray ? 1 : 3); i++)
        {
            var plane = samples.Slice(i * planeLength, planeLength);
            var (rowCount, neededCount) = i == 0 ? (count, 8 * vertical) : (JpegComponent.DivideUp(count, vertical), 8);
            for (var y = rowCount; y < neededCount; y++)
            {
                plane.Slice((rowCount - 1) * stride, stride).CopyTo(plane[(y * stride)..]);
            }
        }
    }
}
