// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Decodes a VP8 image, the lossy format of WebP. Each row of macroblocks goes from bits to colors at once.</summary>
internal sealed class Vp8Decoder : IDisposable
{
    /// <summary>The width and the height of a macroblock.</summary>
    public const int BlockSize = 16;

    // The buffer has a macroblock with the pixels above, to the left, and four above to the right: first the brightness, and below both color differences.
    public const int StartY = Vp8Predictor.Stride + 8;
    public const int StartU = StartY + (BlockSize + 1) * Vp8Predictor.Stride;
    public const int StartV = StartU + BlockSize;
    public const int BufferLength = StartU + BlockSize / 2 * Vp8Predictor.Stride;

    // What stands for pixels outside of the image
    private const byte OutsideAbove = 127;
    private const byte OutsideLeft = 129;

    // The numbers of the planes, which select their probabilities
    private const int LumaAfterSecond = 0;
    private const int Second = 1;
    private const int Color = 2;
    private const int LumaAlone = 3;

    // The coefficients of a macroblock: 16 blocks of brightness, 4 of each color difference, and the first coefficients of the former.
    private const int CoefficientsPerBlock = 16;
    private const int SecondStart = 24 * CoefficientsPerBlock;

    private readonly Vp8Header _header = new();
    private readonly byte[] _buffer = new byte[BufferLength];
    private readonly short[] _coefficients = new short[SecondStart + CoefficientsPerBlock];

    private Size32 _size;
    private int _columnCount;
    private Vp8Output? _output;
    private Vp8BoolReader _modes;
    private bool _isStarted;
    private int _row;

    // What each column keeps of the macroblock above, and a copy of it to begin a row again
    private Above[] _above = [];
    private Above[] _savedAbove = [];

    /// <summary>What a macroblock leaves for the one below it.</summary>
    private struct Above
    {
        public PixelRow Pixels;

        /// <summary>The modes of the last four blocks.</summary>
        public uint Modes;

        /// <summary>Whether the last blocks have coefficients: 4 bits for the brightness, 2 for each color difference, and 1 for the second transform.</summary>
        public int Coefficients;
    }

    // The last row of a macroblock: 16 samples of brightness, and 8 of each color difference
    [InlineArray(BlockSize * 2)]
    private struct PixelRow
    {
        private byte _first;
    }

    /// <summary>Gets the number of macroblocks for a number of pixels.</summary>
    public static int GetBlockCount(int length) => (length + BlockSize - 1) / BlockSize;

    /// <summary>Gets the number of bytes that an image needs while it is decoded.</summary>
    public static long GetMemory(int width) => GetBlockCount(width) * (Unsafe.SizeOf<Above>() * 2L + BlockSize * (BlockSize * 2) * 3 / 2);

    /// <summary>Begins with an image.</summary>
    public void Start(Size32 size)
    {
        _output?.Dispose();
        _output = null;
        _size = size;
        _columnCount = GetBlockCount(size.Width);
        _isStarted = false;
        _row = 0;
        if (_above.Length < _columnCount)
        {
            ReturnRows();
            _above = ArrayPool<Above>.Shared.Rent(_columnCount);
            _savedAbove = ArrayPool<Above>.Shared.Rent(_columnCount);
        }
        _above.AsSpan(0, _columnCount).Clear();
    }

    /// <summary>Decodes the rows that are new.</summary>
    /// <param name="data">The image, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <param name="alpha">The alpha of all pixels of the image, or nothing if they are opaque.</param>
    /// <param name="sink">Where the rows go, as red, green, blue and alpha.</param>
    /// <param name="cancellationToken">Stops the work between two rows of macroblocks.</param>
    /// <returns>Whether all rows were written.</returns>
    /// <exception cref="BitmapDecodeException">The image is damaged, or ends too early.</exception>
    public bool Read(ReadOnlySpan<byte> data, bool isComplete, ReadOnlySpan<byte> alpha, RowSink sink, CancellationToken cancellationToken)
    {
        if (!_isStarted)
        {
            if (!_header.TryRead(data, isComplete, out _modes))
            {
                return false;
            }
            _output = new(_size, _header.IsFiltered, _header.IsSimple);
            _isStarted = true;
        }

        var rowCount = GetBlockCount(_size.Height);
        for (; _row < rowCount; _row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var partitions = _header.Partitions;
            ref var partition = ref partitions[_row & (partitions.Length - 1)];
            var (savedModes, savedPartition) = (_modes, partition);
            if (!isComplete)
            {
                _above.AsSpan(0, _columnCount).CopyTo(_savedAbove);
            }

            // The reader of the coefficients is in all loops, so it works on a copy that is not in an array.
            var coefficients = partition;
            ReadRow(data, ref coefficients);
            if (_modes.IsExhausted || coefficients.IsExhausted)
            {
                if (isComplete || _modes.IsExhausted)
                {
                    throw Vp8Header.Damaged("Some of its pixels are missing.");
                }

                // Only a part of this row has arrived. It begins again when there is more.
                (_modes, partition) = (savedModes, savedPartition);
                (_above, _savedAbove) = (_savedAbove, _above);
                return false;
            }
            partition = coefficients;
            _output!.EndRow(_row, alpha, sink);
        }
        return true;
    }

