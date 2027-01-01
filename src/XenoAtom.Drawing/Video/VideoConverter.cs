// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Converts the frames of a video from YUV to the pixels of a bitmap, without a GPU.</summary>
/// <remarks>
/// <para>
/// The color differences between two samples are interpolated, and each pixel is converted with the formulas of ITU-T H.273. A color that the bitmap does not have
/// is clipped. An alpha goes into bitmaps that have one.
/// </para>
/// <para>
/// The bitmap can have any format. <see cref="VideoFormat.BitmapFormat"/> names the smallest one that keeps the colors: 8 bits of sRGB for usual video, 8 bits of
/// Display P3 for video with 8 bits in its primaries, and half floats for all others.
/// </para>
/// <para>Keep the converter for all frames: it then allocates nothing for them. One thread at a time can use it.</para>
/// </remarks>
/// <example>
/// <code>
/// var converter = new VideoConverter(new Size32(1920, 1080), new VideoFormat());
/// var frame = new WritableBitmap(converter.Size, converter.Format.BitmapFormat, BitmapAlpha.Opaque);
/// recorder.DrawImage(frame, new RectF64(0, 0, 640, 360));
/// converter.Convert(new VideoPlanes(planeY, 1920, planeUV, 1920), frame);
/// </code>
/// </example>
public sealed class VideoConverter
{
    // The kernels read and write a few numbers more than a row has.
    private const int Padding = 2 * VideoKernels.BlockWidth;

    private readonly VideoLayout _layout;
    private readonly VideoCoefficients _coefficients;

    // A row of the brightness and of both color differences, with a number for each pixel
    private readonly ushort[] _y;
    private readonly ushort[] _u;
    private readonly ushort[] _v;
    private ushort[] _alpha = [];

    // The samples of two rows of color differences, and which ones they are. One more sample at both ends repeats the last one.
    private readonly ushort[][] _rowsU;
    private readonly ushort[][] _rowsV;
    private readonly int[] _rowNumbers = [-1, -1];

    // Between two rows
    private readonly ushort[] _mixedU;
    private readonly ushort[] _mixedV;

    // If the numbers of the video cannot go into the bitmap at once
    private byte[] _pixels = [];
    private Color[] _colors = [];
    private readonly SampleConverter? _converter;
    private SampleConverter? _srgbConverter;

    // The numbers of sRGB with 8 bits for all numbers with 16 bits, if the video only has another curve than sRGB
    private byte[] _curveTable = [];

    /// <summary>Creates a converter for the frames of a video whose planes have only visible pixels.</summary>
    /// <param name="size">The width and the height of a frame, at least one pixel.</param>
    /// <param name="format">What the numbers in the planes mean.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive or larger than a bitmap can be, or a value of the format does not exist.</exception>
    /// <exception cref="ArgumentException">The profile of the format cannot be converted, or it is not one for red, green and blue.</exception>
    public VideoConverter(Size32 size, in VideoFormat format) : this(VideoLayout.CheckSize(size, nameof(size)), new Rect32(Point32.Zero, size), format)
    {
    }

    /// <summary>
    /// Creates a converter for a video whose planes are larger than its picture. A decoder often gives planes of 1920 × 1088 pixels for a picture of 1920 × 1080.
    /// </summary>
    /// <param name="planeSize">The size of the brightness, at least one pixel.</param>
    /// <param name="visibleArea">The part of it that is the picture. What is outside never has an effect on the pixels inside.</param>
    /// <param name="format">What the numbers in the planes mean.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not positive or larger than a bitmap can be, the area is empty or not inside of it, or a value of the format does not exist.
    /// </exception>
    /// <exception cref="ArgumentException">The profile of the format cannot be converted, or it is not one for red, green and blue.</exception>
    public VideoConverter(Size32 planeSize, Rect32 visibleArea, in VideoFormat format)
    {
        _layout = new(planeSize, visibleArea, format);
        _coefficients = VideoCoefficients.Create(format);
        _y = CreateRow();
        _rowsU = [CreateChromaRow(), CreateChromaRow()];
        _rowsV = [CreateChromaRow(), CreateChromaRow()];
        (_mixedU, _mixedV) = _layout.HasHalfHeight ? (CreateChromaRow(), CreateChromaRow()) : ([], []);
        (_u, _v) = _layout.HasHalfWidth ? (CreateRow(), CreateRow()) : ([], []);
        _converter = format.Profile.IsSrgb ? null : new(RowLayout.Rgba16, format.Profile);

        ushort[] CreateChromaRow() => new ushort[_layout.ChromaArea.Width + Padding];
    }

    /// <summary>Gets the size of the picture, and of the bitmaps that it goes into.</summary>
    public Size32 Size => VisibleArea.Size;

    /// <summary>Gets the size of the brightness, and of an alpha.</summary>
    public Size32 PlaneSize => _layout.PlaneSize;

    /// <summary>Gets the part of the planes that is the picture.</summary>
    public Rect32 VisibleArea => _layout.VisibleArea;

