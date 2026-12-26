// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs;

/// <summary>Converts the samples of a file to colors in linear light with the primaries of sRGB.</summary>
internal sealed class SampleConverter
{
    private readonly RowLayout _layout;
    private readonly ToneCurve[] _curves;
    private readonly ColorSpaceMatrix _matrix;

    /// <summary>Prepares the conversion.</summary>
    /// <param name="layout">How the samples are stored.</param>
    /// <param name="profile">What they mean. It has to be supported.</param>
    public SampleConverter(RowLayout layout, ColorProfile profile)
    {
        _layout = layout;

        // Gray stays gray, also with a profile for colors.
        _curves = layout.IsGray ? [profile.GetCurve(1)] : [profile.GetCurve(0), profile.GetCurve(1), profile.GetCurve(2)];
        _matrix = profile.ToSrgb ?? new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));
    }

    /// <summary>Converts a row.</summary>
    public void Convert(ReadOnlySpan<byte> source, Span<Color> colors)
    {
        var result = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        ReadOnlySpan<float> alpha = !_layout.HasAlpha ? default : _layout.Is16Bit ? ToneCurve.Linear.Table16 : ToneCurve.Linear.Table8;
        if (_layout.Is16Bit)
        {
            var samples = MemoryMarshal.Cast<byte, ushort>(source);
            if (_layout.IsGray)
            {
                ConvertGray(samples, _curves[0].Table16, alpha, result);
            }
            else
            {
                ConvertColors(samples, _curves[0].Table16, _curves[1].Table16, _curves[2].Table16, alpha, result);
            }
        }
        else if (_layout.IsGray)
        {
            ConvertGray(source, _curves[0].Table8, alpha, result);
        }
        else
        {
            ConvertColors(source, _curves[0].Table8, _curves[1].Table8, _curves[2].Table8, alpha, result);
        }
    }

    private void ConvertGray<T>(ReadOnlySpan<T> samples, ReadOnlySpan<float> table, ReadOnlySpan<float> alpha, Span<Vector128<float>> colors) where T : unmanaged, IBinaryInteger<T>
    {
        var channels = _layout.Channels;
        for (var i = 0; i < colors.Length; i++)
        {
            var pixel = samples.Slice(i * channels, channels);
            colors[i] = Vector128.Create(table[int.CreateTruncating(pixel[0])]).WithElement(3, alpha.IsEmpty ? 1 : alpha[int.CreateTruncating(pixel[1])]);
        }
    }

    private void ConvertColors<T>(ReadOnlySpan<T> samples, ReadOnlySpan<float> red, ReadOnlySpan<float> green, ReadOnlySpan<float> blue, ReadOnlySpan<float> alpha, Span<Vector128<float>> colors)
        where T : unmanaged, IBinaryInteger<T>
    {
        var channels = _layout.Channels;
        var (column0, column1, column2) = (ToVector(_matrix.Column0), ToVector(_matrix.Column1), ToVector(_matrix.Column2));
        for (var i = 0; i < colors.Length; i++)
        {
            var pixel = samples.Slice(i * channels, channels);
            var color = column0 * red[int.CreateTruncating(pixel[0])] + column1 * green[int.CreateTruncating(pixel[1])] + column2 * blue[int.CreateTruncating(pixel[2])];
            colors[i] = color.WithElement(3, alpha.IsEmpty ? 1 : alpha[int.CreateTruncating(pixel[3])]);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<float> ToVector(ColorVector column) => Vector128.Create((float)column.X, (float)column.Y, (float)column.Z, 0);
    }
}
