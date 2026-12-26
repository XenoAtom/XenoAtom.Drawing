// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Reads an image whose rows follow each other in the file.</summary>
internal sealed class PngRowSource(PngHeader header, ColorProfile profile, bool allowIncomplete) : PngSource(header, profile, allowIncomplete)
{
    public override bool CanRepeat => false;

    public override void Start(Size32 size, int chunk, uint type)
    {
        base.Start(size, chunk, type);
        Reader.StartPass(size);
    }

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        while (Reader.MoveNext(file, isComplete, cancellationToken))
        {
            PngSamples.Expand(Header, Reader.Current, sink.GetRow());
            sink.EndRow();
        }
        IsFinished = Reader.IsBroken || Reader.RemainingRowCount == 0 && Reader.CheckEnd(file, isComplete);
    }
}
