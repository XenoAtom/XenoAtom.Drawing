// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Codecs.Bmp;
using XenoAtom.Drawing.Codecs.Png;

namespace XenoAtom.Drawing.Codecs.Ico;

/// <summary>Decodes one image of an icon file that can arrive in parts. The decoder of its format does the work.</summary>
internal sealed class IcoFileDecoder(BitmapDecodeOptions options) : FileDecoder(options)
{
    private IcoEntry? _entry;
    private FileDecoder? _image;

    // How many bytes of the image its decoder has, and whether these are all
    private int _length;
    private bool _isImageComplete;

    public override Size32 DecodedSize => Info is null ? default : _image!.DecodedSize;

    public override int FrameCount => Info is null ? 0 : _image!.FrameCount;

    public override int? LoopCount => _image?.LoopCount;

    protected override BitmapInfo? ReadInfo()
    {
        if (_entry is null)
        {
            if (!IcoEntry.TryFind(File, Options.MinSize, out var entry))
            {
                return null;
            }
            _entry = entry;
        }

        // Four bytes tell the format
        var image = IcoCodec.GetImage(File, _entry.Value);
        if (_image is null)
        {
            if (image.Length < 4)
            {
                return null;
            }
            _image = IcoCodec.IsPng(image) ? new PngFileDecoder(Options) : new BmpFileDecoder(Options, isIcon: true);
        }
        Update(image);
        return _image.Info?.ForIcon(IcoCodec.Instance, _entry.Value.HotSpot);
    }

    protected override bool ReadFrames() => Update(IcoCodec.GetImage(File, _entry!.Value)) == BitmapDecodeStatus.Complete;

    protected override BitmapFrameInfo GetFrameInfo(int index) => _image!.GetFrame(index);

    protected override BitmapDecodeResult DecodeFrame(int frame, WritableBitmap target, CancellationToken cancellationToken) => _image!.Decode(frame, target, cancellationToken);

    protected override void Free() => _image?.Dispose();

    // Gives the decoder what is new.
    private BitmapDecodeStatus Update(ReadOnlySpan<byte> image)
    {
        if (_isImageComplete)
        {
            return BitmapDecodeStatus.Complete;
        }
        var data = image[_length..];
        _length = image.Length;
        _isImageComplete = IsFileComplete || _length == _entry!.Value.Length;
        return _image!.Update(data, _isImageComplete);
    }
}
