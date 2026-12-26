// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>Decodes a BMP file, or an image in an icon file, that can arrive in parts.</summary>
internal sealed class BmpFileDecoder(BitmapDecodeOptions options, bool isIcon) : ImageFileDecoder(options)
{
    private BmpHeader? _header;

    public override Size32 DecodedSize => _header?.Size ?? default;

    protected override BitmapOrientation Orientation => _header is null ? BitmapOrientation.Normal : BmpDecoder.GetOrientation(_header);

    protected override BitmapInfo? ReadInfo()
    {
        if (!(isIcon ? BmpHeader.TryReadIcon(File, out _header) : BmpHeader.TryRead(File, IsFileComplete, out _header)))
        {
            return null;
        }
        BmpDecoder.CheckLimits(_header, Options);
        return BmpCodec.CreateInfo(_header);
    }

    // Only the pixels tell where runs end. An icon has a mask after its pixels, but can also leave it out.
    protected override bool HasAllPixels() => _header is { Compression: BmpCompression.None, IsIcon: false } && File.Length >= _header.DataStart + _header.Stride * _header.Size.Height;

    protected override RowSource CreateSource() => BmpDecoder.CreateSource(_header!, Options);
}
