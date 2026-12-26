// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>The frames of a PNG file. The chunks before its pixels have promised some.</summary>
internal sealed class PngAnimation : Animation
{
    private readonly PngHeader _header;
    private readonly PngSource _source;
    private readonly FrameWriter _writer;
    private UnsafeList<FrameData> _data = new();

    // The next chunk to look at, and the number that the next one of a frame has to have
    private int _position;
    private uint _nextNumber;

    // Whether the last frame can still get pixels.
    private bool _isInFrame;
    private bool _isAtEnd;

    // Whether the source reads the frame that is drawn.
    private bool _isStarted;

    /// <summary>Prepares the frames of a file whose size was checked.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public PngAnimation(PngHeader header, BitmapOrientation orientation, BitmapDecodeOptions options)
        : base(header.Size, orientation, options.GetProfile(header.Profile, PngSamples.GetLayout(header).Model), options)
    {
        _header = header;
        _source = PngDecoder.CreateSource(header, options);
        _writer = new(this, header.Size.Width, _source.Layout);
        _position = header.FrameStart > 0 ? header.FrameStart : header.DataStart;
        PlayCount = header.PlayCount ?? 1;
    }

    // Where the pixels of a frame are.
    [StructLayout(LayoutKind.Auto)]
    private struct FrameData
    {
        /// <summary>The position of the first chunk with pixels, or 0 if it has not arrived.</summary>
        public int Chunk;

        /// <summary>Where its last chunk ends, or 0 if more can come. What follows does not count, such as chunks after one that is damaged.</summary>
        public int End;

        /// <summary>The type of all chunks with pixels: the first frame can be the image of the file.</summary>
        public uint Type;

        /// <summary>Whether the pixels are drawn over what is there. Otherwise, they replace it.</summary>
        public bool IsMixed;
    }

    public override bool ReadFrames(ReadOnlySpan<byte> file, bool isComplete)
    {
        try
        {
            while (!_isAtEnd && ReadNext(file))
            {
            }
        }
        catch (BitmapDecodeException e) when (Options.AllowIncomplete && e.Error == BitmapDecodeError.Damaged)
        {
            // The frames before the damage can be shown.
            _isAtEnd = true;
            EndFrame(_position);
        }
        if (isComplete && !_isAtEnd)
        {
            _isAtEnd = true;
            EndFrame(file.Length);
        }
        return _isAtEnd;
    }

    public override void Dispose()
    {
        base.Dispose();
        _source.Dispose();
        _writer.Dispose();
    }

    // Reads a chunk. Returns false if it has not arrived completely.
    private bool ReadNext(ReadOnlySpan<byte> file)
    {
        if (file.Length - _position < 8)
        {
            return false;
        }
        var type = PngHeader.GetType(file, _position);
        var length = PngHeader.GetLength(file, _position);
        if (_isInFrame && _data[_data.Count - 1] is { Chunk: > 0 } last && type != last.Type)
        {
            EndFrame(_position);
        }
        if (type == PngHeader.fdAT)
        {
            // This comes before anybody reads the pixels after the number, or a decoder would show some that do not count.
            if (!_isInFrame || length < 4)
            {
                throw PngHeader.Damaged("A chunk with pixels, fdAT, belongs to no frame.");
            }
            if (file.Length - _position < 12)
            {
                return false;
            }
            CheckNumber(file[(_position + 8)..]);
        }
        if (_isInFrame && type == _data[_data.Count - 1].Type)
        {
            // The pixels can be shown before all of the chunk is there.
            ref var data = ref _data[_data.Count - 1];
            data.Chunk = data.Chunk > 0 ? data.Chunk : _position;
        }
        if (type == PngHeader.IEND)
        {
            _isAtEnd = true;
            return false;
        }
        if (length + 12L > file.Length - _position)
        {
            return false;
        }

        var content = file.Slice(_position + 8, length);
        switch (type)
        {
            case PngHeader.fcTL:
                if (length != 26 || !PngHeader.IsChecksumRight(file, _position, length))
                {
                    throw PngHeader.Damaged("A frame has a wrong header, the chunk fcTL.");
                }
                CheckNumber(content);
                EndFrame(_position);
                AddFrame(content[4..]);
                _nextNumber++;
                break;

            case PngHeader.fdAT:
                _nextNumber++;
                break;
        }
        _position += length + 12;
        return true;
    }

    private void CheckNumber(ReadOnlySpan<byte> content)
    {
        if (BinaryPrimitives.ReadUInt32BigEndian(content) != _nextNumber)
        {
            throw PngHeader.Damaged("The parts of its frames are missing, or have a wrong order.");
        }
    }

    private void AddFrame(ReadOnlySpan<byte> content)
    {
        var width = BinaryPrimitives.ReadUInt32BigEndian(content);
        var height = BinaryPrimitives.ReadUInt32BigEndian(content[4..]);
        var left = BinaryPrimitives.ReadUInt32BigEndian(content[8..]);
        var top = BinaryPrimitives.ReadUInt32BigEndian(content[12..]);
        var (disposal, blending) = (content[20], content[21]);

        // Before the pixels of the image, it is about these.
        var type = _position < _header.DataStart ? PngHeader.IDAT : PngHeader.fdAT;
        var isInside = width > 0 && height > 0 && (ulong)left + width <= (uint)Size.Width && (ulong)top + height <= (uint)Size.Height;
        if (!isInside || type == PngHeader.IDAT && (width != Size.Width || height != Size.Height) || disposal > 2 || blending > 1)
        {
            throw PngHeader.Damaged("A frame is not inside of the image, or says something about its pixels that does not exist.");
        }

        // The duration is a fraction of a second. Without a number below its line, that is 100.
        var above = BinaryPrimitives.ReadUInt16BigEndian(content[16..]);
        var below = BinaryPrimitives.ReadUInt16BigEndian(content[18..]);
        AddFrame(new AnimationFrame
        {
            Area = Rect32.FromSize((int)left, (int)top, (int)width, (int)height),
            Duration = new(above * TimeSpan.TicksPerSecond / (below == 0 ? 100 : below)),
            Disposal = (FrameDisposal)disposal,
            ReplacesArea = blending == 0 || !_header.HasAlpha,
        });
        _data.Add(new() { Type = type, IsMixed = blending == 1 && _header.HasAlpha });
        _isInFrame = true;
    }

    private void EndFrame(int end)
    {
        if (_isInFrame)
        {
            _isInFrame = false;
            _data[_data.Count - 1].End = end;
            CompleteFrame();
        }
    }

    protected override bool Draw(int index, bool isNew, ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        if (isNew)
        {
            AvailableRowCount = 0;
            _isStarted = false;
        }
        var data = _data[index];
        if (data.Chunk == 0)
        {
            if (!isComplete)
            {
                return false;
            }
            return Options.AllowIncomplete ? true : throw PngHeader.Damaged("A frame has no pixels.");
        }
        if (!_isStarted)
        {
            _isStarted = true;
            var area = GetArea(index);
            _source.Start(area.Size, data.Chunk, data.Type);
            _writer.Start(area, data.IsMixed && !IsFirst(index));
        }
        return ReadRows(_source, _writer, data.End > 0 ? file[..data.End] : file, isComplete, cancellationToken);
    }
}
