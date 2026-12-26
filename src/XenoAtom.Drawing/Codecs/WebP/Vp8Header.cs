// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>What the first partition of a VP8 image says about all macroblocks, before it says something about each of them.</summary>
internal sealed class Vp8Header
{
    /// <summary>The number of bytes that are not compressed, with the size of the image.</summary>
    public const int Length = 10;

    /// <summary>The number of groups of macroblocks that can have settings of their own.</summary>
    public const int SegmentCount = 4;

    private const int MaxPartitionCount = 8;

    // Whatever the probabilities are, no macroblock can say its modes with less than 3.3 bits of the first partition.
    private const int MinBitsPerBlock = 3;

    // The probabilities for each plane and position. One more position follows, where nothing is read.
    private const int PlaneStride = 17 * Vp8BoolReader.PositionStride;

    private readonly byte[] _probabilities = new byte[Vp8Tables.PlaneCount * PlaneStride];
    private readonly Factors[] _factors = new Factors[SegmentCount];
    private readonly Vp8LoopFilter.Strength[] _strengths = new Vp8LoopFilter.Strength[SegmentCount * 2];
    private readonly Vp8BoolReader[] _partitions = new Vp8BoolReader[MaxPartitionCount];
    private readonly byte[] _segmentProbabilities = new byte[SegmentCount - 1];

    /// <summary>What the coefficients of a macroblock are multiplied by.</summary>
    public readonly record struct Factors(int LumaDc, int LumaAc, int SecondDc, int SecondAc, int ColorDc, int ColorAc);

    /// <summary>Gets whether any edge is filtered.</summary>
    public bool IsFiltered { get; private set; }

    /// <summary>Gets whether the filter is the simple one, which only changes the brightness.</summary>
    public bool IsSimple { get; private set; }

    /// <summary>Gets the probabilities for choosing the segment of a macroblock, or nothing if all of them have the first one.</summary>
    public ReadOnlySpan<byte> SegmentProbabilities => HasSegmentMap ? _segmentProbabilities : default;

    private bool HasSegmentMap { get; set; }

    /// <summary>Gets the probability that a macroblock has coefficients, or <c>null</c> if all have some.</summary>
    public int? SkipProbability { get; private set; }

    /// <summary>Gets the readers of the partitions with coefficients. The rows of macroblocks take them in turn.</summary>
    public Span<Vp8BoolReader> Partitions => _partitions.AsSpan(0, PartitionCount);

    private int PartitionCount { get; set; }

    /// <summary>Gets the probabilities of a plane, as <see cref="Vp8BoolReader.ReadBlock"/> needs them.</summary>
    public Span<byte> GetProbabilities(int plane) => _probabilities.AsSpan(plane * PlaneStride, PlaneStride);

    public ref readonly Factors GetFactors(int segment) => ref _factors[segment];

    /// <summary>Gets how the edges of a macroblock are filtered. The limit is 0 if they are not.</summary>
    /// <param name="segment">Its segment.</param>
    /// <param name="hasBlockModes">Whether each of its blocks has a mode of its own.</param>
    public Vp8LoopFilter.Strength GetStrength(int segment, bool hasBlockModes) => _strengths[segment * 2 + (hasBlockModes ? 1 : 0)];

    public static BitmapDecodeException Damaged(string message) => WebPHeader.Damaged(message);

