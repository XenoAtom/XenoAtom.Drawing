// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>What changes the colors of a finished layer.</summary>
/// <param name="Matrix">The matrix, or null.</param>
/// <param name="Color">What the target gets where the layer is opaque, multiplied by its alpha, or null for the colors of the layer.</param>
internal readonly record struct CellFilter(ColorMatrix? Matrix, Vector4? Color)
{
    /// <summary>Whether the alpha is multiplied by the brightness, after the matrix and before the one color.</summary>
    public bool IsLuminanceMask { get; init; }

    private readonly byte _conversion; // Beside the other small value, so that it needs no room

    /// <summary>For a <see cref="Backdrop"/> with a blur, the index in <see cref="CellFrame.Blurs"/> and 1. It is read before the colors change.</summary>
    public int Blur { get; init; }

    /// <summary>The steps from the numbers of the layer to the ones around it, after the brightness: a part of <see cref="GpuFilterColors.Conversion"/>.</summary>
    public GpuFilterColors Conversion
    {
        get => (GpuFilterColors)_conversion;
        init => _conversion = (byte)value;
    }

    /// <summary>Gets whether it changes colors.</summary>
    public bool HasColors => Matrix is not null || IsLuminanceMask || Color is not null || Conversion != GpuFilterColors.None;
}

/// <summary>Mixes finished layers with what is below them, four pixels at once.</summary>
/// <remarks>
/// The formulas are the ones of the shaders, also for light that is brighter than white. All colors are multiplied by their alpha, and have the
/// layout of a cell of <see cref="TileBlendKernels"/>. For <see cref="BlendMode.SourceOver"/>, its kernels are faster.
/// </remarks>
internal static class LayerKernels
{
    private const int TileSize = TileBuilder.TileSize;
    private const int ColumnLength = 4 * TileSize;

    // The smallest number that is not denormal. A color with less alpha is nothing.
    private const float MinAlpha = 1.17549435e-38f;

    // The largest number of a layer, and of a factor of a matrix, as with the GPU.
    internal const float MaxLight = 65504;
    private const float MaxFactor = 1e20f;

    // Nothing is divided by less.
    private const float MinDivisor = 1e-6f;

