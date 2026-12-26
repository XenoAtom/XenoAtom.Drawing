// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Decodes a PNG file that can arrive in parts.</summary>
internal sealed class PngFileDecoder(BitmapDecodeOptions options) : ImageFileDecoder(options)
{
    private readonly PngHeader _header = new();

    // The first chunk with pixels that has not arrived completely
    private int _chunk;

    public override Size32 DecodedSize => Info is null ? default : Orientation.Turn(Info.StoredSize);

    protected override BitmapInfo? ReadInfo()
    {
        if (!_header.TryReadMore(File))
        {
            return null;
        }
        PngDecoder.CheckLimits(_header, Options, isAnimated: _header.PlayCount is not null);
        _chunk = _header.DataStart;
        var info = PngCodec.CreateInfo(_header);
        if (_header.PlayCount is not null)
        {
            Animation = new PngAnimation(_header, Options.IgnoreOrientation ? BitmapOrientation.Normal : _header.Exif.Orientation, Options);
        }
        return info;
    }

    protected override bool HasAllPixels()
    {
        var length = 0L;
        return PngHeader.SkipPixels(File, ref _chunk, ref length);
    }

    protected override RowSource CreateSource() => PngDecoder.CreateSource(_header, Options);
}