    public void Dispose()
    {
        _output?.Dispose();
        _output = null;
        ReturnRows();
    }

    private void ReturnRows()
    {
        if (_above.Length > 0)
        {
            ArrayPool<Above>.Shared.Return(_above);
            ArrayPool<Above>.Shared.Return(_savedAbove);
            _above = _savedAbove = [];
        }
    }

    private void ReadRow(ReadOnlySpan<byte> data, ref Vp8BoolReader coefficientReader)
    {
        var header = _header;
        var output = _output!;
        var segmentProbabilities = header.SegmentProbabilities;
        Span<byte> modes = stackalloc byte[16];
        var leftModes = 0u;
        var leftCoefficients = 0;
        PrepareRow();
        for (var column = 0; column < _columnCount && !coefficientReader.IsExhausted; column++)
        {
            ref var above = ref _above[column];
            var segment = 0;
            if (!segmentProbabilities.IsEmpty)
            {
                segment = _modes.ReadBit(data, segmentProbabilities[0]) ? 2 : 0;
                segment += _modes.ReadBit(data, segmentProbabilities[1 + segment / 2]) ? 1 : 0;
            }
            var isSkipped = header.SkipProbability is { } probability && _modes.ReadBit(data, probability);

            // One mode for all of the brightness, or one for each block. The blocks beside it see the former as if all blocks had it.
            var hasBlockModes = !_modes.ReadBit(data, 145);
            var mode = 0;
            if (hasBlockModes)
            {
                _modes.ReadBlockModes(data, MemoryMarshal.AsBytes(new Span<uint>(ref above.Modes)), MemoryMarshal.AsBytes(new Span<uint>(ref leftModes)), modes);
            }
            else
            {
                mode = _modes.ReadBit(data, 156)
                    ? _modes.ReadBit(data, 128) ? Vp8Predictor.Gradient : Vp8Predictor.Horizontal
                    : _modes.ReadBit(data, 163) ? Vp8Predictor.Vertical : Vp8Predictor.Dc;
                above.Modes = leftModes = (uint)mode * 0x01010101;
            }
            var colorMode = !_modes.ReadBit(data, 142) ? Vp8Predictor.Dc
                : !_modes.ReadBit(data, 114) ? Vp8Predictor.Vertical
                : !_modes.ReadBit(data, 183) ? Vp8Predictor.Horizontal : Vp8Predictor.Gradient;

            // Which blocks have coefficients, with 2 bits for each one: 0 for none, 1 for only the first one, and 2 for others.
            var kinds = 0ul;
            if (!isSkipped)
            {
                kinds = ReadCoefficients(data, ref coefficientReader, segment, !hasBlockModes, ref above.Coefficients, ref leftCoefficients);
            }
            else
            {
                // The state of the second transform stays if the macroblock has none.
                var kept = hasBlockModes ? 1 << 8 : 0;
                above.Coefficients &= kept;
                leftCoefficients &= kept;
            }

            LoadEdges(column, hasBlockModes);
            if (hasBlockModes)
            {
                PredictBlocks(modes, (uint)kinds);
            }
            else
            {
                Vp8Predictor.Predict16(mode, ref _buffer[StartY], hasAbove: _row > 0, hasLeft: column > 0);
                AddBlocks(_coefficients, (uint)kinds, 4, ref _buffer[StartY]);
            }
            PredictColor(colorMode, column, StartU, 16, (uint)(kinds >> 32) & 0xFF);
            PredictColor(colorMode, column, StartV, 20, (uint)(kinds >> 40) & 0xFF);
            if (kinds != 0)
            {
                _coefficients.AsSpan().Clear();
            }

            SaveEdge(ref above);
            output.AddBlock(column, _buffer, header.GetStrength(segment, hasBlockModes), hasBlockModes || kinds != 0);
        }
    }

