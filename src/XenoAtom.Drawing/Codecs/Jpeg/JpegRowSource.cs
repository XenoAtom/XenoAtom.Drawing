// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>
/// Decodes a file whose first scan has everything. Each row of units goes from bits to pixels at once, and only these samples are in memory.
/// </summary>
internal sealed class JpegRowSource : RowSource
{
    private readonly bool _allowIncomplete;
    private readonly JpegOutput _output;
    private readonly JpegScanPart[] _parts;

    // What the next row of units starts with
    private readonly int[] _previousDc = new int[4];
    private JpegBitReader.State _bits;
    private JpegRestarts _restarts;
    private int _unitRow;

    /// <summary>Allocates the samples.</summary>
    /// <param name="reader">The file, after the header of its first scan was read. The source does not change it.</param>
    /// <param name="scale">The size of a block in the result, where 8 is the whole size.</param>
    /// <param name="profile">What the numbers mean. It is supported.</param>
    /// <param name="allowIncomplete">Whether the image ends where the file is damaged.</param>
    public JpegRowSource(JpegReader reader, int scale, ColorProfile profile, bool allowIncomplete)
        : base(JpegDecoder.GetSize(reader, scale), JpegOutput.GetLayout(reader, profile), profile)
    {
        _allowIncomplete = allowIncomplete;
        _output = new(reader, Size, scale, Layout);
        _parts = JpegScanPart.Create(reader);
        _bits = new(reader.Position, 0, 0);
        _restarts = new(reader.RestartInterval);
    }

    public override bool CanRepeat => false;

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        var bits = new JpegBitReader(file, _bits);
        Span<int> previousDc = stackalloc int[4];
        _previousDc.CopyTo(previousDc);
        while (!IsFinished)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var restarts = _restarts;
            if (ReadUnits(ref bits, ref restarts, previousDc) is { } failure)
            {
                if (!isComplete && bits.IsAtEndOfData)
                {
                    // Only a part of this row has arrived. It begins again when there is more.
                    return;
                }
                IsFinished = _allowIncomplete ? true : throw JpegReader.Damaged(failure);
                return;
            }

            _output.EndUnitRow(sink);
            _bits = bits.Save();
            _restarts = restarts;
            previousDc.CopyTo(_previousDc);
            IsFinished = ++_unitRow == _output.UnitRowCount;
        }
    }

    public override void Dispose() => _output.Dispose();

    // Returns what is wrong if this is not a whole row.
    private string? ReadUnits(ref JpegBitReader bits, ref JpegRestarts restarts, scoped Span<int> previousDc)
    {
        var output = _output;
        var parts = _parts;
        Span<short> block = stackalloc short[64];
        block.Clear();
        for (var unit = 0; unit < output.UnitsPerRow; unit++)
        {
            if (!restarts.TryNext(ref bits, previousDc))
            {
                return JpegDecoder.NoRestart;
            }
            for (var i = 0; i < parts.Length; i++)
            {
                ref readonly var part = ref parts[i];
                var plane = output.Planes[part.ComponentIndex];
                var samples = plane.Samples;
                var (stride, size) = (plane.Stride, plane.BlockSize);
                for (var y = 0; y < part.Vertical; y++)
                {
                    for (var x = 0; x < part.Horizontal; x++)
                    {
                        var last = bits.ReadBlock(block, ref previousDc[i], part.DcTable!, part.AcTable!);
                        if (last < 0)
                        {
                            return JpegDecoder.NoCode;
                        }
                        JpegInverseTransform.Transform(block, part.Factors, last, size, samples[((y * stride + unit * part.Horizontal + x) * size)..], stride);
                        if (last == 0)
                        {
                            block[0] = 0;
                        }
                        else
                        {
                            block.Clear();
                        }
                    }
                }
            }
        }
        return bits.IsExhausted ? JpegDecoder.NoPixels : null;
    }
}
