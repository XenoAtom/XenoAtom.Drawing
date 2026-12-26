// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Reads an image whose rows follow each other in the file.</summary>
internal sealed class PngRowSource : RowSource
{
    private readonly PngHeader _header;
    private readonly PngRowReader _reader;

    public PngRowSource(PngHeader header, ColorProfile profile, bool allowIncomplete)
        : base(header.Size, PngSamples.GetLayout(header), profile)
    {
        _header = header;
        _reader = new(header, allowIncomplete);
        _reader.StartPass(header.Size);
    }

    public override bool CanRepeat => false;

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        while (_reader.MoveNext(file, isComplete, cancellationToken))
        {
            PngSamples.Expand(_header, _reader.Current, sink.GetRow());
            sink.EndRow();
        }
        IsFinished = _reader.IsBroken || _reader.RemainingRowCount == 0 && _reader.CheckEnd(file, isComplete);
    }

    public override void Dispose() => _reader.Dispose();
}
