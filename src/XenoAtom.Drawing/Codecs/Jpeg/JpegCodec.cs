// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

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
        info = null;
        if (JpegReader.TryOpen(data) is not { } reader)
        {
            return false;
        }
        info = new()
        {
            Codec = this,
            StoredSize = reader.Size,
            Orientation = reader.Orientation,
            IsGray = reader.Colors == JpegColors.Gray,
        };
        return true;
    }

    public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken) => JpegDecoder.Decode(data, options, cancellationToken);
}
