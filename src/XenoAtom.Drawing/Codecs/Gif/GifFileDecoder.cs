// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Gif;

/// <summary>Decodes a GIF file that can arrive in parts.</summary>
internal sealed class GifFileDecoder(BitmapDecodeOptions options) : FileDecoder(options)
{
    private GifAnimation? _animation;

    public override Size32 DecodedSize => Info?.StoredSize ?? default;

    public override int FrameCount => _animation?.FrameCount ?? 0;

    public override int? LoopCount => _animation?.LoopCount;

    protected override BitmapInfo? ReadInfo()
    {
        if (!GifHeader.TryRead(File, out var header))
        {
            return null;
        }
        Options.ThrowIfTooLarge(header.Size, header.Size, Animation.GetMemory(header.Size));
        _animation = new(header, Options);
        return GifCodec.CreateInfo(header);
    }

    protected override bool ReadFrames() => _animation!.ReadFrames(File, IsFileComplete);

    protected override BitmapFrameInfo GetFrameInfo(int index) => _animation!.GetFrame(index);

    protected override BitmapDecodeResult DecodeFrame(int frame, WritableBitmap target, CancellationToken cancellationToken)
        => _animation!.Decode(frame, File, IsFileComplete, target, cancellationToken);

    protected override void Free() => _animation?.Dispose();
}
