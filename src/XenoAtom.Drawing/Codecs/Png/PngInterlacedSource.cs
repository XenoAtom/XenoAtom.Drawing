// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>
/// Reads an interlaced image: seven small images that lie in each other, from few pixels to all. Until the last one has arrived, a pixel shows the
/// color of the nearest one above it and at its left.
/// </summary>
internal sealed class PngInterlacedSource : PngSource
{
    private readonly int _bytesPerPixel;
    private int _stride;

    // All pixels of the image, at their final places. Those that have not arrived are anything.
    private readonly byte[] _image;
    private readonly byte[] _passRow;

    // The current pass, and the number of its rows that have arrived.
    private int _pass;
    private int _passRowCount;

    // Where the rows went the last time, or null if there is something new since then.
    private RowSink? _sink;

    /// <summary>Allocates the image, whose size was checked.</summary>
    public PngInterlacedSource(PngHeader header, ColorProfile profile, bool allowIncomplete)
        : base(header, profile, allowIncomplete)
    {
        _bytesPerPixel = Layout.BytesPerPixel;
        _image = ArrayPool<byte>.Shared.Rent((int)GetMemory(header));
        _passRow = ArrayPool<byte>.Shared.Rent(header.Size.Width * _bytesPerPixel);
    }

    public override bool CanRepeat => true;

    public override void Start(Size32 size, int chunk, uint type)
    {
        base.Start(size, chunk, type);
        _stride = size.Width * _bytesPerPixel;
        (_pass, _passRowCount, _sink) = (0, 0, null);
        Reader.StartPass(PngPass.All[0].GetSize(size));
    }

    private bool HasAllPasses => _pass == PngPass.All.Length;

    /// <summary>Gets the number of bytes of the whole image that the source keeps.</summary>
    public static long GetMemory(PngHeader header) => (long)header.Size.Width * header.Size.Height * PngSamples.GetLayout(header).BytesPerPixel;

    public override void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken)
    {
        while (!HasAllPasses && Reader.MoveNext(file, isComplete, cancellationToken))
        {
            var pass = PngPass.All[_pass];
            var pixels = _passRow.AsSpan(0, pass.GetSize(Size).Width * _bytesPerPixel);
            PngSamples.Expand(Header, Reader.Current, pixels);
            Scatter(pixels, GetRow(pass.Y + _passRowCount * pass.StepY), pass);
            _passRowCount++;
            _sink = null;
            if (Reader.RemainingRowCount == 0)
            {
                StartNextPass();
            }
        }
        var isFinished = Reader.IsBroken || HasAllPasses && Reader.CheckEnd(file, isComplete);
        if (_sink != sink && (_pass > 0 || _passRowCount > 0))
        {
            WriteRows(sink, cancellationToken);
            _sink = sink;
        }
        IsFinished = isFinished;
    }

    public override void Dispose()
    {
        base.Dispose();
        ArrayPool<byte>.Shared.Return(_passRow);
        ArrayPool<byte>.Shared.Return(_image);
    }

    private Span<byte> GetRow(int y) => _image.AsSpan(y * _stride, _stride);

    // A small image does not have all passes.
    private void StartNextPass()
    {
        _passRowCount = 0;
        while (++_pass < PngPass.All.Length)
        {
            var size = PngPass.All[_pass].GetSize(Size);
            if (!size.IsEmpty)
            {
                Reader.StartPass(size);
                return;
            }
        }
    }

    private void Scatter(ReadOnlySpan<byte> pixels, Span<byte> row, PngPass pass)
    {
        var to = pass.X * _bytesPerPixel;
        for (var from = 0; from < pixels.Length; from += _bytesPerPixel)
        {
            pixels.Slice(from, _bytesPerPixel).CopyTo(row[to..]);
            to += pass.StepX * _bytesPerPixel;
        }
    }

    private void WriteRows(RowSink sink, CancellationToken cancellationToken)
    {
        // Each row of the first pass stands for the ones below it too.
        var rowCount = _pass > 0 ? Size.Height : Math.Min(Size.Height, _passRowCount * PngPass.All[0].Height);
        sink.Restart();
        for (var y = 0; y < rowCount; y++)
        {
            if (y % 64 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            if (HasAllPasses)
            {
                GetRow(y).CopyTo(sink.GetRow());
            }
            else
            {
                WriteCoarseRow(y, sink.GetRow());
            }
            sink.EndRow();
        }
    }

    // Lays the pixels of all passes that reach this row over each other, the finest ones last.
    private void WriteCoarseRow(int y, Span<byte> row)
    {
        for (var i = 0; i <= _pass; i++)
        {
            var pass = PngPass.All[i];
            var (passRow, rest) = Math.DivRem(y - pass.Y, pass.StepY);
            if (y < pass.Y || rest >= pass.Height || i == _pass && passRow >= _passRowCount)
            {
                continue;
            }

            var known = GetRow(y - rest);
            for (var x = (int)pass.X; x < Size.Width; x += pass.StepX)
            {
                var pixel = known.Slice(x * _bytesPerPixel, _bytesPerPixel);
                for (var right = Math.Min(x + pass.Width, Size.Width) - 1; right >= x; right--)
                {
                    pixel.CopyTo(row[(right * _bytesPerPixel)..]);
                }
            }
        }
    }
}
