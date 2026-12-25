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
    private const int BytesPerColumn = 48;

    /// <summary>The largest width whose rows have a length that fits into an <see cref="int"/> with some distance.</summary>
    public const int MaxWidth = 1 << 25;

    private readonly int _width;
    private readonly RowLayout _layout;
    private readonly BitmapFormat _format;
    private readonly UprightBitmapBuilder _builder;

    // Where the decoder writes, if its bytes are not those of the bitmap.
    private readonly byte[]? _source;

    // 16-bit samples that become 8-bit ones first.
    private readonly byte[]? _narrow;

    // Only if the colors are not those of sRGB, or if the bitmap has linear light or the luminance of colors.
    private readonly SampleConverter? _converter;
    private readonly Color[]? _colors;
    private bool _isOpaque = true;

    /// <summary>Allocates the bitmap.</summary>
    /// <param name="storedSize">The size of the image in the file, before it is turned.</param>
    /// <param name="layout">How the decoder writes a row.</param>
    /// <param name="orientation">How to turn the image.</param>
    /// <param name="format">The format of the bitmap.</param>
    /// <param name="profile">What the samples mean. It has to be supported.</param>
    /// <exception cref="BitmapDecodeException">One bitmap cannot have so many pixels.</exception>
    public RowWriter(Size32 storedSize, RowLayout layout, BitmapOrientation orientation, BitmapFormat format, ColorProfile profile)
    {
        _width = storedSize.Width;
        _layout = layout;
        _format = format;
        _builder = new(storedSize, orientation, format);
        if (!profile.IsSrgb || !CanConvertDirectly(layout, format))
        {
            _converter = new(layout, profile);
            _colors = ArrayPool<Color>.Shared.Rent(_width);
        }
        if (_converter is not null || !(layout is RowLayout.Rgba8 or RowLayout.Rgbx8 && format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb || layout == RowLayout.Gray8 && format == BitmapFormat.Gray8Srgb))
        {
            _source = ArrayPool<byte>.Shared.Rent(_width * layout.BytesPerPixel);
        }
        if (_converter is null && layout.Is16Bit && format != BitmapFormat.Rgb10Srgb)
        {
            _narrow = ArrayPool<byte>.Shared.Rent(_width * layout.Channels);
        }
    }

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
        if (_colors is not null)
        {
            ArrayPool<Color>.Shared.Return(_colors);
        }
    }

    /// <inheritdoc />
    public override Span<byte> GetRow() => _source is not null ? _source.AsSpan(0, _width * _layout.BytesPerPixel) : _builder.GetRow();

    /// <inheritdoc />
    public override void EndRow()
    {
        var row = _builder.GetRow();
        if (_converter is not null)
        {
            var colors = _colors.AsSpan(0, _width);
            _converter.Convert(_source.AsSpan(0, _width * _layout.BytesPerPixel), colors);
            ColorKernels.Write(colors, _format, _format.HasAlpha ? BitmapAlpha.Straight : BitmapAlpha.Opaque, row);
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
    }

    /// <summary>Gets the bitmap, after all rows were written. It is opaque if all pixels are, even if the file has an alpha.</summary>
    public Bitmap ToBitmap() => _builder.ToBitmap(_isOpaque || !_format.HasAlpha ? BitmapAlpha.Opaque : BitmapAlpha.Straight);

    // Whether the numbers of sRGB can stay, or only have to be rounded.
    private static bool CanConvertDirectly(RowLayout layout, BitmapFormat format) => format switch
    {
        BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb => true,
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

        if (_narrow is not null)
        {
            var narrow = _narrow.AsSpan(0, _width * _layout.Channels);
            PixelKernels.Narrow16To8(MemoryMarshal.Cast<byte, ushort>(source), narrow);
            source = narrow;
        }

        switch (_layout)
        {
            case RowLayout.Gray8 or RowLayout.Gray16 when _format != BitmapFormat.Gray8Srgb:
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
