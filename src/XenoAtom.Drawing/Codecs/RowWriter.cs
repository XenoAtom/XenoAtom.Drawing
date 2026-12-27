// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs;

/// <summary>The last stage of the decoders: it takes the rows of a file from top to bottom, and converts them to the format of the bitmap.</summary>
/// <remarks>
/// A decoder writes each row where <see cref="GetRow"/> says. If nothing has to be converted, this is the bitmap itself. A conversion happens
/// row by row, while the row is still in the cache.
/// </remarks>
internal sealed class RowWriter : RowSink, IDisposable
{
    // Two rows of the decoder, one before and one after the conversion to 8 bits, and one with four floats for each pixel.
    internal const int BytesPerColumn = 48;

    /// <summary>The largest width whose rows have a length that fits into an <see cref="int"/> with some distance.</summary>
    public const int MaxWidth = 1 << 25;

    private readonly int _width;
    private readonly RowLayout _layout;
    private readonly BitmapFormat _format;
    private readonly BitmapAlpha _alpha;
    private readonly UprightBitmapBuilder _builder;

    // Rows that were written once stay valid when all of them are written again.
    private int _validRowCount;
    private int _firstChangedRow;
    private bool _isRestClear;

    // Where the decoder writes, if its bytes are not those of the bitmap.
    private readonly byte[]? _source;

    // 16-bit samples that become 8-bit ones first.
    private readonly byte[]? _narrow;

    // Only if the colors have other primaries or curves than the bitmap, or if the bitmap has linear light or the luminance of colors.
    private readonly SampleConverter? _converter;
    private PooledBuffer<Color> _colors;
    private bool _isOpaque;

    /// <summary>Allocates the bitmap.</summary>
    /// <param name="storedSize">The size of the image in the file, before it is turned.</param>
    /// <param name="layout">How the decoder writes a row.</param>
    /// <param name="orientation">How to turn the image.</param>
    /// <param name="format">The format of the bitmap.</param>
    /// <param name="profile">What the samples mean. It has to be supported.</param>
    /// <exception cref="BitmapDecodeException">One bitmap cannot have so many pixels.</exception>
    public RowWriter(Size32 storedSize, RowLayout layout, BitmapOrientation orientation, BitmapFormat format, ColorProfile profile)
        : this(storedSize, layout, format, format.HasAlpha ? BitmapAlpha.Straight : BitmapAlpha.Opaque, profile, new(storedSize, orientation, format))
    {
        _isOpaque = true;
    }

    /// <summary>Writes into a bitmap that exists.</summary>
    /// <param name="storedSize">The size of the image in the file, before it is turned.</param>
    /// <param name="layout">How the decoder writes a row.</param>
    /// <param name="orientation">How to turn the image.</param>
    /// <param name="target">The bitmap, which has the size of the turned image. The caller has locked it whenever a row is written.</param>
    /// <param name="profile">What the samples mean. It has to be supported.</param>
    public RowWriter(Size32 storedSize, RowLayout layout, BitmapOrientation orientation, WritableBitmap target, ColorProfile profile)
        : this(storedSize, layout, target.Format, target.Alpha, profile, new(storedSize, orientation, target.Format, target.LockedPixels))
    {
    }

    private RowWriter(Size32 storedSize, RowLayout layout, BitmapFormat format, BitmapAlpha alpha, ColorProfile profile, UprightBitmapBuilder builder)
    {
        _width = storedSize.Width;
        _layout = layout;
        _format = format;
        _alpha = alpha;
        _builder = builder;
        Height = storedSize.Height;
        if (!HasNumbersOf(format, profile, layout) || !CanConvertDirectly(layout, format) || alpha is (BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded) && layout.HasAlpha)
        {
            _converter = new(layout, profile);
            _colors = new(_width);
        }
        if (_converter is not null || !(layout is RowLayout.Rgba8 or RowLayout.Rgbx8 && format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3 || layout == RowLayout.Gray8 && format == BitmapFormat.Gray8Srgb))
        {
            _source = ArrayPool<byte>.Shared.Rent(_width * layout.BytesPerPixel);
        }
        if (_converter is null && layout.Is16Bit && format != BitmapFormat.Rgb10Srgb)
        {
            _narrow = ArrayPool<byte>.Shared.Rent(_width * layout.Channels);
        }
    }

