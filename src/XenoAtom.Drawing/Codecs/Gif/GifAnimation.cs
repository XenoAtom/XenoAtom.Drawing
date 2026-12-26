// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Codecs.Gif;

/// <summary>The frames of a GIF file, also if it has only one.</summary>
internal sealed class GifAnimation : Animation
{
    private const string NoPixels = "Some of its pixels are missing.";

    // The rows of an interlaced frame come in four passes. The first and the next row of each one, and how many rows show it until the others come
    private static ReadOnlySpan<byte> PassStarts => [0, 4, 2, 1];
    private static ReadOnlySpan<byte> PassSteps => [8, 8, 4, 2];
    private static ReadOnlySpan<byte> PassHeights => [8, 4, 2, 1];

    private readonly GifHeader _header;
    private UnsafeList<(int Position, int TransparentIndex)> _positions = new();

    // Where to look for the next frame, or for the end of the last one
    private int _position;
    private bool _isInFrame;
    private bool _isAtEnd;

    // What the last extension says about the next frame
    private TimeSpan _duration;
    private FrameDisposal _disposal;
    private int _transparentIndex = -1;

    // The frame that is drawn
    private readonly LzwDecoder _decoder = new();
    private readonly uint[] _palette = new uint[256];
    private byte[] _pixels = [];
    private int _pixelCount;
    private int _rowCount;
    private int _blockPosition;

    public GifAnimation(GifHeader header, BitmapDecodeOptions options)
        : base(header.Size, BitmapOrientation.Normal, ColorProfile.Srgb, options)
    {
        _header = header;
        _position = header.Position;
    }

    public override bool ReadFrames(ReadOnlySpan<byte> file, bool isComplete)
    {
        while (!_isAtEnd && ReadNext(file))
        {
        }
        if (isComplete && !_isAtEnd)
        {
            // Nothing more comes, also if the last frame is not complete.
            _isAtEnd = true;
            if (_isInFrame)
            {
                CompleteFrame();
            }
        }
        return _isAtEnd;
    }

    public override void Dispose()
    {
        base.Dispose();
        Return(ref _pixels);
    }

    // Reads an extension, the start of a frame, or its blocks. Returns false if they have not arrived completely.
    private bool ReadNext(ReadOnlySpan<byte> file)
    {
        if (_isInFrame)
        {
            if (!GifHeader.TrySkipBlocks(file, _position, out _position))
            {
                return false;
            }
            _isInFrame = false;
            CompleteFrame();
            return true;
        }

        var rest = file[Math.Min(_position, file.Length)..];
        if (rest.IsEmpty)
        {
            return false;
        }
        switch (rest[0])
        {
            case GifHeader.ExtensionMark:
                if (!GifHeader.TrySkipBlocks(rest, 2, out var end))
                {
                    return false;
                }
                ReadExtension(rest[1..end]);
                _position += end;
                return true;

            case GifHeader.FrameMark:
                if (rest.Length < GifHeader.FrameLength)
                {
                    return false;
                }
                _positions.Add((_position, _transparentIndex));
                AddFrame(new() { Area = GifHeader.ReadArea(rest, Size), Duration = _duration, Disposal = _disposal, ReplacesArea = _transparentIndex < 0 });

                // After the colors, a byte tells the size of the pixels.
                _position += GifHeader.FrameLength + GifHeader.GetPaletteLength(rest[9]) * GifHeader.ColorLength + 1;
                _isInFrame = true;
                _duration = TimeSpan.Zero;
                _disposal = FrameDisposal.Keep;
                _transparentIndex = -1;
                return true;

            default:
                // The mark of the end, or bytes that do not belong to the file. Browsers show the frames before them.
                _isAtEnd = true;
                return false;
        }
    }

    // The extension starts with its kind, and has all its blocks.
    private void ReadExtension(ReadOnlySpan<byte> extension)
    {
        var length = extension[1];
        var block = extension.Slice(2, length);
        switch (extension[0])
        {
            case 0xF9 when length >= 4:
                _duration = TimeSpan.FromMilliseconds(BinaryPrimitives.ReadUInt16LittleEndian(block[1..]) * 10L);
                _disposal = (block[0] >> 2 & 7) switch
                {
                    2 => FrameDisposal.Clear,
                    3 or 4 => FrameDisposal.Restore,
                    _ => FrameDisposal.Keep,
                };
                _transparentIndex = (block[0] & 1) != 0 ? block[3] : -1;
                break;

            case 0xFF when block.StartsWith("NETSCAPE2.0"u8) || block.StartsWith("ANIMEXTS1.0"u8):
                // The number says how often the animation is repeated after the first time.
                if (extension[(2 + length)..] is [>= 3, 1, var low, var high, ..])
                {
                    var count = low | high << 8;
                    PlayCount = count == 0 ? 0 : count + 1;
                }
                break;
        }
    }

