// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>The codec for JPEG.</summary>
internal sealed class JpegCodec : IBitmapCodec
{
    public static readonly JpegCodec Instance = new();

    private JpegCodec()
    {
    }

    public string Name => "JPEG";

    public IReadOnlyList<string> FileExtensions { get; } = [".jpg", ".jpeg", ".jpe", ".jfif"];

    public bool CanDecode(ReadOnlySpan<byte> header) => header.StartsWith(JpegReader.Signature);

    public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        info = JpegReader.TryOpen(data) is { } reader ? CreateInfo(reader, data) : null;
        return info is not null;
    }

    /// <summary>Gets what a file says about its image.</summary>
    /// <param name="reader">The file, after the header of its first scan was read.</param>
    /// <param name="data">The file, or its start.</param>
    public static BitmapInfo CreateInfo(JpegReader reader, ReadOnlySpan<byte> data) => new()
    {
        Codec = Instance,
        StoredSize = reader.Size,
        Orientation = reader.Exif.Orientation,
        Density = reader.Exif.GetDensity(reader.Density),
        NaturalSize = reader.Exif.GetNaturalSize(reader.Size),
        IsGray = reader.Colors == JpegColors.Gray,
        HasGainMap = reader.HasGainMap,
        Profile = reader.GetProfile(data),
    };

    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return JpegDecoder.Decode(data, options, cancellationToken);
    }

    public BitmapDecoder CreateDecoder(BitmapDecodeOptions options) => new JpegFileDecoder(options);

    public bool CanEncode => true;

    public void Encode(Bitmap bitmap, BitmapEncodeOptions? options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(destination);
        if (options is not (null or JpegEncodeOptions))
        {
            throw new ArgumentException($"The codec for JPEG needs {nameof(JpegEncodeOptions)}, not {options.GetType().Name}.", nameof(options));
        }
        JpegEncoder.Encode(bitmap, (JpegEncodeOptions?)options ?? JpegEncodeOptions.Default, destination, cancellationToken);
    }
}
