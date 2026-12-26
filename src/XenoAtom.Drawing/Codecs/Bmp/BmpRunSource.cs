// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>
/// Reads pixels that are stored as runs of 4, 8 or 24 bits, in the order of the file. Pixels that the file leaves out are transparent, as in browsers.
/// </summary>
internal sealed class BmpRunSource : RowSource
{
    private readonly BmpHeader _header;
    private readonly bool _allowIncomplete;
    private readonly uint[] _row;
    private int _position;
    private int _x;
    private int _y;

    public BmpRunSource(BmpHeader header, ColorProfile profile, bool allowIncomplete)
        : base(header.Size, RowLayout.Rgba8, profile)
    {
        _header = header;
        _allowIncomplete = allowIncomplete;
        _position = header.DataStart;
        _row = ArrayPool<uint>.Shared.Rent(header.Size.Width);
        Row.Clear();
    }

    public override bool CanRepeat => false;

    private Span<uint> Row => _row.AsSpan(0, Size.Width);

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        for (var i = 0; _y < Size.Height; i++)
        {
            if (i % 4096 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            if (!TryReadNext(file, sink))
            {
                if (isComplete)
                {
                    IsFinished = _allowIncomplete ? true : throw BmpHeader.Damaged("Some of its pixels are missing.");
                }
                return;
            }
        }
        IsFinished = true;
    }

    public override void Dispose() => ArrayPool<uint>.Shared.Return(_row);

    // Reads a run, or what stands between two of them. Returns false if it has not arrived completely.
    private bool TryReadNext(ReadOnlySpan<byte> file, RowSink sink)
    {
        var rest = file[Math.Min(_position, file.Length)..];
        if (rest.Length < 2)
        {
            return false;
        }

        // The same color several times, or two colors in turns if a byte has two of them
        var (count, value) = ((int)rest[0], (int)rest[1]);
        var bytesPerColor = _header.BitCount == 24 ? 3 : 1;
        if (count > 0)
        {
            if (rest.Length <= bytesPerColor)
            {
                return false;
            }
            var pixels = Take(count);
            if (_header.BitCount == 4)
            {
                var (first, second) = (_header.Palette![value >> 4], _header.Palette[value & 15]);
                for (var i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = (i & 1) == 0 ? first : second;
                }
            }
            else
            {
                pixels.Fill(GetColor(rest, 1));
            }
            _position += 1 + bytesPerColor;
            return true;
        }

        switch (value)
        {
            case 0:
                EndRow(sink);
                _position += 2;
                return true;

            case 1:
                while (_y < Size.Height)
                {
                    EndRow(sink);
                }
                return true;

            case 2:
                // The next pixel is further to the right, and some rows further on.
                if (rest.Length < 4)
                {
                    return false;
                }
                var x = _x + rest[2];
                for (var i = rest[3]; i > 0 && _y < Size.Height; i--)
                {
                    EndRow(sink);
                }
                _x = Math.Min(x, Size.Width);
                _position += 4;
                return true;

            default:
                // So many different colors. Their bytes have an even number.
                var length = _header.BitCount == 4 ? (value + 1) / 2 : value * bytesPerColor;
                length += length & 1;
                if (rest.Length < 2 + length)
                {
                    return false;
                }
                var target = Take(value);
                for (var i = 0; i < target.Length; i++)
                {
                    target[i] = _header.BitCount == 4 ? _header.Palette![rest[2 + i / 2] >> (4 - i % 2 * 4) & 15] : GetColor(rest, 2 + i * bytesPerColor);
                }
                _position += 2 + length;
                return true;
        }
    }

    private uint GetColor(ReadOnlySpan<byte> data, int index)
        => _header.BitCount == 24 ? 0xFF000000 | (uint)(data[index] << 16 | data[index + 1] << 8 | data[index + 2]) : _header.Palette![data[index]];

    // Gets the next pixels of the row. Those that are outside of the image are lost.
    private Span<uint> Take(int count)
    {
        var start = _x;
        _x = Math.Min(start + count, Size.Width);
        return Row[start.._x];
    }

    private void EndRow(RowSink sink)
    {
        MemoryMarshal.AsBytes(Row).CopyTo(sink.GetRow());
        sink.EndRow();
        Row.Clear();
        _x = 0;
        _y++;
    }
}
