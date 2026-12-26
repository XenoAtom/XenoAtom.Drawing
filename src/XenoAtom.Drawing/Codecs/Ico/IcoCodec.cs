// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Codecs.Bmp;
using XenoAtom.Drawing.Codecs.Png;

namespace XenoAtom.Drawing.Codecs.Ico;

/// <summary>The codec for ICO and CUR, which only reads. Such a file has images of several sizes, and each is a small BMP or PNG file.</summary>
internal sealed class IcoCodec : IBitmapCodec
{
    public static readonly IcoCodec Instance = new();

    private IcoCodec()
    {
    }

    public string Name => "ICO";

    public IReadOnlyList<string> FileExtensions { get; } = [".ico", ".cur"];

    public bool CanDecode(ReadOnlySpan<byte> header) => IcoEntry.HasSignature(header);

    public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        info = null;
        if (!IcoEntry.TryFind(data, default, out var entry))
        {
            return false;
        }
        var image = GetImage(data, entry);
        if (IsPng(image))
        {
            PngCodec.Instance.TryReadInfo(image, out info);
        }
        else if (BmpHeader.TryReadIcon(image, out var header))
        {
            info = BmpCodec.CreateInfo(header);
        }
        info = info?.ForIcon(Instance, entry.HotSpot);
        return info is not null;
    }

    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!IcoEntry.TryFind(data, options.MinSize, out var entry))
        {
            throw BitmapInfo.Incomplete();
        }
        var image = GetImage(data, entry);
        if (IsPng(image))
        {
            return PngDecoder.Decode(image, options, cancellationToken);
        }
        return BmpDecoder.Decode(image, BmpHeader.TryReadIcon(image, out var header) ? header : throw BitmapInfo.Incomplete(), options, cancellationToken);
    }

    public BitmapDecoder CreateDecoder(BitmapDecodeOptions options) => new IcoFileDecoder(options);

    /// <summary>Gets the bytes of an image that have arrived.</summary>
    public static ReadOnlySpan<byte> GetImage(ReadOnlySpan<byte> data, IcoEntry entry)
        => entry.Position < data.Length ? data.Slice(entry.Position, Math.Min(entry.Length, data.Length - entry.Position)) : default;

    /// <summary>Gets whether an image is a PNG file. It has 4 bytes at least.</summary>
    public static bool IsPng(ReadOnlySpan<byte> image) => image.StartsWith(PngHeader.Signature[..4]);
}
