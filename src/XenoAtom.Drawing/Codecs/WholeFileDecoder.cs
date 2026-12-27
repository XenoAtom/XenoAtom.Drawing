// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>The decoder for a codec that can only decode whole files. It has one frame, which appears when the file is complete.</summary>
internal sealed class WholeFileDecoder(IBitmapCodec codec, BitmapDecodeOptions options) : FileDecoder(options)
{
    /// <summary>Gets the whole size: only decoding would tell which smaller one the codec chooses.</summary>
    public override Size32 DecodedSize => Info is null ? default : Orientation.Turn(Info.StoredSize);

    public override int FrameCount => Info is null ? 0 : 1;

    public override int? LoopCount => null;

    protected override BitmapInfo? ReadInfo()
    {
        if (!codec.TryReadInfo(File, out var info))
        {
            return null;
        }
        Options.ThrowIfTooLarge(info.StoredSize, info.StoredSize, 0);
        return info;
    }

    protected override bool ReadFrames() => IsFileComplete;

    protected override BitmapFrameInfo GetFrameInfo(int index) => new() { IsComplete = IsFileComplete };

    protected override BitmapDecodeResult DecodeFrame(int frame, WritableBitmap target, CancellationToken cancellationToken)
    {
        if (!IsFileComplete)
        {
            return default;
        }

        var bitmap = codec.Decode(File, Options.ForWholeSize(target.Format), cancellationToken);
        if (bitmap.Size != target.Size)
        {
            throw new InvalidOperationException($"The codec for {codec.Name} has decoded {bitmap.Width} × {bitmap.Height} pixels, although it was asked for {target.Width} × {target.Height}.");
        }
        bitmap = bitmap.ConvertTo(target.Format, target.Alpha);
        var area = new Rect32(Point32.Zero, target.Size);
        target.Write(area, bitmap.Pixels, bitmap.Stride);
        return new() { Available = area, Changed = area, IsFinal = true };
    }

    protected override void Free()
    {
    }
}