    /// <summary>Reads the size of the image.</summary>
    /// <param name="data">The image, or its start.</param>
    /// <param name="size">The size.</param>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">This is not an image that can be shown alone.</exception>
    public static bool TryReadSize(ReadOnlySpan<byte> data, out Size32 size)
    {
        size = default;
        if (data.Length < Length)
        {
            return false;
        }

        // The first bits: whether the frame needs another one, one of 4 versions, and whether it is shown.
        if ((data[0] & 1) != 0 || (data[0] >> 1 & 7) > 3 || (data[0] & 0x10) == 0 || !data[3..].StartsWith((ReadOnlySpan<byte>)[0x9D, 0x01, 0x2A]))
        {
            throw Damaged("Its image is not a VP8 image that can be shown alone.");
        }

        // The upper two bits are a hint to enlarge the image, which nobody follows.
        size = new((data[6] | data[7] << 8) & 0x3FFF, (data[8] | data[9] << 8) & 0x3FFF);
        if (size.IsEmpty)
        {
            throw Damaged("Its image has no pixels.");
        }

        // Refuse some bytes that promise a large image, before memory is allocated for it.
        var blockCount = (long)Vp8Decoder.GetBlockCount(size.Width) * Vp8Decoder.GetBlockCount(size.Height);
        return (GetFirstLength(data) + 8L) * 8 >= blockCount * MinBitsPerBlock ? true : throw Damaged("Its first part is too small for so many pixels.");
    }

    /// <summary>Reads everything until the first macroblock.</summary>
    /// <param name="data">The image, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <param name="modes">Gets the reader of the modes of the macroblocks, which come next.</param>
    /// <returns><c>false</c> if the first partition has not arrived completely.</returns>
    /// <exception cref="BitmapDecodeException">The image is damaged, or ends too early.</exception>
    public bool TryRead(ReadOnlySpan<byte> data, bool isComplete, out Vp8BoolReader modes)
    {
        modes = default;
        if (data.Length < Length)
        {
            return isComplete ? throw Damaged("Its image ends before its pixels.") : false;
        }
        var end = Length + GetFirstLength(data);
        if (data.Length < end)
        {
            return isComplete ? throw Damaged("Its image ends before its pixels.") : false;
        }

        var reader = new Vp8BoolReader(Length, end);

        // The color space, which is always the same, and whether results need no limits
        reader.ReadBits(data, 2);

        // Absolute numbers of a segment, or differences to those of the image
        var isAbsolute = true;
        Span<int> factors = stackalloc int[SegmentCount];
        Span<int> levels = stackalloc int[SegmentCount];
        factors.Clear();
        levels.Clear();
        var hasSegments = reader.ReadBit(data);
        HasSegmentMap = hasSegments && reader.ReadBit(data);
        if (hasSegments)
        {
            if (reader.ReadBit(data))
            {
                isAbsolute = reader.ReadBit(data);
                foreach (ref var value in factors)
                {
                    value = reader.ReadOptionalSigned(data, 7);
                }
                foreach (ref var value in levels)
                {
                    value = reader.ReadOptionalSigned(data, 6);
                }
            }
            if (HasSegmentMap)
            {
                foreach (ref var probability in _segmentProbabilities.AsSpan())
                {
                    probability = reader.ReadBit(data) ? (byte)reader.ReadBits(data, 8) : (byte)255;
                }
            }
        }

        ReadFilter(data, ref reader, hasSegments, isAbsolute, levels);
        PartitionCount = 1 << reader.ReadBits(data, 2);
        if (!TryFindPartitions(data, end, isComplete))
        {
            return false;
        }
        ReadFactors(data, ref reader, hasSegments, isAbsolute, factors);

        // Whether the probabilities are kept for the next frame of a video
        reader.ReadBit(data);
        ReadProbabilities(data, ref reader);
        SkipProbability = reader.ReadBit(data) ? reader.ReadBits(data, 8) : null;
        modes = reader;
        return !reader.IsExhausted ? true : throw Damaged("Its image ends before its pixels.");
    }

    // The number of bytes of the first partition
    private static int GetFirstLength(ReadOnlySpan<byte> data) => (data[0] | data[1] << 8 | data[2] << 16) >> 5;