    /// <summary>Gets what the numbers in the planes mean.</summary>
    public VideoFormat Format => _layout.Format;

    private ushort[] CreateRow() => new ushort[VisibleArea.Width + Padding];

    /// <summary>Converts a frame into a bitmap.</summary>
    /// <param name="planes">The frame.</param>
    /// <param name="target">The bitmap. It has the size of the picture, and any format. All of its pixels change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException">The bitmap has another size, or a plane has too few bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A stride is shorter than a row.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public void Convert(in VideoPlanes planes, WritableBitmap target)
    {
        ArgumentNullException.ThrowIfNull(target);
        Check(planes, target.Size);
        using var writer = target.LockWrite();
        ConvertRows(planes, writer.Target);
    }

    /// <summary>Converts a frame into pixels that belong to somebody else.</summary>
    /// <param name="planes">The frame.</param>
    /// <param name="target">The pixels. They have the size of the picture, and any format.</param>
    /// <exception cref="ArgumentException">The target has another size, or a plane has too few bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A stride is shorter than a row.</exception>
    public void Convert(in VideoPlanes planes, BitmapSpan target)
    {
        Check(planes, target.Size);
        ConvertRows(planes, target);
    }

    private void Check(in VideoPlanes planes, Size32 target)
    {
        if (target != Size)
        {
            throw new ArgumentException($"The picture has {Size.Width} × {Size.Height} pixels, but the target {target.Width} × {target.Height}.", nameof(target));
        }
        _layout.Check(planes);
    }

    private void ConvertRows(in VideoPlanes planes, BitmapSpan target)
    {
        // Usual video needs one step. The colors of others, and of bitmaps with other numbers, are converted afterwards. Until then they have 16 bits: they are only
        // rounded once to the numbers of the bitmap, and the steps of 8 bits would be visible after a curve such as PQ.
        var hasAlpha = !planes.Alpha.IsEmpty && target.Alpha != BitmapAlpha.Opaque;
        var isSrgb8 = target.Format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb;
        var isMultiplied = hasAlpha && target.Alpha != BitmapAlpha.Straight;
        var isDivided = hasAlpha && Format.IsAlphaPremultiplied; // The curve is for the colors without the alpha
        var isDirect = !isMultiplied && !isDivided && (_converter is null && isSrgb8 || Format.Profile.IsDisplayP3 && target.Format == BitmapFormat.Rgba8DisplayP3);
        var isPacked = _converter is null && target.Format == BitmapFormat.Rgb10Srgb;
        var hasTable = !isMultiplied && _converter is not null && Format.Profile.HasOnlyOneCurve && isSrgb8;
        if (hasTable && _curveTable.Length == 0)
        {
            _curveTable = CreateCurveTable(_converter!);
        }
        var converter = isDirect || isPacked || hasTable ? null : _converter ?? (_srgbConverter ??= new(RowLayout.Rgba16, ColorProfile.Srgb));
        if (!isDirect && _pixels.Length == 0)
        {
            _pixels = new byte[Size.Width * 8];
        }
        if (converter is not null && _colors.Length == 0)
        {
            _colors = new Color[Size.Width];
        }
        if (hasAlpha && _alpha.Length == 0)
        {
            _alpha = CreateRow();
        }
        var alpha = hasAlpha ? _alpha : [];

        // Blue comes first if the two color differences exchange their places.
        var isBlueFirst = (isDirect || hasTable) && target.Format == BitmapFormat.Bgra8Srgb;
        var coefficients = isBlueFirst ? _coefficients.SwapRedBlue() : _coefficients;
        _rowNumbers.AsSpan().Fill(-1);
        for (var y = 0; y < Size.Height; y++)
        {
            VideoKernels.Load(GetSamples(planes.Y, planes.StrideY, VisibleArea, VisibleArea.Top + y, Format.BytesPerSample), Format, _y);
            if (hasAlpha)
            {
                VideoKernels.Load(GetSamples(planes.Alpha, planes.StrideAlpha, VisibleArea, VisibleArea.Top + y, Format.BytesPerSample), Format, _alpha);
            }
            GetChroma(planes, VisibleArea.Top + y, out var u, out var v);
            if (isBlueFirst)
            {
                var first = u;
                u = v;
                v = first;
            }

            var row = target.Pixels.Slice(checked((int)((long)y * target.Stride)), Size.Width * target.Format.BytesPerPixel);
            if (isDirect)
            {
                VideoKernels.ToRgba8(_y, u, v, alpha, Format.BitDepth, coefficients, row);
                continue;
            }
            VideoKernels.ToRgba16(_y, u, v, alpha, coefficients, _pixels);
            if (isDivided)
            {
                VideoKernels.DivideByAlpha(MemoryMarshal.Cast<byte, ushort>(_pixels.AsSpan()));
            }
            if (hasTable)
            {
                VideoKernels.Color16ToRgba8(MemoryMarshal.Cast<byte, ushort>(_pixels.AsSpan()), _curveTable, row);
                continue;
            }
            if (converter is null)
            {
                PixelKernels.Color16ToRgb10(MemoryMarshal.Cast<byte, ushort>(_pixels.AsSpan()), 4, row);
                continue;
            }
            converter.Convert(_pixels, _colors);
            if (converter.GivesEncodedColors)
            {
                ColorKernels.WriteEncoded(_colors, target.Format, target.Alpha, row);
            }
            else
            {
                ColorKernels.Write(_colors, target.Format, target.Alpha, row);
            }
        }
    }

