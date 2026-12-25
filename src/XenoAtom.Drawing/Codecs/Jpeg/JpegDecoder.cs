// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Decodes the pixels of a JPEG file.</summary>
/// <remarks>
/// If the first scan has everything, each row of units goes from bits to pixels at once, and only these samples are in memory. Progressive files
/// and those with a scan for each component need the coefficients of the whole image first.
/// </remarks>
internal static class JpegDecoder
{
    // Files have about ten. Each one goes over all blocks, even if it has only a few bytes.
    private const int MaxScanCount = 256;

    public static Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        var reader = JpegReader.TryOpen(data) ?? throw Truncated();
        var orientation = options.IgnoreOrientation ? BitmapOrientation.Normal : reader.Orientation;

        // Turning exchanges width and height, in both directions.
        var scale = GetScale(reader.Size, orientation.Turn(options.MinimumSize));
        var size = new Size32(JpegComponent.DivideUp((long)reader.Size.Width * scale, 8), JpegComponent.DivideUp((long)reader.Size.Height * scale, 8));

        long blockCount = 0;
        foreach (var component in reader.Components)
        {
            blockCount += (long)component.Blocks.Width * component.Blocks.Height;
        }
        var isDirect = !reader.IsProgressive && reader.Scan.Length == reader.Components.Length;
        options.ThrowIfTooLarge(reader.Size, UprightBitmapBuilder.GetMemory(size, options.Format) + (isDirect ? 0 : JpegCoefficients.GetMemory(reader)));

        // Refuse a file that promises more pixels than its bytes can give, before memory is allocated for them. Each block has a bit at least.
        if (data.Length * 8L < blockCount)
        {
            throw Truncated();
        }