    /// <summary>Gets the array of this write. A snapshot can still have the one of the last write.</summary>
    public void SetTarget(WritableBitmap target) => _builder.SetPixels(target.LockedPixels);

    /// <summary>Gets the number of rows of the image in the file.</summary>
    public int Height { get; }

    /// <summary>Gets the pixels of the upright image that were written until now.</summary>
    public Rect32 ValidArea => _builder.GetArea(0, _validRowCount);

    /// <summary>Gets the number of bytes that an image needs: its bitmap, and the rows that a decoder and the conversion have in work.</summary>
    /// <param name="size">The size of the image that is decoded.</param>
    /// <param name="format">The format of the bitmap.</param>
    public static long GetMemory(Size32 size, BitmapFormat format) => (long)size.Width * size.Height * format.BytesPerPixel + (long)size.Width * BytesPerColumn;

    public void Dispose()
    {
        _builder.Dispose();
        if (_source is not null)
        {
            ArrayPool<byte>.Shared.Return(_source);
        }
        if (_narrow is not null)
        {
            ArrayPool<byte>.Shared.Return(_narrow);
        }
        _colors.Dispose();
    }

    /// <inheritdoc />
    public override Span<byte> GetRow() => _source is not null ? _source.AsSpan(0, _width * _layout.BytesPerPixel) : _builder.GetRow();

    /// <inheritdoc />
    public override void EndRow()
    {
        var row = _builder.GetRow();
        if (_converter is not null)
        {
            var colors = _colors.Span;
            _converter.Convert(_source.AsSpan(0, _width * _layout.BytesPerPixel), colors);
            if (_converter.GivesEncodedColors)
            {
                ColorKernels.WriteEncoded(colors, _format, _alpha, row);
            }
            else
            {
                ColorKernels.Write(colors, _format, _alpha, row);
            }
        }
        else
        {
            if (_source is not null)
            {
                Convert(_source.AsSpan(0, _width * _layout.BytesPerPixel), row);
            }
            if (_format == BitmapFormat.Bgra8Srgb && !_layout.IsGray)
            {
                PixelKernels.SwapRedBlue(row, row);
            }
        }

        // The alpha of the bitmap is the one after rounding to its format.
        if (_isOpaque && _layout.HasAlpha && _format.HasAlpha)
        {
            _isOpaque = _format == BitmapFormat.RgbaF16Linear ? PixelKernels.IsOpaqueF16(row) : PixelKernels.IsOpaque8(row);
        }
        _builder.EndRow();
        _validRowCount = Math.Max(_validRowCount, _builder.RowCount);
    }

    /// <inheritdoc />
    public override void Restart()
    {
        _builder.Restart();
        _firstChangedRow = 0;
    }

    /// <inheritdoc cref="UprightBitmapBuilder.MoveTo" />
    public int MoveTo(int row) => _builder.MoveTo(row);

    /// <inheritdoc cref="UprightBitmapBuilder.Flush" />
    public void Flush() => _builder.Flush();

    /// <summary>Completes the pixels that were written since the last call, and makes those that are missing transparent or black.</summary>
    /// <returns>All pixels that have changed since the last call.</returns>
    public Rect32 EndPart()
    {
        _builder.Flush();
        var area = _builder.GetArea(_firstChangedRow, _builder.RowCount);
        _firstChangedRow = _builder.RowCount;
        if (_validRowCount > 0 && !_isRestClear)
        {
            _isRestClear = true;
            _builder.Clear(_validRowCount, Height, _alpha);
            return _builder.GetArea(0, Height);
        }
        return area;
    }

