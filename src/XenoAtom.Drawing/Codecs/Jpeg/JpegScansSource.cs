// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>
/// Decodes a file that sends its pixels in several scans: a progressive one, or one with a scan for each component. It keeps the coefficients of the
/// whole image. As soon as each component had one scan, all pixels can be shown, and each further scan brings details.
/// </summary>
internal sealed class JpegScansSource : RowSource
{
    // Files have about ten. Each one goes over all blocks, even if it has only a few bytes.
    private const int MaxScanCount = 256;

    private readonly bool _allowIncomplete;
    private readonly JpegReader _reader;
    private readonly JpegOutput _output;
    private JpegCoefficients? _coefficients;

    // The current scan: its header was read, and its bits come next.
    private bool _hasScan = true;
    private int _scanCount = 1;

    // Where to look for the mark after the current scan
    private int _searchPosition;
    private bool _hasAllScans;
    private bool _hasPixels;

    // Where the rows went the last time, or null if there is something new since then
    private RowSink? _sink;

    /// <summary>Allocates the samples of a row of units.</summary>
    /// <param name="reader">The file, after the header of its first scan was read. It belongs to the source now, which reads on with it.</param>
    /// <param name="scale">The size of a block in the result, where 8 is the whole size.</param>
    /// <param name="profile">What the numbers mean. It is supported.</param>
    /// <param name="allowIncomplete">Whether the image has only the details before the first damage.</param>
    public JpegScansSource(JpegReader reader, int scale, ColorProfile profile, bool allowIncomplete)
        : base(JpegDecoder.GetSize(reader, scale), JpegOutput.GetLayout(reader, profile), profile)
    {
        _allowIncomplete = allowIncomplete;
        _reader = reader;
        _output = new(reader, Size, scale, Layout);
        _searchPosition = reader.Position;
    }

    public override bool CanRepeat => true;

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        if (!_hasAllScans && ReadScans(file, isComplete, cancellationToken) is { } failure)
        {
            _hasAllScans = _allowIncomplete ? true : throw JpegReader.Damaged(failure);
        }
        if (_hasPixels && _sink != sink)
        {
            sink.Restart();
            _coefficients!.Transform(_output, sink, cancellationToken);
            _sink = sink;
        }
        IsFinished = _hasAllScans;
    }

    public override void Dispose() => _output.Dispose();

    // Returns what is wrong if the file is damaged. What was read before that stays.
    private string? ReadScans(ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (_hasScan)
            {
                // Do not allocate memory for more pixels than the bytes can give.
                if (_coefficients is null && !JpegDecoder.CanHaveAllPixels(_reader, file.Length))
                {
                    return isComplete ? JpegDecoder.NoPixels : null;
                }

                // Only whole scans are decoded, so a pixel does not change again and again while one arrives.
                if (!isComplete && JpegReader.FindMark(file, ref _searchPosition) < 0)
                {
                    return null;
                }
                _coefficients ??= new(_reader);
                _sink = null;
                if (ReadScan(file, _coefficients, out var position, cancellationToken) is { } failure)
                {
                    return failure;
                }
                _hasPixels = Array.TrueForAll(_reader.Components, static component => component.KnownBits[0] >= 0);
                _hasScan = false;
                _searchPosition = position;
            }

            JpegReader.Result next;
            try
            {
                next = _reader.ReadNext(file, _searchPosition);
            }
            catch (BitmapDecodeException) when (_allowIncomplete)
            {
                _hasAllScans = true;
                return null;
            }

            _searchPosition = _reader.Position;
            if (next == JpegReader.Result.Scan)
            {
                _hasScan = true;
                if (++_scanCount > MaxScanCount)
                {
                    _hasAllScans = _allowIncomplete ? true : throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG file has more than {MaxScanCount} scans.");
                    return null;
                }
                continue;
            }
            if (next == JpegReader.Result.DataEnds && !isComplete)
            {
                return null;
            }

            // A file can leave out details, even if this is rare. Without the mark of the end, nobody knows whether it wanted to.
            _hasAllScans = true;
            return _hasPixels && (next == JpegReader.Result.End || Array.TrueForAll(_reader.Components, static component => !component.KnownBits.ContainsAnyExcept((sbyte)0)))
                ? null
                : JpegDecoder.NoPixels;
        }
    }

    // Returns what is wrong if this is not a whole scan.
    private string? ReadScan(ReadOnlySpan<byte> file, JpegCoefficients coefficients, out int position, CancellationToken cancellationToken)
    {
        var reader = _reader;
        var bits = new JpegBitReader(file, reader.Position);
        var restarts = new JpegRestarts(reader.RestartInterval);
        Span<int> previousDc = stackalloc int[4];
        previousDc.Clear();
        var parts = JpegScanPart.Create(reader);
        var (first, end) = (reader.Band.First, reader.Band.Last + 1);
        var (previousBit, low) = reader.Bits;
        position = reader.Position;

        // A scan of a single component has its blocks row by row, without those that only fill up units.
        var isSingle = parts.Length == 1;
        var component = reader.Scan[0].Component;
        var (unitsPerRow, unitRowCount) = isSingle ? component.Blocks : new Size32(component.AllBlocks.Width / component.Horizontal, component.AllBlocks.Height / component.Vertical);
        for (var unitRow = 0; unitRow < unitRowCount; unitRow++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var unit = 0; unit < unitsPerRow; unit++)
            {
                if (!restarts.TryNext(ref bits, previousDc))
                {
                    return JpegDecoder.NoRestart;
                }
                for (var i = 0; i < parts.Length; i++)
                {
                    ref readonly var part = ref parts[i];
                    var (horizontal, vertical) = isSingle ? (1, 1) : (part.Horizontal, part.Vertical);
                    for (var y = 0; y < vertical; y++)
                    {
                        for (var x = 0; x < horizontal; x++)
                        {
                            var block = coefficients.GetBlock(part.ComponentIndex, unit * horizontal + x, unitRow * vertical + y);
                            bool isValid;
                            if (!reader.IsProgressive)
                            {
                                isValid = bits.ReadBlock(block, ref previousDc[i], part.DcTable!, part.AcTable!) >= 0;
                            }
                            else if (first > 0)
                            {
                                isValid = previousBit == 0 ? bits.ReadAcFirst(block, part.AcTable!, first, end, low) : bits.ReadAcNext(block, part.AcTable!, first, end, low);
                            }
                            else if (previousBit == 0)
                            {
                                isValid = bits.ReadDcFirst(ref block[0], ref previousDc[i], part.DcTable!, low);
                            }
                            else
                            {
                                bits.ReadDcNext(ref block[0], low);
                                isValid = true;
                            }
                            if (!isValid)
                            {
                                return JpegDecoder.NoCode;
                            }
                        }
                    }
                }

                // Not only after each row, because the details until here may be shown.
                if (bits.IsExhausted)
                {
                    return JpegDecoder.NoPixels;
                }
            }
        }
        position = bits.Position;
        return null;
    }
}
