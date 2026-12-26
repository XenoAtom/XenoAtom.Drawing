// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>Reads pixels that are not compressed, in the order of the file.</summary>
internal sealed class BmpRowSource : RowSource
{
    private const uint AlphaMask = 0xFF000000;

    private readonly BmpHeader _header;
    private readonly bool _allowIncomplete;
    private int _y;

    // For each byte of a color, what it adds to a pixel: red, green, blue and alpha after each other. Only for masks that are not the usual ones
    private readonly uint[]? _channels;
    private readonly (int Shift, uint Mask)[] _samples = new (int, uint)[4];

    // The mask of an icon, with a bit for each transparent pixel, or 0 if its pixels have an alpha. This is known when all of it has arrived.
    private bool _isIconReady;
    private long _maskStart;

    public BmpRowSource(BmpHeader header, ColorProfile profile, bool allowIncomplete)
        : base(header.Size, header.HasAlpha ? RowLayout.Rgba8 : RowLayout.Rgbx8, profile)
    {
        _header = header;
        _allowIncomplete = allowIncomplete;
        if (header.BitCount is 16 or 32 && !HasUsualBytes)
        {
            _channels = CreateChannels();
        }
    }

    public override bool CanRepeat => false;

    // Blue, green, red, and alpha or nothing
    private bool HasUsualBytes => _header.BitCount == 32 && _header.Masks is (0xFF0000, 0xFF00, 0xFF, 0 or AlphaMask);

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        if (_header.IsIcon && !_isIconReady && !PrepareIcon(file, isComplete))
        {
            return;
        }

        // The last bytes of a row have no pixels, and a file can end without them.
        var stride = _header.Stride;
        var rowLength = (int)(((long)Size.Width * _header.BitCount + 7) / 8);
        for (; _y < Size.Height; _y++)
        {
            if (_y % 64 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            var start = _header.DataStart + _y * stride;
            if (start + rowLength > file.Length)
            {
                if (isComplete)
                {
                    IsFinished = _allowIncomplete ? true : throw BmpHeader.Damaged("Some of its pixels are missing.");
                }
                return;
            }

            var row = sink.GetRow();
            Convert(file.Slice((int)start, rowLength), row);
            if (_maskStart > 0)
            {
                ApplyMask(file, MemoryMarshal.Cast<byte, uint>(row));
            }
            sink.EndRow();
        }
        IsFinished = true;
    }

    public override void Dispose()
    {
    }

    private void Convert(ReadOnlySpan<byte> source, Span<byte> row)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        switch (_header.BitCount)
        {
            case 24:
                PixelKernels.Rgb8ToRgba8(source, row);
                PixelKernels.SwapRedBlue(row, row);
                break;

            case 32 when _channels is null:
                PixelKernels.SwapRedBlue(source, row);
                if (_header.Masks.Alpha == 0 && !_header.IsIcon)
                {
                    PixelKernels.FillAlpha(row, BitmapFormat.Rgba8Srgb);
                }
                break;

            case 16:
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = GetColor(BinaryPrimitives.ReadUInt16LittleEndian(source[(x * 2)..]));
                }
                break;

            case 32:
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = GetColor(BinaryPrimitives.ReadUInt32LittleEndian(source[(x * 4)..]));
                }
                break;

            case 8:
                ReadOnlySpan<uint> colors = _header.Palette;
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = colors[source[x]];
                }
                break;

            case var bitCount:
                // Several pixels in a byte, the first one in the highest bits
                ReadOnlySpan<uint> palette = _header.Palette;
                var mask = (1 << bitCount) - 1;
                for (var x = 0; x < pixels.Length; x++)
                {
                    var bit = x * bitCount;
                    pixels[x] = palette[source[bit >> 3] >> (8 - bitCount - (bit & 7)) & mask];
                }
                break;
        }
    }

    // The alpha of an icon is in its pixels, or in the mask after them if they have none.
    private bool PrepareIcon(ReadOnlySpan<byte> file, bool isComplete)
    {
        var maskStart = _header.DataStart + _header.Stride * Size.Height;
        var end = maskStart + MaskStride * Size.Height;
        if (!isComplete && file.Length < end)
        {
            return false;
        }

        _isIconReady = true;
        var pixels = file[Math.Min(_header.DataStart, file.Length)..(int)Math.Min(maskStart, file.Length)];
        var hasAlpha = _header.BitCount == 32 && HasAnyBit(MemoryMarshal.Cast<byte, uint>(pixels), HasUsualBytes ? AlphaMask : _header.Masks.Alpha);
        _maskStart = hasAlpha ? 0 : maskStart;
        return true;
    }

    private long MaskStride => (Size.Width + 31L) / 32 * 4;

    private static bool HasAnyBit(ReadOnlySpan<uint> pixels, uint mask)
    {
        foreach (var pixel in pixels)
        {
            if ((pixel & mask) != 0)
            {
                return true;
            }
        }
        return false;
    }

    // An icon whose file ends without the mask is opaque.
    private void ApplyMask(ReadOnlySpan<byte> file, Span<uint> row)
    {
        var start = _maskStart + _y * MaskStride;
        var mask = start + (row.Length + 7) / 8 <= file.Length ? file[(int)start..] : default;
        for (var x = 0; x < row.Length; x++)
        {
            var isTransparent = !mask.IsEmpty && (mask[x >> 3] & 0x80 >> (x & 7)) != 0;
            row[x] = isTransparent ? 0 : row[x] | AlphaMask;
        }
    }

    private uint GetColor(uint pixel)
    {
        ReadOnlySpan<uint> channels = _channels;
        ReadOnlySpan<(int Shift, uint Mask)> samples = _samples;
        return channels[(int)(pixel >> samples[0].Shift & samples[0].Mask)] | channels[256 + (int)(pixel >> samples[1].Shift & samples[1].Mask)]
            | channels[512 + (int)(pixel >> samples[2].Shift & samples[2].Mask)] | channels[768 + (int)(pixel >> samples[3].Shift & samples[3].Mask)];
    }

    // Colors with fewer bits use all numbers from 0 to 255. Of those with more, the highest 8 bits count.
    private uint[] CreateChannels()
    {
        var channels = new uint[4 * 256];
        ReadOnlySpan<uint> masks = [_header.Masks.Red, _header.Masks.Green, _header.Masks.Blue, _header.Masks.Alpha];
        for (var i = 0; i < masks.Length; i++)
        {
            var count = Math.Min(BitOperations.PopCount(masks[i]), 8);
            if (count == 0)
            {
                // Without an alpha, all pixels are opaque. A color without bits is 0.
                channels[i * 256] = i == 3 ? AlphaMask : 0;
                continue;
            }
            var largest = (1u << count) - 1;
            _samples[i] = (BitOperations.TrailingZeroCount(masks[i]) + BitOperations.PopCount(masks[i]) - count, largest);
            for (var value = 0u; value <= largest; value++)
            {
                channels[i * 256 + (int)value] = (value * 255 + largest / 2) / largest << (i * 8);
            }
        }
        return channels;
    }
}