    /// <summary>
    /// Gets the bitmap, after all rows were written, or the first ones of an incomplete image. It is opaque if all pixels are, even if the file has
    /// an alpha.
    /// </summary>
    public Bitmap ToBitmap(double? peakLuminance = null)
    {
        if (_builder.RowCount < Height)
        {
            _builder.Flush();
            _builder.Clear(_builder.RowCount, Height, _alpha);
            _isOpaque = false;
        }
        return _builder.ToBitmap(_isOpaque || !_format.HasAlpha ? BitmapAlpha.Opaque : BitmapAlpha.Straight, _format == BitmapFormat.RgbaF16Linear ? peakLuminance : null);
    }

    // Whether the numbers of a file mean the same as the ones of a bitmap, except for linear light. Gray is the same in Display P3 as in sRGB.
    private static bool HasNumbersOf(BitmapFormat format, ColorProfile profile, RowLayout layout)
        => format == BitmapFormat.Rgba8DisplayP3 ? profile.IsDisplayP3 || layout.IsGray && profile.IsSrgb : profile.IsSrgb;

    // Whether such numbers can stay, or only have to be rounded.
    private static bool CanConvertDirectly(RowLayout layout, BitmapFormat format) => format switch
    {
        BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3 => true,
        BitmapFormat.Gray8Srgb => layout is RowLayout.Gray8 or RowLayout.Gray16,
        BitmapFormat.Rgb10Srgb => !layout.IsGray,
        _ => false,
    };

    // Red stays before blue here.
    private void Convert(ReadOnlySpan<byte> source, Span<byte> target)
    {
        if (_format == BitmapFormat.Rgb10Srgb)
        {
            switch (_layout)
            {
                case RowLayout.Rgb8:
                    PixelKernels.Rgb8ToRgba8(source, target);
                    PixelKernels.Rgba8ToRgb10(target, target);
                    break;
                case RowLayout.Rgba8 or RowLayout.Rgbx8:
                    PixelKernels.Rgba8ToRgb10(source, target);
                    break;
                default:
                    PixelKernels.Color16ToRgb10(MemoryMarshal.Cast<byte, ushort>(source), _layout.Channels, target);
                    break;
            }
            return;
        }

        if (_format != BitmapFormat.Gray8Srgb)
        {
            ToRgba8(_layout, source, _narrow, target);
        }
        else if (_narrow is not null)
        {
            PixelKernels.Narrow16To8(MemoryMarshal.Cast<byte, ushort>(source), target);
        }
        else
        {
            source.CopyTo(target);
        }
    }

    /// <summary>Makes red, green, blue and alpha with 8 bits of the samples of a decoder.</summary>
    /// <param name="layout">What the samples are.</param>
    /// <param name="source">A row of them.</param>
    /// <param name="narrow">Memory for the same samples with 8 bits, if they have 16.</param>
    /// <param name="target">Where the pixels go.</param>
    public static void ToRgba8(RowLayout layout, ReadOnlySpan<byte> source, Span<byte> narrow, Span<byte> target)
    {
        if (layout.Is16Bit)
        {
            narrow = narrow[..(source.Length / 2)];
            PixelKernels.Narrow16To8(MemoryMarshal.Cast<byte, ushort>(source), narrow);
            source = narrow;
        }

        switch (layout)
        {
            case RowLayout.Gray8 or RowLayout.Gray16:
                PixelKernels.Gray8ToRgba8(source, target);
                break;
            case RowLayout.GrayAlpha8 or RowLayout.GrayAlpha16:
                PixelKernels.GrayAlpha8ToRgba8(source, target);
                break;
            case RowLayout.Rgb8 or RowLayout.Rgb16:
                PixelKernels.Rgb8ToRgba8(source, target);
                break;
            default:
                source.CopyTo(target);
                break;
        }
    }
}