    /// <summary>Mixes a layer with what is below it.</summary>
    /// <param name="mode">How to mix them. It is not <see cref="BlendMode.SourceOver"/>.</param>
    /// <param name="cell">What is below it, which gets the result.</param>
    /// <param name="coverage">How much of the change each pixel gets, column by column. If it is empty, all of it.</param>
    /// <param name="layer">The colors of the layer.</param>
    /// <param name="box">The pixels that change. The coverage of up to three rows above and below them must be 0.</param>
    /// <param name="isClipped">Whether no number can be more than 1. Otherwise, only an alpha cannot.</param>
    public static void Blend(BlendMode mode, Span<float> cell, ReadOnlySpan<float> coverage, ReadOnlySpan<float> layer, TileBox box, bool isClipped)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell[..TileBlendKernels.CellLength]);
        ref var colors = ref MemoryMarshal.GetReference(layer[..TileBlendKernels.CellLength]);
        ref var shares = ref MemoryMarshal.GetReference(coverage);
        var hasCoverage = !coverage.IsEmpty;
        var reachesOut = mode.ReachesOut();
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                var source = PixelColors.Load(ref colors, i);
                if (!reachesOut && ((source.Red | source.Green | source.Blue | source.Alpha).AsInt32() == Vector128<int>.Zero))
                {
                    continue;
                }
                var below = PixelColors.Load(ref pixels, i);
                var share = hasCoverage ? Vector128.LoadUnsafe(ref shares, (nuint)(column * TileSize + row)) : Vector128<float>.One;
                PixelColors result;
                if (mode == BlendMode.Plus)
                {
                    // The sum is limited, and not each part of it.
                    result = Limit(below + source * share, isClipped);
                }
                else
                {
                    result = Blend(mode, source, below);
                    if (hasCoverage)
                    {
                        result = PixelColors.Mix(below, result, share);
                    }
                }
                result.Store(ref pixels, i);
            }
        }
    }

    /// <summary>Mixes one color with another one below it.</summary>
    public static Vector4 Blend(BlendMode mode, Vector4 source, Vector4 below, bool isClipped)
    {
        PixelColors four = new(source), fourBelow = new(below);
        var result = mode == BlendMode.Plus ? Limit(fourBelow + four, isClipped) : Blend(mode, four, fourBelow);
        return new(result.Red.ToScalar(), result.Green.ToScalar(), result.Blue.ToScalar(), result.Alpha.ToScalar());
    }

    /// <summary>Mixes a row of colors with the ones below it, for a step of a filter. What a mode calculates is cut to what a color can be.</summary>
    /// <param name="mode">The mode: <see cref="BlendMode.DestinationOver"/> or one after it.</param>
    /// <param name="below">What is below, and then the result. The number of pixels is a multiple of four.</param>
    /// <param name="source">What is mixed with it: as many pixels.</param>
    public static void Blend(BlendMode mode, Span<Vector4> below, ReadOnlySpan<Vector4> source)
        => Blend(mode, below, source, below);

    /// <summary>Mixes a row of colors with the ones below it into <paramref name="destination"/>, for a step of a filter. What a mode calculates is cut to what a color can be.</summary>
    /// <param name="mode">The mode: <see cref="BlendMode.DestinationOver"/> or one after it.</param>
    /// <param name="below">What is below. The number of pixels is a multiple of four.</param>
    /// <param name="source">What is mixed with it: as many pixels.</param>
    /// <param name="destination">Receives the result: as many pixels. May alias <paramref name="below"/>.</param>
    public static void Blend(BlendMode mode, ReadOnlySpan<Vector4> below, ReadOnlySpan<Vector4> source, Span<Vector4> destination)
    {
        var isCut = mode >= BlendMode.Plus;
        ref var firstBelow = ref MemoryMarshal.GetReference(below[..destination.Length]);
        ref var firstSource = ref MemoryMarshal.GetReference(source[..destination.Length]);
        ref var firstDestination = ref MemoryMarshal.GetReference(destination);
        for (nint i = 0; i < destination.Length; i += 4)
        {
            PixelColors four = Load(ref firstSource, i), fourBelow = Load(ref firstBelow, i);
            var result = mode == BlendMode.Plus ? fourBelow + four : Blend(mode, four, fourBelow);
            if (isCut)
            {
                var zero = Vector128<float>.Zero;
                var alpha = Clamp(result.Alpha, zero, Vector128<float>.One);
                result = new(Clamp(result.Red, zero, alpha), Clamp(result.Green, zero, alpha), Clamp(result.Blue, zero, alpha), alpha);
            }
            result.CopyTo(ref Unsafe.Add(ref firstDestination, i));
        }

        static PixelColors Load(ref Vector4 first, nint index)
        {
            ref var pixels = ref Unsafe.Add(ref first, index);
            return PixelColors.FromPixels(pixels, Unsafe.Add(ref pixels, 1), Unsafe.Add(ref pixels, 2), Unsafe.Add(ref pixels, 3));
        }
    }

    private static PixelColors Limit(in PixelColors colors, bool isClipped)
    {
        var one = Vector128<float>.One;
        var alpha = VectorHelper.Min(colors.Alpha, one);
        return isClipped ? new(VectorHelper.Min(colors.Red, one), VectorHelper.Min(colors.Green, one), VectorHelper.Min(colors.Blue, one), alpha)
            : colors with { Alpha = alpha };
    }

    // All modes but Plus, for pixels that are covered completely.
    private static PixelColors Blend(BlendMode mode, in PixelColors source, in PixelColors below)
    {
        var one = Vector128<float>.One;
        switch (mode)
        {
            case BlendMode.Clear:
                return default;
            case BlendMode.Source:
                return source;
            case BlendMode.DestinationOver:
                return below + source * (one - below.Alpha);
            case BlendMode.SourceIn:
                return source * below.Alpha;
            case BlendMode.DestinationIn:
                return below * source.Alpha;
            case BlendMode.SourceOut:
                return source * (one - below.Alpha);
            case BlendMode.DestinationOut:
                return below * (one - source.Alpha);
            case BlendMode.SourceAtop:
                return source * below.Alpha + below * (one - source.Alpha);
            case BlendMode.DestinationAtop:
                return source * (one - below.Alpha) + below * source.Alpha;
            case BlendMode.Xor:
                return source * (one - below.Alpha) + below * (one - source.Alpha);
            case BlendMode.Multiply:
                // The alphas cancel out. Without them, the product of two finite colors can be too large.
                return source * (one - below.Alpha) + below * (one - source.Alpha)
                    + new PixelColors(source.Red * below.Red, source.Green * below.Green, source.Blue * below.Blue, source.Alpha * below.Alpha);
            case BlendMode.Screen:
                return new(source.Red + below.Red * (one - source.Red), source.Green + below.Green * (one - source.Green), source.Blue + below.Blue * (one - source.Blue),
                    source.Alpha + below.Alpha * (one - source.Alpha));
            case BlendMode.Exclusion:
                return new(Exclude(source.Red, below.Red), Exclude(source.Green, below.Green), Exclude(source.Blue, below.Blue), source.Alpha + below.Alpha * (one - source.Alpha));
            default:
                return MixColors(mode, source, below);
        }

        static Vector128<float> Exclude(Vector128<float> source, Vector128<float> below)
            => source * (Vector128<float>.One - below) + below * (Vector128<float>.One - source);
    }

    // The colors are mixed where both are. Elsewhere, each of them stays.
    private static PixelColors MixColors(BlendMode mode, in PixelColors source, in PixelColors below)
    {
        Vector128<float> zero = Vector128<float>.Zero, one = Vector128<float>.One;
        var areBoth = Vector128.GreaterThan(source.Alpha, zero) & Vector128.GreaterThan(below.Alpha, zero);
        var both = source.Alpha * below.Alpha;
        PixelColors light = GetLight(source, areBoth, mode), lightBelow = GetLight(below, areBoth, mode);
        var mixed = mode switch
        {
            BlendMode.Hue => SetLuminosity(SetSaturation(light, GetSaturation(lightBelow)), GetLuminosity(lightBelow)),
            BlendMode.Saturation => SetLuminosity(SetSaturation(lightBelow, GetSaturation(light)), GetLuminosity(lightBelow)),
            BlendMode.Color => SetLuminosity(light, GetLuminosity(lightBelow)),
            BlendMode.Luminosity => SetLuminosity(lightBelow, GetLuminosity(light)),
            _ => new(Mix(mode, light.Red, lightBelow.Red), Mix(mode, light.Green, lightBelow.Green), Mix(mode, light.Blue, lightBelow.Blue), one),
        };
        mixed.Alpha = one;
        mixed.Keep(areBoth);
        return source * (one - below.Alpha) + below * (one - source.Alpha) + mixed * both;
    }

    // The colors without their alpha. Numbers below 0 and above 1 only have a meaning for some modes.
    private static PixelColors GetLight(in PixelColors colors, Vector128<float> hasColor, BlendMode mode)
    {
        var one = Vector128<float>.One;
        var alpha = Vector128.ConditionalSelect(hasColor, colors.Alpha, one);
        Vector128<float> red = colors.Red / alpha, green = colors.Green / alpha, blue = colors.Blue / alpha;
        return mode is BlendMode.Darken or BlendMode.Lighten or BlendMode.Difference ? new(red, green, blue, one)
            : new(Limit(red), Limit(green), Limit(blue), one);

        static Vector128<float> Limit(Vector128<float> light) => VectorHelper.Min(VectorHelper.Max(light, Vector128<float>.Zero), Vector128<float>.One);
    }

    // The modes that mix each number for itself.
    private static Vector128<float> Mix(BlendMode mode, Vector128<float> source, Vector128<float> below)
    {
        Vector128<float> one = Vector128<float>.One, minDivisor = Vector128.Create(MinDivisor);
        switch (mode)
        {
            case BlendMode.Darken:
                return VectorHelper.Min(source, below);
            case BlendMode.Lighten:
                return VectorHelper.Max(source, below);
            case BlendMode.Difference:
                return Vector128.Abs(source - below);
            case BlendMode.Overlay:
                return MixHardLight(below, source);
            case BlendMode.HardLight:
                return MixHardLight(source, below);
            case BlendMode.SoftLight:
                return MixSoftLight(source, below);
            case BlendMode.ColorDodge:
                return VectorHelper.Min(below / VectorHelper.Max(one - source, minDivisor), one); // 0 stays 0
            case BlendMode.ColorBurn:
                // 1 stays 1. White divided by its alpha can be a little less.
                var rest = one - below;
                rest = Vector128.ConditionalSelect(Vector128.GreaterThan(rest, Vector128.Create(1f / 65536)), rest, Vector128<float>.Zero);
                return one - VectorHelper.Min(rest / VectorHelper.Max(source, minDivisor), one);
            default:
                return source;
        }
    }

    private static Vector128<float> MixHardLight(Vector128<float> source, Vector128<float> below)
    {
        Vector128<float> one = Vector128<float>.One, two = Vector128.Create(2f);
        return Vector128.ConditionalSelect(Vector128.LessThanOrEqual(source, Vector128.Create(0.5f)), two * source * below, one - two * (one - source) * (one - below));
    }

    private static Vector128<float> MixSoftLight(Vector128<float> source, Vector128<float> below)
    {
        Vector128<float> one = Vector128<float>.One, four = Vector128.Create(4f);
        var light = Vector128.ConditionalSelect(Vector128.LessThanOrEqual(below, Vector128.Create(0.25f)),
            ((Vector128.Create(16f) * below - Vector128.Create(12f)) * below + four) * below, Vector128.Sqrt(below));
        var change = Vector128.ConditionalSelect(Vector128.LessThanOrEqual(source, Vector128.Create(0.5f)), below * (one - below), light - below);
        return below + (Vector128.Create(2f) * source - one) * change;
    }

    private static Vector128<float> GetLuminosity(in PixelColors color) => color.Red * 0.3f + color.Green * 0.59f + color.Blue * 0.11f;

    private static Vector128<float> GetSmallest(in PixelColors color) => VectorHelper.Min(color.Red, VectorHelper.Min(color.Green, color.Blue));

    private static Vector128<float> GetLargest(in PixelColors color) => VectorHelper.Max(color.Red, VectorHelper.Max(color.Green, color.Blue));

    private static Vector128<float> GetSaturation(in PixelColors color) => GetLargest(color) - GetSmallest(color);

    // Moves colors to a luminosity. What is then outside of 0 to 1 goes towards gray.
    private static PixelColors SetLuminosity(in PixelColors color, Vector128<float> luminosity)
    {
        Vector128<float> one = Vector128<float>.One, minDivisor = Vector128.Create(MinDivisor);
        var change = luminosity - GetLuminosity(color);
        var result = new PixelColors(color.Red + change, color.Green + change, color.Blue + change, one);
        Vector128<float> smallest = GetSmallest(result), largest = GetLargest(result);
        var factor = luminosity / VectorHelper.Max(luminosity - smallest, minDivisor);
        result = MoveToGray(result, luminosity, factor, Vector128.LessThan(smallest, Vector128<float>.Zero));
        factor = (one - luminosity) / VectorHelper.Max(largest - luminosity, minDivisor);
        return MoveToGray(result, luminosity, factor, Vector128.GreaterThan(largest, one));
    }

    private static PixelColors MoveToGray(in PixelColors color, Vector128<float> luminosity, Vector128<float> factor, Vector128<float> condition)
        => new(Vector128.ConditionalSelect(condition, luminosity + (color.Red - luminosity) * factor, color.Red),
            Vector128.ConditionalSelect(condition, luminosity + (color.Green - luminosity) * factor, color.Green),
            Vector128.ConditionalSelect(condition, luminosity + (color.Blue - luminosity) * factor, color.Blue), color.Alpha);

    private static PixelColors SetSaturation(in PixelColors color, Vector128<float> saturation)
    {
        var smallest = GetSmallest(color);
        var range = GetLargest(color) - smallest;
        var hasRange = Vector128.GreaterThan(range, Vector128<float>.Zero);
        range = Vector128.ConditionalSelect(hasRange, range, Vector128<float>.One);
        return new((color.Red - smallest) * saturation / range & hasRange, (color.Green - smallest) * saturation / range & hasRange,
            (color.Blue - smallest) * saturation / range & hasRange, color.Alpha);
    }

    /// <summary>Changes the colors of a finished layer.</summary>
    /// <param name="filter">How they change.</param>
    /// <param name="layer">The colors.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    public static void ApplyFilter(in CellFilter filter, Span<float> layer, TileBox box, bool isClipped)
    {
        ref var pixels = ref MemoryMarshal.GetReference(layer[..TileBlendKernels.CellLength]);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                ApplyFilter(filter, PixelColors.Load(ref pixels, i), isClipped).Store(ref pixels, i);
            }
        }
    }

    /// <summary>Gets what a filter makes of one color.</summary>
    public static Vector4 ApplyFilter(in CellFilter filter, Vector4 color, bool isClipped)
    {
        var result = ApplyFilter(filter, new PixelColors(color), isClipped);
        return new(result.Red.ToScalar(), result.Green.ToScalar(), result.Blue.ToScalar(), result.Alpha.ToScalar());
    }

    private static PixelColors ApplyFilter(in CellFilter filter, PixelColors colors, bool isClipped)
    {
        Vector128<float> zero = Vector128<float>.Zero, one = Vector128<float>.One;
        if (filter.Matrix is { } matrix)
        {
            colors = ApplyMatrix(matrix, colors, isClipped && (filter.Conversion & GpuFilterColors.Cut) == 0); // The layer can have other colors
        }
        if (filter.IsLuminanceMask)
        {
            // The brightness of the color without its alpha, which is not more than 1.
            var brightness = colors.Red * 0.2126f + colors.Green * 0.7152f + colors.Blue * 0.0722f;
            colors *= Clamp(brightness / VectorHelper.Max(colors.Alpha, Vector128.Create(MinAlpha)), zero, one);
        }
        if (filter.Color is { } color)
        {
            return new PixelColors(color) * colors.Alpha;
        }
        return filter.Conversion == GpuFilterColors.None ? colors : FilterKernels.Convert(colors, filter.Conversion);
    }

    /// <summary>Changes four colors with a matrix.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="colors">The colors, multiplied by their alpha.</param>
    /// <param name="isClipped">Whether the new colors are cut to the range from 0 to 1. The alpha always is.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors ApplyMatrix(in ColorMatrix matrix, in PixelColors colors, bool isClipped)
    {
        var one = Vector128<float>.One;
        var hasColor = Vector128.GreaterThanOrEqual(colors.Alpha, Vector128.Create(MinAlpha));
        var divisor = Vector128.ConditionalSelect(hasColor, colors.Alpha, one);
        var light = new PixelColors(colors.Red / divisor, colors.Green / divisor, colors.Blue / divisor, colors.Alpha);
        light.Keep(hasColor);
        var constants = Vector4.Clamp(matrix.Constants, new(-MaxFactor), new(MaxFactor));

        // The color of a pixel below one step of 8 bits counts in proportion. Otherwise a matrix that makes an alpha of the color would show all of a
        // pixel that nobody could see before, such as at the end of a blur.
        var share = VectorHelper.Min(colors.Alpha * 255, one);
        var visible = new PixelColors(light.Red * share, light.Green * share, light.Blue * share, light.Alpha);
        var alpha = Clamp(GetSum(visible, matrix.Alpha, constants.W), Vector128<float>.Zero, one);
        light = matrix.FillsEmpty ? visible : light;
        Vector128<float> smallest = Vector128.Create(isClipped ? 0 : -MaxLight), largest = Vector128.Create(isClipped ? 1 : MaxLight);
        return new PixelColors(Clamp(GetSum(light, matrix.Red, constants.X), smallest, largest), Clamp(GetSum(light, matrix.Green, constants.Y), smallest, largest),
            Clamp(GetSum(light, matrix.Blue, constants.Z), smallest, largest), one) * alpha;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetSum(in PixelColors light, Vector4 row, float constant)
    {
        row = Vector4.Clamp(row, new(-MaxFactor), new(MaxFactor));
        return light.Red * row.X + light.Green * row.Y + light.Blue * row.Z + light.Alpha * row.W + Vector128.Create(constant);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Clamp(Vector128<float> value, Vector128<float> smallest, Vector128<float> largest)
        => VectorHelper.Min(VectorHelper.Max(value, smallest), largest);
}
