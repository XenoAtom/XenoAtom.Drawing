// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Decodes a JPEG file that can arrive in parts.</summary>
internal sealed class JpegFileDecoder(BitmapDecodeOptions options) : StillImageDecoder(options)
{
    // It is null as soon as a source reads on with it.
    private JpegReader? _reader = new();
    private bool _hasSingleScan;
    private Size32 _decodedSize;

    // Where to look for the next mark after the pixels
    private int _position;

    public override Size32 DecodedSize => _decodedSize;

    protected override BitmapInfo? ReadInfo()
    {
        var reader = _reader!;
        if (!reader.TryReadHeader(File))
        {
            return null;
        }
        var info = JpegCodec.CreateInfo(reader, File);
        var orientation = Options.IgnoreOrientation ? BitmapOrientation.Normal : info.Orientation;
        JpegDecoder.CheckLimits(reader, Options, orientation);
        _decodedSize = orientation.Turn(JpegDecoder.GetSize(reader, JpegDecoder.GetScale(reader, Options, orientation)));
        _hasSingleScan = reader.HasSingleScan;
        _position = reader.Position;
        return info;
    }

    protected override bool HasAllPixels()
    {
        while (JpegReader.FindMark(File, ref _position) is >= 0 and var mark)
        {
            // Any mark ends the bits of a scan. Further scans can come until the mark of the end.
            if (_hasSingleScan || mark == JpegReader.EndMark)
            {
                return true;
            }
            var rest = File[_position..];
            if (rest.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(rest) is var length && (length < 2 || rest.Length < length))
            {
                // The mark is found again with more of the file.
                _position -= 2;
                return false;
            }
            _position += length;
        }
        return false;
    }

    protected override RowSource CreateSource()
    {
        var reader = _reader ?? JpegReader.TryOpen(File)!;
        _reader = _hasSingleScan ? reader : null;
        return JpegDecoder.CreateSource(reader, Info!.Profile, Options, Orientation);
    }
}
