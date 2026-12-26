// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>What was done with the pixels of a lossless image before they were coded, and how to undo it.</summary>
internal sealed class Vp8LTransforms : IDisposable
{
    private const int MaxCount = 4;
    private const int PaletteLength = 256;

    // Those that need a pixel for each square have their data in the memory with the same number.
    private readonly Transform[] _transforms = new Transform[MaxCount];
    private readonly uint[] _palette = new uint[PaletteLength];
    private int _count;
    private uint[] _modes = [];
    private uint[] _factors = [];

    // The row in work and one for its next version, with one pixel before it, and the row above after its prediction, with one pixel at each end
    private uint[] _row = [];
    private uint[] _next = [];
    private uint[] _above = [];

    private enum Kind
    {
        /// <summary>Pixels are differences to a prediction.</summary>
        Prediction,

        /// <summary>Red and blue are differences to parts of green and red.</summary>
        Color,

        /// <summary>Red and blue are differences to green.</summary>
        Green,

        /// <summary>Green is an index into a palette. Several small ones can be together in a pixel.</summary>
        Palette,
    }

    /// <summary>A transform.</summary>
    /// <param name="Kind">What it does.</param>
    /// <param name="Width">The width of the rows that come out of it.</param>
    /// <param name="Bits">The size of a square, or the number of pixels that are together in one, as a power of 2.</param>
    private readonly record struct Transform(Kind Kind, int Width, int Bits);

    /// <summary>Gets the number of bytes that the transforms of an image can need.</summary>
    public static long GetMemory(Size32 size) => 2L * sizeof(uint) * Vp8LPixels.GetSquareCount(size.Width, 2) * Vp8LPixels.GetSquareCount(size.Height, 2) + 3L * sizeof(uint) * size.Width;

    /// <summary>Reads all transforms, and forgets those from before.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="data">The data of the image.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="images">Decodes the small images with the data of the transforms.</param>
    /// <param name="maxMemory">The number of bytes that the prefix codes can have.</param>
    /// <param name="width">Gets the width of the rows that are coded.</param>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">A transform is damaged.</exception>
    public bool TryRead(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, Size32 size, Vp8LPixels images, long maxMemory, out int width)
    {
        _count = 0;
        width = size.Width;
        var found = 0;
        while (reader.Read(data, 1) != 0)
        {
            var kind = (Kind)reader.Read(data, 2);
            if (reader.IsExhausted)
            {
                return false;
            }
            if ((found & 1 << (int)kind) != 0)
            {
                throw WebPHeader.Damaged("Its pixels were changed two times in the same way.");
            }
            found |= 1 << (int)kind;

            var bits = 0;
            switch (kind)
            {
                case Kind.Prediction or Kind.Color:
                    bits = 2 + reader.Read(data, 3);
                    var columnCount = Vp8LPixels.GetSquareCount(width, bits);
                    var length = columnCount * Vp8LPixels.GetSquareCount(size.Height, bits);
                    if (!TryReadImage(ref reader, data, images, columnCount, length, maxMemory))
                    {
                        return false;
                    }
                    ref var squares = ref kind == Kind.Prediction ? ref _modes : ref _factors;
                    Vp8LPixels.Rent(ref squares, length);
                    images.Pixels[..length].CopyTo(squares);
                    break;

                case Kind.Palette:
                    var count = 1 + reader.Read(data, 8);
                    if (!TryReadImage(ref reader, data, images, count, count, maxMemory))
                    {
                        return false;
                    }
                    bits = count switch
                    {
                        > 16 => 0,
                        > 4 => 1,
                        > 2 => 2,
                        _ => 3,
                    };

                    // Each color is the difference to the one before. An index that is too large gives a transparent pixel.
                    _palette.AsSpan().Clear();
                    images.Pixels[..count].CopyTo(_palette);
                    Vp8LPredictor.Add(1, ref _palette[1], ref _palette[1], count - 1);
                    break;
            }
            _transforms[_count++] = new(kind, width, bits);
            width = kind == Kind.Palette ? Vp8LPixels.GetSquareCount(width, bits) : width;
        }

        Vp8LPixels.Rent(ref _row, size.Width + 1);
        Vp8LPixels.Rent(ref _next, size.Width + 1);
        Vp8LPixels.Rent(ref _above, size.Width + 2);
        return !reader.IsExhausted;
    }

