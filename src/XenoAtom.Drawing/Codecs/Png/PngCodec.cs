// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>The codec for PNG.</summary>
internal sealed class PngCodec : IBitmapCodec
{
    public static readonly PngCodec Instance = new();

    private PngCodec()
    {
    }

    public string Name => "PNG";

    public IReadOnlyList<string> FileExtensions { get; } = [".png"];

    public bool CanDecode(ReadOnlySpan<byte> header) => header.StartsWith(PngHeader.Signature);

    public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        info = PngHeader.TryRead(data, out var header) ? CreateInfo(header) : null;
        return info is not null;
    }

    /// <summary>Gets what a header says about the image.</summary>
    public static BitmapInfo CreateInfo(PngHeader header) => new()
    {
        Codec = Instance,
        StoredSize = header.Size,
        Orientation = header.Exif.Orientation,
        Density = header.Exif.GetDensity(header.Density),
        NaturalSize = header.Exif.GetNaturalSize(header.Size),
        BitsPerColor = header.ColorType == PngColorType.Palette ? 8 : header.BitDepth,

        // The frames of an animation can leave pixels of the image empty.
        HasAlpha = header.HasAlpha || header.PlayCount is not null,
        Profile = header.Profile,
        PeakLuminance = header.PeakLuminance,
        IsGray = header.ColorType is PngColorType.Gray or PngColorType.GrayAlpha,
    };

    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return PngDecoder.Decode(data, options, cancellationToken);
    }

    public BitmapDecoder CreateDecoder(BitmapDecodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new PngFileDecoder(options);
    }

    public bool CanEncode => true;

    public void Encode(Bitmap bitmap, BitmapEncodeOptions? options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(destination);
        if (options is not (null or PngEncodeOptions))
        {
            throw new ArgumentException($"The codec for PNG needs {nameof(PngEncodeOptions)}, not {options.GetType().Name}.", nameof(options));
        }
        PngEncoder.Encode(bitmap, (PngEncodeOptions?)options ?? PngEncodeOptions.Default, destination, cancellationToken);
    }
}
