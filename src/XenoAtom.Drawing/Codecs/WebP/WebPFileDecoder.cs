// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Decodes a WebP file that can arrive in parts.</summary>
internal sealed class WebPFileDecoder(BitmapDecodeOptions options) : ImageFileDecoder(options)
{
    private readonly WebPHeader _header = new();

    public override Size32 DecodedSize => Info?.StoredSize ?? default;

    protected override BitmapInfo? ReadInfo()
    {
        if (!_header.TryReadMore(File))
        {
            return null;
        }
        Options.ThrowIfTooLarge(_header.Size, _header.Size, WebPSource.GetMemory(_header));
        if (_header.FrameStart > 0)
        {
            Animation = new WebPAnimation(_header, Options);
        }
        return WebPCodec.CreateInfo(_header);
    }

    protected override bool HasAllPixels() => File.Length - _header.Image.DataStart >= _header.Image.DataLength;

    protected override RowSource CreateSource() => WebPCodec.CreateSource(_header, Options);
}