    /// <summary>Undoes all transforms for a row. The rows have to come in their order.</summary>
    /// <param name="y">The number of the row.</param>
    /// <param name="pixels">The pixels that were coded.</param>
    /// <returns>The pixels of the image, until the next call.</returns>
    public ReadOnlySpan<uint> Undo(int y, ReadOnlySpan<uint> pixels)
    {
        if (_count == 0)
        {
            return pixels;
        }

        // The last one was done directly before the pixels were coded.
        var row = _row.AsSpan(1, pixels.Length);
        pixels.CopyTo(row);
        for (var i = _count - 1; i >= 0; i--)
        {
            var transform = _transforms[i];
            switch (transform.Kind)
            {
                case Kind.Prediction:
                    AddPrediction(y, transform.Bits, row);
                    break;
                case Kind.Color:
                    var columnCount = Vp8LPixels.GetSquareCount(transform.Width, transform.Bits);
                    AddColors(_factors.AsSpan((y >> transform.Bits) * columnCount, columnCount), transform.Bits, row);
                    break;
                case Kind.Green:
                    AddGreen(row);
                    break;
                case Kind.Palette:
                    var next = _next.AsSpan(1, transform.Width);
                    ReplaceIndices(row, _palette, transform.Bits, next);
                    row = next;
                    (_row, _next) = (_next, _row);
                    break;
            }
        }
        return row;
    }

    public void Dispose()
    {
        Vp8LPixels.Return(ref _modes);
        Vp8LPixels.Return(ref _factors);
        Vp8LPixels.Return(ref _row);
        Vp8LPixels.Return(ref _next);
        Vp8LPixels.Return(ref _above);
    }

    /// <summary>Adds green to red and blue.</summary>
    public static void AddGreen(Span<uint> row)
    {
        ref var pixels = ref MemoryMarshal.GetReference(row);
        var i = 0;
        for (; i <= row.Length - 4; i += 4)
        {
            var values = Vector128.LoadUnsafe(ref pixels, (nuint)i);
            var green = values >>> 8 & Vector128.Create(0xFFu);
            (values.AsByte() + (green | green << 16).AsByte()).AsUInt32().StoreUnsafe(ref pixels, (nuint)i);
        }
        for (; i < row.Length; i++)
        {
            var value = Unsafe.Add(ref pixels, i);
            var green = value >> 8 & 0xFF;
            Unsafe.Add(ref pixels, i) = value & 0xFF00FF00 | (value & 0x00FF00FF) + (green << 16 | green) & 0x00FF00FF;
        }
    }