    private void ReadFilter(ReadOnlySpan<byte> data, ref Vp8BoolReader reader, bool hasSegments, bool isAbsolute, ReadOnlySpan<int> segmentLevels)
    {
        IsSimple = reader.ReadBit(data);
        var imageLevel = reader.ReadBits(data, 6);
        var sharpness = reader.ReadBits(data, 3);

        // What is added for images, and for macroblocks whose blocks have modes. The other numbers are about videos.
        var (difference, modeDifference) = (0, 0);
        if (reader.ReadBit(data) && reader.ReadBit(data))
        {
            for (var i = 0; i < 8; i++)
            {
                var value = reader.ReadOptionalSigned(data, 6);
                difference = i == 0 ? value : difference;
                modeDifference = i == 4 ? value : modeDifference;
            }
        }

        IsFiltered = imageLevel > 0;
        for (var i = 0; i < _strengths.Length; i++)
        {
            var level = !hasSegments ? imageLevel : segmentLevels[i / 2] + (isAbsolute ? 0 : imageLevel);
            level = Math.Clamp(level + difference + (i % 2 == 0 ? 0 : modeDifference), 0, 63);
            _strengths[i] = level > 0 && IsFiltered ? Vp8LoopFilter.Strength.Create(level, sharpness) : default;
        }
    }

    // Behind the first partition are the lengths of the others without the last one, with 3 bytes each.
    private bool TryFindPartitions(ReadOnlySpan<byte> data, int tableStart, bool isComplete)
    {
        var start = tableStart + 3 * (PartitionCount - 1);
        if (data.Length < start)
        {
            return isComplete ? throw Damaged("Its image ends before its pixels.") : false;
        }
        for (var i = 0; i < PartitionCount; i++)
        {
            var end = int.MaxValue;
            if (i < PartitionCount - 1)
            {
                var length = data.Slice(tableStart + 3 * i, 3);
                end = (int)Math.Min(int.MaxValue, start + (long)(length[0] | length[1] << 8 | length[2] << 16));
            }
            _partitions[i] = new(start, end);
            start = end;
        }
        return true;
    }

    private void ReadFactors(ReadOnlySpan<byte> data, ref Vp8BoolReader reader, bool hasSegments, bool isAbsolute, ReadOnlySpan<int> segmentIndices)
    {
        var imageIndex = reader.ReadBits(data, 7);
        Span<int> differences = stackalloc int[5];
        foreach (ref var value in differences)
        {
            value = reader.ReadOptionalSigned(data, 4);
        }
        for (var i = 0; i < SegmentCount; i++)
        {
            var index = !hasSegments ? imageIndex : segmentIndices[i] + (isAbsolute ? 0 : imageIndex);
            _factors[i] = new(
                Vp8Tables.DcFactors[Math.Clamp(index + differences[0], 0, 127)],
                Vp8Tables.AcFactors[Math.Clamp(index, 0, 127)],
                Vp8Tables.DcFactors[Math.Clamp(index + differences[1], 0, 127)] * 2,
                Math.Max(8, Vp8Tables.AcFactors[Math.Clamp(index + differences[2], 0, 127)] * 155 / 100),
                Vp8Tables.DcFactors[Math.Clamp(index + differences[3], 0, 117)],
                Vp8Tables.AcFactors[Math.Clamp(index + differences[4], 0, 127)]);
        }
    }

    private void ReadProbabilities(ReadOnlySpan<byte> data, ref Vp8BoolReader reader)
    {
        const int BandStride = Vp8BoolReader.PositionStride;
        Span<byte> probabilities = stackalloc byte[Vp8Tables.PlaneCount * Vp8Tables.BandCount * BandStride];
        Vp8Tables.CoefficientProbabilities.CopyTo(probabilities);
        for (var i = 0; i < probabilities.Length; i++)
        {
            if (reader.ReadBit(data, Vp8Tables.UpdateProbabilities[i]))
            {
                probabilities[i] = (byte)reader.ReadBits(data, 8);
            }
        }

        // One group of them for each position is faster than a table of the bands.
        for (var plane = 0; plane < Vp8Tables.PlaneCount; plane++)
        {
            var target = GetProbabilities(plane);
            for (var position = 0; position < 16; position++)
            {
                probabilities.Slice((plane * Vp8Tables.BandCount + Vp8Tables.Bands[position]) * BandStride, BandStride).CopyTo(target[(position * BandStride)..]);
            }
        }
    }
}
