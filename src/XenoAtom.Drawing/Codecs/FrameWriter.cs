// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;

namespace XenoAtom.Drawing.Codecs;

/// <summary>Takes the rows of a frame, and draws them into the image of an animation.</summary>
/// <param name="animation">The animation.</param>
/// <param name="maxWidth">The width of the image, which no frame exceeds.</param>
/// <param name="layout">How the rows are written.</param>
internal sealed class FrameWriter(Animation animation, int maxWidth, RowLayout layout) : RowSink, IDisposable
{
    // A row as it is written, the same one with 8 bits, and its pixels before they are mixed
    private readonly byte[] _source = ArrayPool<byte>.Shared.Rent(maxWidth * layout.BytesPerPixel);
    private readonly byte[]? _narrow = layout.Is16Bit ? ArrayPool<byte>.Shared.Rent(maxWidth * layout.Channels) : null;
    private readonly byte[] _pixels = ArrayPool<byte>.Shared.Rent(maxWidth * Animation.BytesPerPixel);

    private bool _isMixed;
    private int _firstChangedRow;
    private int _y;

    // Rows that were written once stay when all of them are written again.
    private int _validRowCount;

    /// <summary>Gets where the frame is.</summary>
    public Rect32 Area { get; private set; }

    /// <summary>Begins with a frame.</summary>
    /// <param name="area">Where it is. This is inside of the image.</param>
    /// <param name="isMixed">Whether what is below can be seen through it. Otherwise, it replaces the area.</param>
    public void Start(Rect32 area, bool isMixed)
    {
        Area = area;
        _isMixed = isMixed;
        (_firstChangedRow, _y, _validRowCount) = (0, 0, 0);
    }

    /// <summary>Gets the row of the image that follows after those that were written.</summary>
    public int ValidEnd => _validRowCount > 0 ? Area.Top + _validRowCount : 0;

    public override Span<byte> GetRow() => _source.AsSpan(0, Area.Width * layout.BytesPerPixel);

    public override void EndRow()
    {
        var target = animation.GetRow(Area.Top + _y, Area.Left, Area.Right);
        if (!_isMixed)
        {
            RowWriter.ToRgba8(layout, GetRow(), _narrow, target);
        }
        else if (layout == RowLayout.Rgba8)
        {
            BlendKernels.DrawOver(GetRow(), target);
        }
        else
        {
            var pixels = _pixels.AsSpan(0, target.Length);
            RowWriter.ToRgba8(layout, GetRow(), _narrow, pixels);
            BlendKernels.DrawOver(pixels, target);
        }
        _y++;
        _validRowCount = Math.Max(_validRowCount, _y);
    }

    public override void Restart()
    {
        _y = 0;
        _firstChangedRow = 0;
    }

    /// <summary>Tells the animation which rows were written since the last call.</summary>
    public void EndPart()
    {
        if (_firstChangedRow < _y)
        {
            animation.AddChange(new(Area.Left, Area.Top + _firstChangedRow, Area.Right, Area.Top + _y));
            _firstChangedRow = _y;
        }
    }

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_source);
        ArrayPool<byte>.Shared.Return(_pixels);
        if (_narrow is not null)
        {
            ArrayPool<byte>.Shared.Return(_narrow);
        }
    }
}
