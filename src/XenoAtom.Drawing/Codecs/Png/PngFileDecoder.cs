// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Decodes a PNG file that can arrive in parts.</summary>
internal sealed class PngFileDecoder(BitmapDecodeOptions options) : StillImageDecoder(options)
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
        PngDecoder.CheckLimits(_header, Options);
        _chunk = _header.DataStart;
        return PngCodec.CreateInfo(_header);
    }

    protected override bool HasAllPixels()
    {
        var length = 0L;
        return PngHeader.SkipPixels(File, ref _chunk, ref length);
    }

    protected override RowSource CreateSource() => PngDecoder.CreateSource(_header, Options);
}
