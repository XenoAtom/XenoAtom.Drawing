// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>The codec for BMP, which only reads.</summary>
internal sealed class BmpCodec : IBitmapCodec
{
    public static readonly BmpCodec Instance = new();

    private BmpCodec()
    {
    }

    public string Name => "BMP";

    public IReadOnlyList<string> FileExtensions { get; } = [".bmp", ".dib"];

    public bool CanDecode(ReadOnlySpan<byte> header) => BmpHeader.HasSignature(header);

    public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        info = BmpHeader.TryRead(data, isComplete: false, out var header) ? CreateInfo(header) : null;
        return info is not null;
    }

    /// <summary>Gets what a header says about the image.</summary>
    public static BitmapInfo CreateInfo(BmpHeader header) => new()
    {
        Codec = Instance,
        StoredSize = header.Size,
        BitsPerColor = header.BitsPerColor,
        HasAlpha = header.HasAlpha,
        Profile = header.Profile,
        Density = header.Density,
    };

    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return BmpDecoder.Decode(data, BmpHeader.TryRead(data, isComplete: true, out var header) ? header : throw BitmapInfo.Incomplete(), options, cancellationToken);
    }

    public BitmapDecoder CreateDecoder(BitmapDecodeOptions options) => new BmpFileDecoder(options, isIcon: false);
}
