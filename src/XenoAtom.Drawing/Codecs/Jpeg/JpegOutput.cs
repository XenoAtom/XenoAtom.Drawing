// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Makes rows of pixels of the samples of all components, one row of units after the other.</summary>
internal sealed class JpegOutput : IDisposable
{
    private readonly JpegColors _colors;
    private readonly RowLayout _layout;
    private readonly Size32 _size;
    private readonly int _unitHeight;
    private readonly bool _needsNextRow;
    private int _unitRow;

    /// <summary>Allocates the samples.</summary>
    /// <param name="reader">The file, after the frame was read.</param>
    /// <param name="size">The size of the result.</param>
    /// <param name="scale">The size of a block in the result, where 8 is the whole size.</param>
    /// <param name="layout">How to write the rows, as <see cref="GetLayout"/> says.</param>
    public JpegOutput(JpegReader reader, Size32 size, int scale, RowLayout layout)
    {
        _colors = reader.Colors;
        _layout = layout;
        _size = size;
        _unitHeight = reader.MaxVertical * scale;
        Planes = Array.ConvertAll(reader.Components, component => new JpegPlane(component, reader.Size, reader.MaxHorizontal, reader.MaxVertical, scale));
        _needsNextRow = Array.Exists(Planes, static plane => plane.NeedsNextRow);
        var first = reader.Components[0];
        UnitsPerRow = first.AllBlocks.Width / first.Horizontal;
        UnitRowCount = first.AllBlocks.Height / first.Vertical;
    }

    /// <summary>Gets the samples of each component. Fill them, then call <see cref="EndUnitRow"/>.</summary>
    public JpegPlane[] Planes { get; }

    /// <summary>Gets the number of units side by side.</summary>
    public int UnitsPerRow { get; }

    /// <summary>Gets the number of rows of units.</summary>
    public int UnitRowCount { get; }

    /// <summary>Gets how the rows are written. Inks stay inks only for a profile that knows them. Without one, they become red, green and blue.</summary>
    public static RowLayout GetLayout(JpegReader reader, ColorProfile profile) => reader.Colors.Model switch
    {
        ColorModel.Gray => RowLayout.Gray8,
        ColorModel.Cmyk when profile.Model == ColorModel.Cmyk => RowLayout.Cmyk8,
        _ => RowLayout.Rgbx8,
    };

    public void Dispose()
    {
        foreach (var plane in Planes)
        {
            plane.Dispose();
        }
    }

    /// <summary>Begins at the first row of units again.</summary>
    public void Restart() => _unitRow = 0;

    /// <summary>Writes the rows of pixels that are complete.</summary>
    /// <param name="sink">Where the rows go. It takes the layout of <see cref="GetLayout"/>.</param>
    public void EndUnitRow(RowSink sink)
    {
        foreach (var plane in Planes)
        {
            plane.BeginRows(_unitRow);
        }

        // The last row waits for the units below it, if it is mixed with their samples.
        var delay = _needsNextRow ? 1 : 0;
        var start = _unitRow == 0 ? 0 : -delay;
        var end = _unitRow == UnitRowCount - 1 ? _size.Height - _unitRow * _unitHeight : _unitHeight - delay;
        for (var y = start; y < end; y++)
        {
            WriteRow(y, sink.GetRow());
            sink.EndRow();
        }

        if (_needsNextRow)
        {
            foreach (var plane in Planes)
            {
                plane.EndRows();
            }
        }
        _unitRow++;
    }

    private void WriteRow(int y, Span<byte> row)
    {
        var width = _size.Width;
        var first = Planes[0].GetImageRow(y)[..width];
        if (_colors == JpegColors.Gray)
        {
            first.CopyTo(row);
            return;
        }

        var second = Planes[1].GetImageRow(y);
        var third = Planes[2].GetImageRow(y);
        if (_colors is JpegColors.YCbCr or JpegColors.Ycck)
        {
            JpegKernels.YCbCrToRgbx(first, second, third, row);
        }
        else
        {
            JpegKernels.RgbToRgbx(first, second, third, row);
        }
        if (_colors is JpegColors.Cmyk or JpegColors.Ycck)
        {
            var black = Planes[3].GetImageRow(y)[..width];
            var areInksInverted = _colors == JpegColors.Ycck;
            if (_layout == RowLayout.Cmyk8)
            {
                JpegKernels.AddBlack(black, areInksInverted, row);
            }
            else
            {
                JpegKernels.MultiplyByBlack(black, areInksInverted, row);
            }
        }
    }
}