    /// <summary>Adds a part of green to red and blue, and a part of red to blue.</summary>
    /// <param name="factors">The parts for each square, as signed bytes from the lowest one: green for red, green for blue, and red for blue.</param>
    /// <param name="bits">The width of a square as a power of 2.</param>
    /// <param name="row">The pixels.</param>
    public static void AddColors(ReadOnlySpan<uint> factors, int bits, Span<uint> row)
    {
        for (var x = 0; x < row.Length; x += 1 << bits)
        {
            var part = row.Slice(x, Math.Min(1 << bits, row.Length - x));
            var factor = factors[x >> bits];
            var greenToRed = (sbyte)factor;
            var greenToBlue = (sbyte)(factor >> 8);
            var redToBlue = (sbyte)(factor >> 16);
            if ((factor & 0xFFFFFF) == 0)
            {
                continue;
            }

            // Two numbers of 16 bits for each pixel, where the lower bytes are blue and red.
            ref var pixels = ref MemoryMarshal.GetReference(part);
            var greenFactors = Vector128.Create((greenToRed << 16) + (greenToBlue & 0xFFFF)).AsInt16();
            var redFactors = Vector128.Create((short)redToBlue);
            var i = 0;
            for (; i <= part.Length - 4; i += 4)
            {
                var values = Vector128.LoadUnsafe(ref pixels, (nuint)i);
                var green = (values.AsInt16() >> 8).AsUInt32() & Vector128.Create(0xFFFFu);
                var sums = values.AsInt16() + ((green | green << 16).AsInt16() * greenFactors >> 5);
                var red = ((sums << 8) >> 8).AsUInt32() >>> 16;
                sums += red.AsInt16() * redFactors >> 5;
                (sums.AsUInt32() & Vector128.Create(0x00FF00FFu) | values & Vector128.Create(0xFF00FF00)).StoreUnsafe(ref pixels, (nuint)i);
            }
            for (; i < part.Length; i++)
            {
                var value = Unsafe.Add(ref pixels, i);
                var green = (sbyte)(value >> 8);
                var red = (value >> 16) + (uint)(greenToRed * green >> 5);
                var blue = value + (uint)(greenToBlue * green >> 5) + (uint)(redToBlue * (sbyte)red >> 5);
                Unsafe.Add(ref pixels, i) = value & 0xFF00FF00 | (red & 0xFF) << 16 | blue & 0xFF;
            }
        }
    }

    private static bool TryReadImage(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, Vp8LPixels images, int width, int length, long maxMemory)
    {
        images.Start(width, length);
        return images.TryReadHeader(ref reader, data, null, 0, maxMemory) && images.Read(ref reader, data, isComplete: true, length, length);
    }

    private static void ReplaceIndices(ReadOnlySpan<uint> row, uint[] palette, int bits, Span<uint> target)
    {
        Debug.Assert(palette.Length == PaletteLength);
        ref var colors = ref MemoryMarshal.GetArrayDataReference(palette);
        if (bits == 0)
        {
            for (var x = 0; x < target.Length; x++)
            {
                target[x] = Unsafe.Add(ref colors, row[x] >> 8 & 0xFF);
            }
            return;
        }

        var bitCount = 8 >> bits;
        var mask = (1u << bitCount) - 1;
        var countMask = (1 << bits) - 1;
        var indices = 0u;
        for (var x = 0; x < target.Length; x++)
        {
            if ((x & countMask) == 0)
            {
                indices = row[x >> bits] >> 8;
            }
            target[x] = Unsafe.Add(ref colors, indices & mask);
            indices >>= bitCount;
        }
    }

    private void AddPrediction(int y, int bits, Span<uint> row)
    {
        ref var pixels = ref MemoryMarshal.GetReference(row);
        ref var above = ref _above[1];
        if (y == 0)
        {
            // The first pixel is a difference to black, and the others to the one before.
            Vp8LPredictor.Add(0, ref pixels, ref above, 1);
            Vp8LPredictor.Add(1, ref Unsafe.Add(ref pixels, 1), ref above, row.Length - 1);
        }
        else
        {
            // The first pixel is a difference to the one above. The last one uses the first one as if it came after the row above.
            Vp8LPredictor.Add(2, ref pixels, ref above, 1);
            _above[row.Length + 1] = pixels;
            var modes = _modes.AsSpan((y >> bits) * Vp8LPixels.GetSquareCount(row.Length, bits));
            for (var x = 1; x < row.Length;)
            {
                var end = Math.Min(row.Length, (x | (1 << bits) - 1) + 1);
                Vp8LPredictor.Add((int)(modes[x >> bits] >> 8 & 15), ref Unsafe.Add(ref pixels, x), ref Unsafe.Add(ref above, x), end - x);
                x = end;
            }
        }
        row.CopyTo(_above.AsSpan(1));
    }
}