    // Reads the coefficients of a macroblock, and gives the kind of each block with 2 bits.
    private ulong ReadCoefficients(ReadOnlySpan<byte> data, ref Vp8BoolReader reader, int segment, bool hasSecond, ref int aboveStates, ref int leftStates)
    {
        ref readonly var factors = ref _header.GetFactors(segment);
        ref var coefficients = ref MemoryMarshal.GetArrayDataReference(_coefficients);
        var first = 0;
        var (above, left) = (aboveStates, leftStates);
        ref var probabilities = ref MemoryMarshal.GetReference(_header.GetProbabilities(LumaAlone));
        if (hasSecond)
        {
            var block = _coefficients.AsSpan(SecondStart, CoefficientsPerBlock);
            ref var secondProbabilities = ref MemoryMarshal.GetReference(_header.GetProbabilities(Second));
            var end = reader.ReadBlock(data, ref secondProbabilities, 0, (above >> 8) + (left >> 8), factors.SecondDc, factors.SecondAc, ref MemoryMarshal.GetReference(block));
            var state = end > 0 ? 1 << 8 : 0;
            (above, left) = (above & 0xFF | state, left & 0xFF | state);
            if (end > 0)
            {
                Vp8Transform.SpreadFirst(block, _coefficients);
                block.Clear();
            }
            first = 1;
            probabilities = ref MemoryMarshal.GetReference(_header.GetProbabilities(LumaAfterSecond));
        }

        // Each block has a bit above and one to the left, which tell whether the blocks there have coefficients.
        var kinds = 0ul;
        for (var i = 0; i < 16; i++)
        {
            var (x, y) = (i & 3, i >> 2);
            ref var block = ref Unsafe.Add(ref coefficients, i * CoefficientsPerBlock);
            var end = reader.ReadBlock(data, ref probabilities, first, (above >> x & 1) + (left >> y & 1), factors.LumaDc, factors.LumaAc, ref block);
            var state = end > first ? 1 : 0;
            above = above & ~(1 << x) | state << x;
            left = left & ~(1 << y) | state << y;
            kinds |= GetKind(end, block) << (i * 2);
        }

        probabilities = ref MemoryMarshal.GetReference(_header.GetProbabilities(Color));
        for (var i = 0; i < 8; i++)
        {
            var (x, y) = (4 + (i >> 2) * 2 + (i & 1), 4 + (i >> 2) * 2 + (i >> 1 & 1));
            ref var block = ref Unsafe.Add(ref coefficients, (16 + i) * CoefficientsPerBlock);
            var end = reader.ReadBlock(data, ref probabilities, 0, (above >> x & 1) + (left >> y & 1), factors.ColorDc, factors.ColorAc, ref block);
            var state = end > 0 ? 1 : 0;
            above = above & ~(1 << x) | state << x;
            left = left & ~(1 << y) | state << y;
            kinds |= GetKind(end, block) << (32 + i * 2);
        }
        (aboveStates, leftStates) = (above, left);
        return kinds;

        static ulong GetKind(int end, int firstCoefficient) => end > 1 ? 2u : firstCoefficient != 0 ? 1u : 0u;
    }

    // The pixels to the left of the first macroblock of a row
    private void PrepareRow()
    {
        var buffer = _buffer.AsSpan();
        for (var y = -1; y < BlockSize; y++)
        {
            buffer[StartY + y * Vp8Predictor.Stride - 1] = OutsideLeft;
            if (y < BlockSize / 2)
            {
                buffer[StartU + y * Vp8Predictor.Stride - 1] = OutsideLeft;
                buffer[StartV + y * Vp8Predictor.Stride - 1] = OutsideLeft;
            }
        }
        if (_row == 0)
        {
            // All pixels above, with the corner
            buffer.Slice(StartY - Vp8Predictor.Stride - 1, BlockSize + 5).Fill(OutsideAbove);
            buffer.Slice(StartU - Vp8Predictor.Stride - 1, BlockSize / 2 + 1).Fill(OutsideAbove);
            buffer.Slice(StartV - Vp8Predictor.Stride - 1, BlockSize / 2 + 1).Fill(OutsideAbove);
        }
    }