    protected override bool Draw(int index, bool isNew, ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        var (position, transparentIndex) = _positions[index];
        var area = GetArea(index);
        if (isNew)
        {
            AvailableRowCount = 0;
            _pixelCount = 0;
            _rowCount = 0;
            _blockPosition = 0;
        }
        string? failure = null;
        if (_blockPosition == 0 && !TryStart(file, position, ref failure))
        {
            return (isComplete || failure is not null) && Fail(failure ?? NoPixels);
        }

        // The strings of the decoder are in all pixels of the frame, also in those outside of the image.
        var length = (long)area.Width * area.Height;
        if (length + GetMemory(Size) > Math.Min(Options.MaxMemory, Array.MaxLength - LzwDecoder.Margin))
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"A frame of the GIF file has {length:N0} pixels, more than {nameof(BitmapDecodeOptions)}.{nameof(BitmapDecodeOptions.MaxMemory)} allows."));
        }

        var isInterlaced = (file[position + 9] & 0x40) != 0;
        var isFinished = false;
        for (var blockCount = 1; !isFinished; blockCount++)
        {
            var rest = file[Math.Min(_blockPosition, file.Length)..];
            if (rest.IsEmpty || !isComplete && rest.Length <= rest[0])
            {
                isFinished = isComplete;
                break;
            }

            // The memory grows with the file, because a small one can promise a large frame.
            var available = (int)Math.Min(length, _pixelCount + (long)LzwDecoder.MaxBlockPixelCount) + LzwDecoder.Margin;
            if (_pixels.Length < available)
            {
                Grow(ref _pixels, (int)Math.Min(length + LzwDecoder.Margin, Math.Max(available, 2L * _pixels.Length)), _pixelCount);
            }
            var block = rest.Slice(1, Math.Min(rest[0], rest.Length - 1));
            isFinished = block.IsEmpty;
            if (!_decoder.Decode(block, _pixels.AsSpan(0, available), ref _pixelCount))
            {
                failure = "Its pixels have a code that does not exist.";
                isFinished = true;
            }
            isFinished |= _decoder.IsAtEnd || _pixelCount == length;
            _blockPosition += 1 + rest[0];
            if (blockCount % 64 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        DrawRows(area, transparentIndex, isInterlaced, isPreview: index == 0);
        if (!isFinished)
        {
            return false;
        }
        if (_pixelCount < length)
        {
            return Fail(failure ?? NoPixels);
        }
        AvailableRowCount = Size.Height;
        return true;
    }

    private bool Fail(string message) => Options.AllowIncomplete ? true : throw GifHeader.Damaged(message);

    // Reads the colors, and the number of bits of a pixel. Returns false if they have not arrived, or if there is something wrong with them.
    private bool TryStart(ReadOnlySpan<byte> file, int position, ref string? failure)
    {
        var paletteLength = GifHeader.GetPaletteLength(file[position + 9]);
        var start = position + GifHeader.FrameLength + paletteLength * GifHeader.ColorLength;
        if (file.Length <= start)
        {
            return false;
        }
        var pixelSize = file[start];
        if (pixelSize is < 1 or > LzwDecoder.MaxPixelSize)
        {
            failure = $"Its pixels have {pixelSize} bits.";
            return false;
        }
        _blockPosition = start + 1;

        if (paletteLength == 0)
        {
            paletteLength = _header.PaletteLength;
            start = _header.Position;
        }

        // Pixels can have numbers without a color. They are black.
        _palette.AsSpan().Fill(0xFF000000);
        var colors = MemoryMarshal.AsBytes(_palette.AsSpan());
        var source = file.Slice(start - paletteLength * GifHeader.ColorLength, paletteLength * GifHeader.ColorLength);
        for (var i = 0; i < paletteLength; i++)
        {
            source.Slice(i * GifHeader.ColorLength, GifHeader.ColorLength).CopyTo(colors[(i * BytesPerPixel)..]);
        }
        _decoder.Start(pixelSize);
        return true;
    }

    // Draws the rows that are new. In a preview, the rows of the first passes fill those that come later.
    private void DrawRows(Rect32 area, int transparentIndex, bool isInterlaced, bool isPreview)
    {
        var visible = Clip(area);
        var rowCount = _pixelCount / area.Width;
        if (rowCount == _rowCount)
        {
            return;
        }

        var (first, last) = (int.MaxValue, 0);
        for (var i = _rowCount; i < rowCount; i++)
        {
            var (y, height) = (i, 1);
            if (isInterlaced)
            {
                (y, height) = GetInterlacedRow(i, area.Height);
            }
            var end = Math.Min(area.Top + y + (isPreview ? height : 1), visible.Bottom);
            y += area.Top;
            if (y >= end || visible.IsEmpty)
            {
                continue;
            }

            // Nothing is below the first frame, so its transparent pixels can replace those of a preview.
            var row = GetRow(y, visible.Left, visible.Right);
            DrawRow(_pixels.AsSpan(i * area.Width + visible.Left - area.Left, visible.Width), transparentIndex, isPreview, MemoryMarshal.Cast<byte, uint>(row));
            (first, last) = (Math.Min(first, y), Math.Max(last, end));
            while (++y < end)
            {
                row.CopyTo(GetRow(y, visible.Left, visible.Right));
            }
        }
        _rowCount = rowCount;
        if (first < last)
        {
            AddChange(new(visible.Left, first, visible.Right, last));
        }
        AvailableRowCount = Math.Max(AvailableRowCount, isInterlaced ? Math.Min(visible.Bottom, area.Top + rowCount * 8) : Math.Min(Size.Height, area.Top + rowCount));
    }

    private void DrawRow(ReadOnlySpan<byte> pixels, int transparentIndex, bool isPreview, Span<uint> row)
    {
        ReadOnlySpan<uint> palette = _palette;
        if (transparentIndex < 0)
        {
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = palette[pixels[x]];
            }
        }
        else
        {
            for (var x = 0; x < row.Length; x++)
            {
                var index = pixels[x];
                row[x] = index != transparentIndex ? palette[index] : isPreview ? 0 : row[x];
            }
        }
    }

    private static (int Row, int Height) GetInterlacedRow(int index, int height)
    {
        for (var pass = 0; pass < PassStarts.Length; pass++)
        {
            var (start, step) = (PassStarts[pass], PassSteps[pass]);
            var count = (height - start + step - 1) / step;
            if (index < count)
            {
                return (start + index * step, PassHeights[pass]);
            }
            index -= Math.Max(count, 0);
        }
        throw new ArgumentOutOfRangeException(nameof(index));
    }
}
