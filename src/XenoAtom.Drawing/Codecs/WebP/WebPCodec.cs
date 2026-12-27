// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>The codec for WebP, which only reads.</summary>
internal sealed class WebPCodec : IBitmapCodec
{
    public static readonly WebPCodec Instance = new();

    private WebPCodec()
    {
    }

    public string Name => "WebP";

    public IReadOnlyList<string> FileExtensions { get; } = [".webp"];

    public bool CanDecode(ReadOnlySpan<byte> header) => WebPHeader.HasSignature(header);

    public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        info = WebPHeader.TryRead(data, out var header) ? CreateInfo(header) : null;
        return info is not null;
    }

    /// <summary>Gets what a header says about the image.</summary>
    public static BitmapInfo CreateInfo(WebPHeader header) => new() { Codec = Instance, StoredSize = header.Size, HasAlpha = header.HasAlpha, Profile = header.Profile };

    /// <summary>Creates the source of the rows of an image, which begins at the first one.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public static WebPSource CreateSource(WebPHeader header, BitmapDecodeOptions options)
    {
        var source = new WebPSource(header, options);
        source.Start(header.Image);
        return source;
    }

    /// <summary>Decodes the image, or the first frame.</summary>
    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!WebPHeader.TryRead(data, out var header))
        {
            throw BitmapInfo.Incomplete();
        }
        options.ThrowIfTooLarge(header.Size, header.Size, WebPSource.GetMemory(header));
        if (header.FrameStart > 0)
        {
            using var animation = new WebPAnimation(header, options);
            animation.ReadFrames(data, isComplete: true);
            return animation.DecodeFirst(data, cancellationToken);
        }
        using var source = CreateSource(header, options);
        return source.ReadBitmap(data, BitmapOrientation.Normal, options.Format, cancellationToken);
    }

    public BitmapDecoder CreateDecoder(BitmapDecodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new WebPFileDecoder(options);
    }
}