        var isGray = reader.Colors == JpegColors.Gray;
        var profile = options.GetProfile(reader.GetProfile(data), isGray);
        var coefficients = isDirect ? null : DecodeCoefficients(data, reader, cancellationToken);
        using var writer = new RowWriter(size, isGray ? RowLayout.Gray8 : RowLayout.Rgbx8, orientation, options.Format, profile);
        using var output = new JpegOutput(reader, size, scale, writer);
        if (coefficients is null)
        {
            DecodeDirectly(data, reader, output, cancellationToken);
        }
        else
        {
            coefficients.Transform(output, cancellationToken);
        }
        return writer.ToBitmap();
    }

    // The smallest of 1, 2, 4 and 8 eighths that still gives enough pixels.
    private static int GetScale(Size32 size, Size32 minimumSize)
    {
        if (minimumSize == default)
        {
            return 8;
        }
        var scale = 1;
        while (scale < 8 && (JpegComponent.DivideUp((long)size.Width * scale, 8) < minimumSize.Width || JpegComponent.DivideUp((long)size.Height * scale, 8) < minimumSize.Height))
        {
            scale *= 2;
        }
        return scale;
    }

    private static BitmapDecodeException Truncated() => JpegReader.Damaged("Some of its pixels are missing.");

    private static void DecodeDirectly(ReadOnlySpan<byte> data, JpegReader reader, JpegOutput output, CancellationToken cancellationToken)
    {
        var bits = new JpegBitReader(data, reader.Position);
        var restarts = new Restarts(reader.RestartInterval);
        Span<int> previousDc = stackalloc int[4];
        Span<short> block = stackalloc short[64];
        previousDc.Clear();
        block.Clear();
        var parts = Part.Create(reader);
        for (var unitRow = 0; unitRow < output.UnitRowCount; unitRow++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var unit = 0; unit < output.UnitsPerRow; unit++)
            {
                restarts.Next(ref bits, previousDc);
                for (var i = 0; i < parts.Length; i++)
                {
                    ref readonly var part = ref parts[i];
                    var plane = output.Planes[part.ComponentIndex];
                    var samples = plane.Samples;
                    var (stride, size) = (plane.Stride, plane.BlockSize);
                    for (var y = 0; y < part.Vertical; y++)
                    {
                        for (var x = 0; x < part.Horizontal; x++)
                        {
                            var last = bits.ReadBlock(block, ref previousDc[i], part.DcTable!, part.AcTable!);
                            if (last < 0)
                            {
                                throw NoCode();
                            }
                            JpegInverseTransform.Transform(block, part.Factors, last, size, samples[((y * stride + unit * part.Horizontal + x) * size)..], stride);
                            if (last == 0)
                            {
                                block[0] = 0;
                            }
                            else
                            {
                                block.Clear();
                            }
                        }
                    }
                }
            }
            if (bits.IsExhausted)
            {
                throw Truncated();
            }
            output.EndUnitRow();
        }
    }

    private static BitmapDecodeException NoCode() => JpegReader.Damaged("Its pixels have a code that does not exist.");

    private static JpegCoefficients DecodeCoefficients(ReadOnlySpan<byte> data, JpegReader reader, CancellationToken cancellationToken)
    {
        var coefficients = new JpegCoefficients(reader);
        var scanCount = 0;
        JpegReader.Result next;
        do
        {
            if (++scanCount > MaxScanCount)
            {
                throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG file has more than {MaxScanCount} scans.");
            }
            var position = DecodeScan(data, reader, coefficients, cancellationToken);
            next = reader.ReadNext(data, position);
        }
        while (next == JpegReader.Result.Scan);

        // A file can leave out details, even if this is rare. Without the mark of the end, nobody knows whether it wanted to.
        foreach (var component in reader.Components)
        {
            if (component.KnownBits[0] < 0 || (next != JpegReader.Result.End && component.KnownBits.ContainsAnyExcept((sbyte)0)))
            {
                throw Truncated();
            }
        }
        return coefficients;
    }

    private static int DecodeScan(ReadOnlySpan<byte> data, JpegReader reader, JpegCoefficients coefficients, CancellationToken cancellationToken)
    {
        var bits = new JpegBitReader(data, reader.Position);
        var restarts = new Restarts(reader.RestartInterval);
        Span<int> previousDc = stackalloc int[4];
        previousDc.Clear();
        var parts = Part.Create(reader);
        var (first, end) = (reader.Band.First, reader.Band.Last + 1);
        var (previousBit, low) = reader.Bits;

        // A scan of a single component has its blocks row by row, without those that only fill up units.
        var isSingle = parts.Length == 1;
        var component = reader.Scan[0].Component;
        var (unitsPerRow, unitRowCount) = isSingle ? component.Blocks : new Size32(component.AllBlocks.Width / component.Horizontal, component.AllBlocks.Height / component.Vertical);
        for (var unitRow = 0; unitRow < unitRowCount; unitRow++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var unit = 0; unit < unitsPerRow; unit++)
            {
                restarts.Next(ref bits, previousDc);
                for (var i = 0; i < parts.Length; i++)
                {
                    ref readonly var part = ref parts[i];
                    var (horizontal, vertical) = isSingle ? (1, 1) : (part.Horizontal, part.Vertical);
                    for (var y = 0; y < vertical; y++)
                    {
                        for (var x = 0; x < horizontal; x++)
                        {
                            var block = coefficients.GetBlock(part.ComponentIndex, unit * horizontal + x, unitRow * vertical + y);
                            bool isValid;
                            if (!reader.IsProgressive)
                            {
                                isValid = bits.ReadBlock(block, ref previousDc[i], part.DcTable!, part.AcTable!) >= 0;
                            }
                            else if (first > 0)
                            {
                                isValid = previousBit == 0 ? bits.ReadAcFirst(block, part.AcTable!, first, end, low) : bits.ReadAcNext(block, part.AcTable!, first, end, low);
                            }
                            else if (previousBit == 0)
                            {
                                isValid = bits.ReadDcFirst(ref block[0], ref previousDc[i], part.DcTable!, low);
                            }
                            else
                            {
                                bits.ReadDcNext(ref block[0], low);
                                isValid = true;
                            }
                            if (!isValid)
                            {
                                throw NoCode();
                            }
                        }
                    }
                }
            }
            if (bits.IsExhausted)
            {
                throw Truncated();
            }
        }
        return bits.Position;
    }

    /// <summary>One component of a scan.</summary>
    [StructLayout(LayoutKind.Auto)]
    private readonly struct Part
    {
        public required int ComponentIndex { get; init; }

        public required int Horizontal { get; init; }

        public required int Vertical { get; init; }

        public required short[] Factors { get; init; }

        // The scan was checked: it has the tables that it needs.
        public required JpegHuffmanTable? DcTable { get; init; }

        public required JpegHuffmanTable? AcTable { get; init; }

        public static Part[] Create(JpegReader reader) => Array.ConvertAll(reader.Scan, scan => new Part
        {
            ComponentIndex = Array.IndexOf(reader.Components, scan.Component),
            Horizontal = scan.Component.Horizontal,
            Vertical = scan.Component.Vertical,
            Factors = scan.Component.Quantization!,
            DcTable = reader.DcTables[scan.DcTable],
            AcTable = reader.AcTables[scan.AcTable],
        });
    }

    /// <summary>Counts the units between the marks where decoding starts again.</summary>
    private struct Restarts
    {
        private readonly int _interval;

        // Without an interval, this goes down from 0 and is never 0 again: an image has fewer than 2^31 units.
        private int _rest;
        private int _index;

        public Restarts(int interval)
        {
            _interval = interval;
            _rest = interval;
        }

        /// <summary>Call this before each unit.</summary>
        public void Next(ref JpegBitReader bits, scoped Span<int> previousDc)
        {
            if (_rest-- == 0 && _interval > 0)
            {
                if (!bits.TryRestart(_index))
                {
                    throw JpegReader.Damaged("A part of its pixels is missing or damaged.");
                }
                previousDc.Clear();
                _index = (_index + 1) & 7;
                _rest = _interval - 1;
            }
        }
    }
}
