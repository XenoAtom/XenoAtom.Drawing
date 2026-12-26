// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Reads the rows of the image of a WebP file, or of its frames one after the other.</summary>
internal sealed class WebPSource : RowSource
{
    private readonly BitmapDecodeOptions _options;

    // The number of bytes that are left for prefix codes, whose number only the pixels tell
    private readonly long _maxCodeMemory;
    private WebPImage _image;
    private Vp8Decoder? _lossy;
    private Vp8LDecoder? _lossless;

    // The alpha of a lossy image, and whether it is decoded
    private WebPAlpha? _alpha;
    private bool _hasAlpha;

    /// <summary>Creates the source for a file. <see cref="Start"/> has to follow.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public WebPSource(WebPHeader header, BitmapDecodeOptions options)
        : base(header.Size, header.HasAlpha ? RowLayout.Rgba8 : RowLayout.Rgbx8, options.GetProfile(header.Profile, ColorModel.Rgb))
    {
        _options = options;
        _maxCodeMemory = options.MaxMemory - RowWriter.GetMemory(header.Size, options.Format) - GetMemory(header);
    }

    public override bool CanRepeat => false;

    /// <summary>Gets the number of bytes that decoding needs, beside the bitmap, the rows in work and the prefix codes.</summary>
    public static long GetMemory(WebPHeader header)
    {
        var size = header.Size;
        var pixelCount = (long)size.Width * size.Height;
        if (header.FrameStart > 0)
        {
            // Each frame can have any format.
            return Animation.GetMemory(size) + Vp8LDecoder.GetMemory(size) + pixelCount + Vp8Decoder.GetMemory(size.Width);
        }
        return header.Image.IsLossless ? Vp8LDecoder.GetMemory(size)
            : Vp8Decoder.GetMemory(size.Width) + (header.HasAlpha ? pixelCount + Vp8LDecoder.GetMemory(size) : 0);
    }

    /// <summary>Begins with an image or with a frame.</summary>
    public void Start(WebPImage image)
    {
        _image = image;
        _hasAlpha = false;
        Size = image.Size;
        IsFinished = false;
        if (image.IsLossless)
        {
            _lossless ??= new();
            _lossless.Start(image.Size, Vp8LDecoder.HeaderLength, image.HasAlpha, _maxCodeMemory);
        }
        else
        {
            _lossy ??= new();
            _lossy.Start(image.Size);
        }
    }

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        if (IsFinished)
        {
            return;
        }
        var data = file.Slice(_image.DataStart, Math.Min(_image.DataLength, file.Length - _image.DataStart));
        isComplete |= data.Length == _image.DataLength;
        try
        {
            if (_image.AlphaStart > 0 && !_hasAlpha)
            {
                ReadAlpha(file.Slice(_image.AlphaStart, _image.AlphaLength), cancellationToken);
            }
            IsFinished = _image.IsLossless ? _lossless!.Read(data, isComplete, sink, cancellationToken)
                : _lossy!.Read(data, isComplete, _hasAlpha ? _alpha!.Values : default, sink, cancellationToken);
        }
        catch (BitmapDecodeException e) when (_options.AllowIncomplete && e.Error == BitmapDecodeError.Damaged)
        {
            IsFinished = true;
        }
    }

    public override void Dispose()
    {
        _lossy?.Dispose();
        _lossless?.Dispose();
        _alpha?.Dispose();
    }

    private void ReadAlpha(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        _alpha ??= new();
        _lossless ??= new();
        try
        {
            _alpha.Decode(data, _image.Size, _lossless, _maxCodeMemory, cancellationToken);
        }
        catch (BitmapDecodeException e) when (_options.AllowIncomplete && e.Error == BitmapDecodeError.Damaged)
        {
            // The colors can still be shown.
            _alpha.Fill(_image.Size);
        }
        _hasAlpha = true;
    }
}
