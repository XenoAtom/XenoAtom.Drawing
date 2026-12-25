// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>The samples of one component for one row of units, and how they get to the size of the image.</summary>
/// <remarks>
/// There is one row more before and after these rows, and at least one sample more at each end of a row. At the borders of the image, they are
/// copies of the nearest samples. Inside, the row before is the last one of the units above. The row after exists only at the bottom.
/// </remarks>
internal sealed class JpegPlane : IDisposable
{
    private const int Margin = 16;

    private readonly byte[] _samples;
    private readonly byte[]? _wideRow;
    private readonly Size32 _size;
    private readonly int _horizontal;
    private readonly int _vertical;
    private readonly bool _isSmooth;

    /// <summary>Allocates the samples.</summary>
    /// <param name="component">The component.</param>
    /// <param name="imageSize">The size of the image in the file.</param>
    /// <param name="maxHorizontal">The largest number of blocks side by side in a unit.</param>
    /// <param name="maxVertical">The largest number of blocks one above the other in a unit.</param>
    /// <param name="scale">The size of a block in the result, where 8 is the whole size.</param>
    public JpegPlane(JpegComponent component, Size32 imageSize, int maxHorizontal, int maxVertical, int scale)
    {
        // A component with fewer samples needs less reduction, or none.
        BlockSize = scale;
        while (BlockSize < 8 && maxHorizontal * scale % (component.Horizontal * BlockSize * 2) == 0 && maxVertical * scale % (component.Vertical * BlockSize * 2) == 0)
        {
            BlockSize *= 2;
        }

        _size = new(JpegComponent.DivideUp((long)imageSize.Width * component.Horizontal * BlockSize, maxHorizontal * 8),
            JpegComponent.DivideUp((long)imageSize.Height * component.Vertical * BlockSize, maxVertical * 8));
        _horizontal = maxHorizontal * scale / (component.Horizontal * BlockSize);
        _vertical = maxVertical * scale / (component.Vertical * BlockSize);

        // These are the cases in which libjpeg does not only repeat samples.
        _isSmooth = scale > 1 && (_horizontal, _vertical) switch
        {
            (2, 1) or (2, 2) => _size.Width > 2,
            (1, 2) => true,
            _ => false,
        };

        RowCount = component.Vertical * BlockSize;
        Stride = component.AllBlocks.Width * BlockSize + 2 * Margin;
        _samples = ArrayPool<byte>.Shared.Rent(Stride * (RowCount + 2));
        if (_horizontal > 1 || (_isSmooth && _vertical > 1))
        {
            _wideRow = ArrayPool<byte>.Shared.Rent(_size.Width * _horizontal);
        }
    }

    /// <summary>Gets the width and the height of a decoded block.</summary>
    public int BlockSize { get; }

    /// <summary>Gets the number of rows of samples in a row of units.</summary>
    public int RowCount { get; }

    /// <summary>Gets the distance from a row to the next one.</summary>
    public int Stride { get; }

    /// <summary>Gets whether the last row of the image that comes from a row of units needs the units below it.</summary>
    public bool NeedsNextRow => _isSmooth && _vertical > 1;

    /// <summary>Gets the samples of a row of units, for writing.</summary>
    public Span<byte> Samples => _samples.AsSpan(Stride + Margin, Stride * RowCount - Margin);

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_samples);
        if (_wideRow is not null)
        {
            ArrayPool<byte>.Shared.Return(_wideRow);
        }
    }

    /// <summary>Completes the borders after the samples of a row of units were written.</summary>
    /// <param name="unitRow">The index of the row of units.</param>
    public void BeginRows(int unitRow)
    {
        if (!_isSmooth)
        {
            return;
        }

        var count = Math.Min(RowCount, _size.Height - unitRow * RowCount);
        for (var y = 0; y < count; y++)
        {
            var row = GetRow(y);
            row[0] = row[1];
            row[^1] = row[^2];
        }
        if (unitRow == 0)
        {
            GetRow(0).CopyTo(GetRow(-1));
        }
        if (count == _size.Height - unitRow * RowCount)
        {
            GetRow(count - 1).CopyTo(GetRow(count));
        }
    }

    /// <summary>Keeps the last row for the next units.</summary>
    public void EndRows() => GetRow(RowCount - 1).CopyTo(GetRow(-1));

    /// <summary>Gets a row with the width of the image or a little more.</summary>
    /// <param name="y">The row of the image, relative to the first one of the current units. It can be -1.</param>
    public ReadOnlySpan<byte> GetImageRow(int y)
    {
        // Rounds down, also below 0.
        var isUpper = true;
        if (_vertical > 1)
        {
            var rest = (y + _vertical) % _vertical;
            isUpper = rest == 0;
            y = (y - rest) / _vertical;
        }

        var row = GetRow(y);
        if (_wideRow is null)
        {
            return row[1..^1];
        }
        if (!_isSmooth)
        {
            JpegKernels.Repeat(row, _horizontal, _wideRow);
        }
        else if (_vertical == 1)
        {
            JpegKernels.DoubleWidth(row, _wideRow);
        }
        else
        {
            var far = GetRow(isUpper ? y - 1 : y + 1);
            if (_horizontal == 1)
            {
                JpegKernels.DoubleHeight(row, far, isUpper, _wideRow);
            }
            else
            {
                JpegKernels.DoubleBoth(row, far, _wideRow);
            }
        }
        return _wideRow.AsSpan(0, _size.Width * _horizontal);
    }

    // With one sample more at each end.
    private Span<byte> GetRow(int y) => _samples.AsSpan((y + 1) * Stride + Margin - 1, _size.Width + 2);
}
