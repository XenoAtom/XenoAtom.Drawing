// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Codecs.Gif;

/// <summary>The codec for GIF, which only reads.</summary>
internal sealed class GifCodec : IBitmapCodec
{
    public static readonly GifCodec Instance = new();

    private GifCodec()
    {
    }

    public string Name => "GIF";

    public IReadOnlyList<string> FileExtensions { get; } = [".gif"];

    public bool CanDecode(ReadOnlySpan<byte> header) => GifHeader.HasSignature(header);

    public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        info = GifHeader.TryRead(data, out var header) ? CreateInfo(header) : null;
        return info is not null;
    }

    /// <summary>Gets what a file says about its image. Any frame can have transparent pixels.</summary>
    public static BitmapInfo CreateInfo(GifHeader header) => new() { Codec = Instance, StoredSize = header.Size, HasAlpha = true };

    /// <summary>Decodes the first frame.</summary>
    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!GifHeader.TryRead(data, out var header))
        {
            throw BitmapInfo.Incomplete();
        }
        options.ThrowIfTooLarge(header.Size, header.Size, Animation.GetMemory(header.Size));
        using var animation = new GifAnimation(header, options);
        animation.ReadFrames(data, isComplete: true);
        return animation.DecodeFirst(data, cancellationToken);
    }

    public BitmapDecoder CreateDecoder(BitmapDecodeOptions options) => new GifFileDecoder(options);
}