    // Brings the pixels around a macroblock into the buffer, which still has the macroblock before.
    private void LoadEdges(int column, bool hasBlockModes)
    {
        ref var buffer = ref MemoryMarshal.GetArrayDataReference(_buffer);
        if (column > 0)
        {
            // Its last column, with the pixel above it
            for (var y = -1; y < BlockSize; y++)
            {
                ref var row = ref Unsafe.Add(ref buffer, StartY + y * Vp8Predictor.Stride);
                Unsafe.Subtract(ref row, 1) = Unsafe.Add(ref row, BlockSize - 1);
            }
            for (var y = -1; y < BlockSize / 2; y++)
            {
                ref var row = ref Unsafe.Add(ref buffer, StartU + y * Vp8Predictor.Stride);
                Unsafe.Subtract(ref row, 1) = Unsafe.Add(ref row, BlockSize / 2 - 1);
                row = ref Unsafe.Add(ref row, StartV - StartU);
                Unsafe.Subtract(ref row, 1) = Unsafe.Add(ref row, BlockSize / 2 - 1);
            }
        }

        ref var aboveY = ref Unsafe.Add(ref buffer, StartY - Vp8Predictor.Stride);
        if (_row > 0)
        {
            ReadOnlySpan<byte> above = _above[column].Pixels;
            Vector128.Create(above).StoreUnsafe(ref aboveY);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref buffer, StartU - Vp8Predictor.Stride), Unsafe.ReadUnaligned<ulong>(in above[BlockSize]));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref buffer, StartV - Vp8Predictor.Stride), Unsafe.ReadUnaligned<ulong>(in above[BlockSize * 3 / 2]));
        }
        if (hasBlockModes)
        {
            // Four pixels above to the right. The last macroblock repeats the pixel before them, and the other rows of blocks have the same ones.
            ref var right = ref Unsafe.Add(ref aboveY, BlockSize);
            if (_row > 0)
            {
                var pixels = column + 1 < _columnCount ? Unsafe.ReadUnaligned<uint>(in ((ReadOnlySpan<byte>)_above[column + 1].Pixels)[0]) : Unsafe.Subtract(ref right, 1) * 0x01010101u;
                Unsafe.WriteUnaligned(ref right, pixels);
            }
            for (var y = 4; y < BlockSize; y += 4)
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref right, y * Vp8Predictor.Stride), Unsafe.ReadUnaligned<uint>(ref right));
            }
        }
    }

    private void SaveEdge(ref Above above)
    {
        ReadOnlySpan<byte> buffer = _buffer;
        Span<byte> pixels = above.Pixels;
        buffer.Slice(StartY + (BlockSize - 1) * Vp8Predictor.Stride, BlockSize).CopyTo(pixels);
        buffer.Slice(StartU + (BlockSize / 2 - 1) * Vp8Predictor.Stride, BlockSize / 2).CopyTo(pixels[BlockSize..]);
        buffer.Slice(StartV + (BlockSize / 2 - 1) * Vp8Predictor.Stride, BlockSize / 2).CopyTo(pixels[(BlockSize * 3 / 2)..]);
    }

    // Each block depends on the pixels of those before it.
    private void PredictBlocks(ReadOnlySpan<byte> modes, uint kinds)
    {
        ref var buffer = ref _buffer[StartY];
        ref var coefficients = ref MemoryMarshal.GetArrayDataReference(_coefficients);
        for (var i = 0; i < 16; i++, kinds >>= 2)
        {
            ref var pixels = ref Unsafe.Add(ref buffer, (i >> 2) * 4 * Vp8Predictor.Stride + (i & 3) * 4);
            Vp8Predictor.Predict4(modes[i], ref pixels);
            ref var block = ref Unsafe.Add(ref coefficients, i * CoefficientsPerBlock);
            switch (kinds & 3)
            {
                case 1:
                    Vp8Transform.AddConstant(block, ref pixels);
                    break;
                case 2:
                    Vp8Transform.Add(ref block, ref pixels);
                    break;
            }
        }
    }

    private void PredictColor(int mode, int column, int start, int firstBlock, uint kinds)
    {
        ref var pixels = ref _buffer[start];
        Vp8Predictor.Predict8(mode, ref pixels, hasAbove: _row > 0, hasLeft: column > 0);
        AddBlocks(_coefficients.AsSpan(firstBlock * CoefficientsPerBlock), kinds, 2, ref pixels);
    }

    // Adds a square of blocks, two at once.
    private static void AddBlocks(Span<short> coefficients, uint kinds, int size, ref byte pixels)
    {
        ref var blocks = ref MemoryMarshal.GetReference(coefficients[..(size * size * CoefficientsPerBlock)]);
        for (var i = 0; kinds != 0; i += 2, kinds >>= 4)
        {
            ref var pair = ref Unsafe.Add(ref blocks, i * CoefficientsPerBlock);
            ref var target = ref Unsafe.Add(ref pixels, i / size * 4 * Vp8Predictor.Stride + i % size * 4);
            if ((kinds & 0b1010) != 0)
            {
                Vp8Transform.AddPair(ref pair, ref target);
                continue;
            }
            if ((kinds & 0b01) != 0)
            {
                Vp8Transform.AddConstant(pair, ref target);
            }
            if ((kinds & 0b0100) != 0)
            {
                Vp8Transform.AddConstant(Unsafe.Add(ref pair, CoefficientsPerBlock), ref Unsafe.Add(ref target, 4));
            }
        }
    }
}
