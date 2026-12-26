// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>The frames of a WebP file.</summary>
internal sealed class WebPAnimation : Animation
{
    // The place of a frame, its duration, and what happens with its pixels
    private const int FrameHeaderLength = 16;

    private readonly WebPHeader _header;
    private readonly WebPSource _source;
    private readonly FrameWriter _writer;
    private UnsafeList<FrameData> _data = new();

    // The next chunk to look at, and whether it is the one of the last frame
    private int _position;
    private bool _isInFrame;
    private bool _isAtEnd;

    /// <summary>Prepares the frames of a file whose size was checked.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public WebPAnimation(WebPHeader header, BitmapDecodeOptions options)
        : base(header.Size, BitmapOrientation.Normal, options.GetProfile(header.Profile, ColorModel.Rgb), options)
    {
        _header = header;
        _source = new(header, options);
        _writer = new(this, header.Size.Width, _source.Layout);
        _position = header.FrameStart;
        PlayCount = header.PlayCount;
    }

    // Where the pixels of a frame are, and whether they are drawn over what is there. Otherwise, they replace it.
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct FrameData(WebPImage Image, bool IsMixed);

    public override bool ReadFrames(ReadOnlySpan<byte> file, bool isComplete)
    {
        try
        {
            while (!_isAtEnd && ReadNext(file))
            {
            }
        }
        catch (BitmapDecodeException e) when (Options.AllowIncomplete && e.Error == BitmapDecodeError.Damaged && FrameCount > 0)
        {
            // The frames before the damage can be shown.
            _isAtEnd = true;
        }
        _isAtEnd |= isComplete;
        if (_isAtEnd)
        {
            if (FrameCount == 0)
            {
                throw WebPHeader.Damaged("It has no image.");
            }
            if (_isInFrame)
            {
                _isInFrame = false;
                CompleteFrame();
            }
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
        if (_position >= _header.FileEnd)
        {
            _isAtEnd = true;
            return false;
        }
        if (!WebPHeader.TryReadChunk(file, _position, out var type, out var length))
        {
            return false;
        }
        var start = _position + WebPHeader.ChunkHeaderLength;
        var end = (int)Math.Min(start + (long)length, int.MaxValue);
        if (type == WebPHeader.ANMF && !_isInFrame)
        {
            // Its pixels can be shown before all of the chunk is there.
            if (!TryAddFrame(file, start, end))
            {
                return false;
            }
            _isInFrame = true;
        }
        if (end > file.Length)
        {
            return false;
        }
        if (_isInFrame)
        {
            _isInFrame = false;
            CompleteFrame();
        }
        _position = WebPHeader.GetNextPosition(start, length);
        return true;
    }

    private bool TryAddFrame(ReadOnlySpan<byte> file, int start, int end)
    {
        if (end - start < FrameHeaderLength)
        {
            throw WebPHeader.Damaged("A frame has a wrong header.");
        }
        if (file.Length - start < FrameHeaderLength || !WebPImage.TryRead(file, start + FrameHeaderLength, end, out var image))
        {
            return false;
        }

        // The place is always even. Numbers of the size are one less than it.
        var content = file.Slice(start, FrameHeaderLength);
        var left = WebPHeader.ReadInt24(content) * 2;
        var top = WebPHeader.ReadInt24(content[3..]) * 2;
        var size = new Size32(WebPHeader.ReadInt24(content[6..]) + 1, WebPHeader.ReadInt24(content[9..]) + 1);
        if (image.Size != size || left + size.Width > Size.Width || top + size.Height > Size.Height)
        {
            throw WebPHeader.Damaged("A frame is not inside of the image, or its pixels have another size.");
        }

        var flags = content[15];
        var isMixed = (flags & 2) == 0 && image.HasAlpha;
        AddFrame(new AnimationFrame
        {
            Area = Rect32.FromSize(left, top, size.Width, size.Height),
            Duration = TimeSpan.FromMilliseconds((double)WebPHeader.ReadInt24(content[12..])),
            Disposal = (flags & 1) != 0 ? FrameDisposal.Clear : FrameDisposal.Keep,
            ReplacesArea = !isMixed,
        });
        _data.Add(new(image, isMixed));
        return true;
    }

    protected override bool Draw(int index, bool isNew, ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        if (isNew)
        {
            AvailableRowCount = 0;
            var data = _data[index];
            _source.Start(data.Image);
            _writer.Start(GetArea(index), data.IsMixed && !IsFirst(index));
        }
        return ReadRows(_source, _writer, file, isComplete, cancellationToken);
    }
}
