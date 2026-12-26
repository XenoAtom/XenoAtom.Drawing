// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>
/// Decompresses the rows of an image, or of its passes one after the other, and removes their filters. It goes on where it was when more of the file
/// arrives.
/// </summary>
internal sealed class PngRowReader : IDisposable
{
    // How many bytes of rows are decompressed at a time. They stay in the cache of a core.
    private const int BatchLength = 64 * 1024;

    private readonly PngHeader _header;
    private readonly bool _allowIncomplete;
    private readonly int _bytesPerPixel;
    private readonly PngInflater _inflater;

    // The row above the first one, and then the rows of a batch.
    private readonly byte[] _buffer;

    // The filter and the bytes of a row.
    private int _rowLength;

    // The rows of the batch: how many there are in all, how many have arrived, and how many were given to the caller.
    private int _batchRowCount;
    private int _readRowCount;
    private int _row;

    // The bytes of the batch that have arrived.
    private int _readLength;

    /// <summary>Prepares to read. Call <see cref="Start"/> and <see cref="StartPass"/> before the first row.</summary>
    /// <param name="header">The header of the file.</param>
    /// <param name="allowIncomplete">Whether damaged and missing pixels end the image, instead of an exception.</param>
    public PngRowReader(PngHeader header, bool allowIncomplete)
    {
        _header = header;
        _allowIncomplete = allowIncomplete;
        _bytesPerPixel = Math.Max(1, header.Channels * header.BitDepth / 8);
        _inflater = new(hasChecks: !allowIncomplete);

        // No pass and no frame has longer rows than the image.
        var rowLength = header.GetRowLength(header.Size.Width) + 1;
        _buffer = ArrayPool<byte>.Shared.Rent(rowLength + Math.Max(rowLength, BatchLength));
    }

    /// <summary>Gets the bytes of the row that <see cref="MoveNext"/> has read.</summary>
    public ReadOnlySpan<byte> Current => _buffer.AsSpan(_row * _rowLength + 1, _rowLength - 1);

    /// <summary>Gets the number of rows of the pass that follow after the current one.</summary>
    public int RemainingRowCount { get; private set; }

    /// <summary>Gets whether no more rows come, because the file is damaged or ends too early. This happens only if the options allow it.</summary>
    public bool IsBroken { get; private set; }

    /// <summary>Begins with an image or with a frame.</summary>
    /// <param name="chunk">The position of its first chunk.</param>
    /// <param name="type">The type of its chunks.</param>
    public void Start(int chunk, uint type)
    {
        _inflater.Start(chunk, type);
        IsBroken = false;
    }

    /// <summary>Starts the rows of an image, or of one of its passes.</summary>
    public void StartPass(Size32 size)
    {
        _rowLength = _header.GetRowLength(size.Width) + 1;
        RemainingRowCount = size.Height;
        (_batchRowCount, _readRowCount, _row, _readLength) = (0, 0, 0, 0);
        _buffer.AsSpan(0, _rowLength).Clear();
    }

    /// <summary>Reads the next row of the pass.</summary>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns><c>false</c> if the row has not arrived, or there is none.</returns>
    /// <exception cref="BitmapDecodeException">The row is damaged, or will never arrive.</exception>
    public bool MoveNext(ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        if (_row == _readRowCount && !ReadRows(file, isComplete, cancellationToken))
        {
            return false;
        }

        var row = _buffer.AsSpan((_row + 1) * _rowLength, _rowLength);
        var above = _buffer.AsSpan(_row * _rowLength + 1, _rowLength - 1);
        if (!PngFilters.TryRemove(row[0], row[1..], above, _bytesPerPixel))
        {
            IsBroken = _allowIncomplete ? true : throw PngHeader.Damaged($"A row has the filter {row[0]}, which does not exist.");
            _readRowCount = _row;
            return false;
        }
        _row++;
        RemainingRowCount--;
        return true;
    }

    /// <summary>Checks the end of the compressed bytes, after all rows were read.</summary>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <returns><c>false</c> if the end has not arrived.</returns>
    /// <exception cref="BitmapDecodeException">The end is wrong, or will never arrive.</exception>
    public bool CheckEnd(ReadOnlySpan<byte> file, bool isComplete)
    {
        if (_allowIncomplete || _inflater.TryCheckEnd(file))
        {
            return true;
        }
        return isComplete || _inflater.IsAtEnd ? throw Truncated() : false;
    }

    public void Dispose()
    {
        _inflater.Dispose();
        ArrayPool<byte>.Shared.Return(_buffer);
    }

    // Reads the rest of a batch, or of the next one.
    private bool ReadRows(ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        if (RemainingRowCount == 0 || IsBroken)
        {
            return false;
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (_row == _batchRowCount)
        {
            // The last row of a batch is above the first one of the next.
            _buffer.AsSpan(_row * _rowLength, _rowLength).CopyTo(_buffer);
            (_row, _readLength) = (0, 0);
            _batchRowCount = Math.Min(Math.Max(1, BatchLength / _rowLength), RemainingRowCount);
        }

        try
        {
            _readLength += _inflater.Read(file, _buffer.AsSpan(_rowLength + _readLength, _batchRowCount * _rowLength - _readLength));
        }
        catch (BitmapDecodeException) when (_allowIncomplete)
        {
            IsBroken = true;
        }
        _readRowCount = _readLength / _rowLength;
        if (_readRowCount > _row)
        {
            return true;
        }
        if (!IsBroken && (isComplete || _inflater.IsAtEnd))
        {
            IsBroken = _allowIncomplete ? true : throw Truncated();
        }
        return false;
    }

    private static BitmapDecodeException Truncated() => PngHeader.Damaged("Some of its pixels are missing.");
}
