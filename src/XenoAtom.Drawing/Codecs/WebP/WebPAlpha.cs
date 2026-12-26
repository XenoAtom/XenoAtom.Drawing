// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Codecs.Png;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Decodes the alpha of a lossy image, which has a chunk of its own.</summary>
internal sealed class WebPAlpha : RowSink, IDisposable
{
    // The ways to predict a value from those before it
    private const int FromLeft = 1;
    private const int FromAbove = 2;

    // One byte for each pixel, and a row of colors from the lossless format, whose green is the alpha
    private byte[] _values = [];
    private byte[] _row = [];
    private Size32 _size;
    private int _y;

    /// <summary>Gets the alpha of all pixels.</summary>
    public ReadOnlySpan<byte> Values => _values.AsSpan(0, _size.Width * _size.Height);

    /// <summary>Decodes the alpha of all pixels.</summary>
    /// <param name="data">The content of the chunk.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="decoder">Decodes the values if they are compressed.</param>
    /// <param name="maxMemory">The number of bytes that its prefix codes can need.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="BitmapDecodeException">The alpha is damaged, or ends too early.</exception>
    public void Decode(ReadOnlySpan<byte> data, Size32 size, Vp8LDecoder decoder, long maxMemory, CancellationToken cancellationToken)
    {
        _size = size;
        _y = 0;
        Vp8LPixels.Rent(ref _values, size.Width * size.Height);

        // The compression with 2 bits, the prediction with 2 bits, and a hint about lost values, which nobody needs
        var values = _values.AsSpan(0, size.Width * size.Height);
        switch (data.IsEmpty ? -1 : data[0] & 3)
        {
            case 0 when data.Length > values.Length:
                data.Slice(1, values.Length).CopyTo(values);
                break;
            case 1:
                Vp8LPixels.Rent(ref _row, size.Width * 4);
                decoder.Start(size, start: 1, hasAlpha: true, maxMemory);
                decoder.Read(data, isComplete: true, this, cancellationToken);
                break;
            default:
                throw WebPHeader.Damaged("Its alpha is missing, or has an unknown compression.");
        }

        var prediction = data[0] >> 2 & 3;
        for (var y = 0; prediction != 0 && y < size.Height; y++)
        {
            Undo(y == 0 ? FromLeft : prediction, values.Slice(y * size.Width, size.Width), y == 0 ? default : values.Slice((y - 1) * size.Width, size.Width));
        }
    }

    /// <summary>Makes all pixels opaque.</summary>
    public void Fill(Size32 size)
    {
        _size = size;
        Vp8LPixels.Rent(ref _values, size.Width * size.Height);
        _values.AsSpan(0, size.Width * size.Height).Fill(255);
    }

    public override Span<byte> GetRow() => _row.AsSpan(0, _size.Width * 4);

    public override void EndRow()
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(GetRow());
        var target = _values.AsSpan(_y++ * _size.Width, _size.Width);
        ref var from = ref MemoryMarshal.GetReference(pixels);
        ref var to = ref MemoryMarshal.GetReference(target);
        var mask = Vector128.Create(0xFFu);
        var x = 0;
        for (; x <= target.Length - 16; x += 16)
        {
            var first = Vector128Helper.NarrowFitting(Vector128.LoadUnsafe(ref from, (nuint)x) >>> 8 & mask, Vector128.LoadUnsafe(ref from, (nuint)x + 4) >>> 8 & mask);
            var second = Vector128Helper.NarrowFitting(Vector128.LoadUnsafe(ref from, (nuint)x + 8) >>> 8 & mask, Vector128.LoadUnsafe(ref from, (nuint)x + 12) >>> 8 & mask);
            Vector128Helper.NarrowFitting(first, second).StoreUnsafe(ref to, (nuint)x);
        }
        for (; x < target.Length; x++)
        {
            target[x] = (byte)(pixels[x] >> 8);
        }
    }

    public override void Restart() => throw new NotSupportedException();

    public void Dispose()
    {
        Vp8LPixels.Return(ref _values);
        Vp8LPixels.Return(ref _row);
    }

    // The first row has nothing above, and begins with its own value.
    private static void Undo(int prediction, Span<byte> row, ReadOnlySpan<byte> above)
    {
        if (prediction == FromAbove)
        {
            PngFilters.RemoveUp(row, above);
            return;
        }

        row[0] += above.IsEmpty ? (byte)0 : above[0];
        if (prediction == FromLeft)
        {
            PngFilters.RemoveSub(row, 1);
            return;
        }

        // Left + above - the pixel between them
        int left = row[0];
        int corner = above[0];
        for (var x = 1; x < row.Length; x++)
        {
            int top = above[x];
            left = row[x] = (byte)(row[x] + Math.Clamp(left + top - corner, 0, 255));
            corner = top;
        }
    }
}