    // Does what the converter does for each number, so a video looks the same with the table and without.
    private static byte[] CreateCurveTable(SampleConverter converter)
    {
        const int Count = 256;
        Span<ushort> numbers = stackalloc ushort[Count * 4];
        Span<Color> colors = stackalloc Color[Count];
        Span<byte> pixels = stackalloc byte[Count * 4];
        var table = new byte[ushort.MaxValue + 1];
        for (var start = 0; start < table.Length; start += Count)
        {
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = (ushort)(start + i / 4);
            }
            converter.Convert(MemoryMarshal.AsBytes(numbers), colors);
            ColorKernels.Write(colors, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels);
            for (var i = 0; i < Count; i++)
            {
                table[start + i] = pixels[i * 4];
            }
        }
        return table;
    }

    // Gets the bytes of a row that belong to an area.
    private static ReadOnlySpan<byte> GetSamples(ReadOnlySpan<byte> plane, int stride, Rect32 area, int y, int bytesPerSample)
        => plane.Slice(checked((int)((long)y * stride + area.Left * bytesPerSample)), area.Width * bytesPerSample);

    // Gets the color differences for each visible pixel of a row.
    private void GetChroma(in VideoPlanes planes, int y, out ReadOnlySpan<ushort> u, out ReadOnlySpan<ushort> v)
    {
        if (Format.Subsampling == ChromaSubsampling.Chroma444)
        {
            var only = LoadChroma(planes, y);
            u = _rowsU[only];
            v = _rowsV[only];
            return;
        }

        var (rowU, rowV) = (_mixedU, _mixedV);
        if (Format.Subsampling == ChromaSubsampling.Chroma420)
        {
            // The nearest row of samples and the one on the other side of the pixels, which has a quarter or a half of the weight, or none.
            var isOdd = (y & 1) != 0;
            var near = y / 2;
            var far = Math.Clamp(isOdd ? near + 1 : near - 1, _layout.ChromaArea.Top, _layout.ChromaArea.Bottom - 1);
            var farWeight = _layout.GetFarWeights(isOdd).Y;
            var (first, second) = (LoadChroma(planes, near), LoadChroma(planes, farWeight == 0 ? near : far));
            VideoKernels.Mix(_rowsU[first], _rowsU[second], farWeight, _mixedU);
            VideoKernels.Mix(_rowsV[first], _rowsV[second], farWeight, _mixedV);
        }
        else
        {
            var row = LoadChroma(planes, y);
            (rowU, rowV) = (_rowsU[row], _rowsV[row]);
        }

        // The even pixel is at the sample, or a quarter to its left. The odd one is in the middle to the next sample, or a quarter to the right.
        var (evenWeight, oddWeight) = (4 - _layout.GetFarWeights(isOdd: false).X, 4 - _layout.GetFarWeights(isOdd: true).X);
        VideoKernels.Enlarge(rowU, evenWeight, oddWeight, _layout.ChromaArea.Width, _u);
        VideoKernels.Enlarge(rowV, evenWeight, oddWeight, _layout.ChromaArea.Width, _v);

        // The first sample can also belong to a pixel that is not visible.
        u = _u.AsSpan(VisibleArea.Left & 1);
        v = _v.AsSpan(VisibleArea.Left & 1);
    }

    // Loads a row of samples, unless it is there, and returns its place. Two rows that follow each other have different places.
    private int LoadChroma(in VideoPlanes planes, int row)
    {
        var index = row & 1;
        if (_rowNumbers[index] == row)
        {
            return index;
        }
        _rowNumbers[index] = row;
        var width = _layout.ChromaArea.Width;
        var (rowU, rowV) = (_rowsU[index], _rowsV[index]);

        // With a number for each pixel, a row begins at its first one.
        var start = Format.Subsampling == ChromaSubsampling.Chroma444 ? 0 : 1;
        var u = GetSamples(planes.U, planes.StrideU, _layout.ChromaArea, row, planes.HasPairs ? Format.BytesPerSample * 2 : Format.BytesPerSample);
        if (planes.HasPairs)
        {
            VideoKernels.LoadPairs(u, Format, rowU.AsSpan(start), rowV.AsSpan(start));
        }
        else
        {
            VideoKernels.Load(u, Format, rowU.AsSpan(start));
            VideoKernels.Load(GetSamples(planes.V, planes.StrideV, _layout.ChromaArea, row, Format.BytesPerSample), Format, rowV.AsSpan(start));
        }
        if (start == 1)
        {
            (rowU[0], rowV[0]) = (rowU[1], rowV[1]);
            (rowU[width + 1], rowV[width + 1]) = (rowU[width], rowV[width]);
        }
        return index;
    }
}
