// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The resolved non-default output settings for a bitmap target. Kept as a reusable object so <see cref="CellTarget"/> carries only a reference.</summary>
internal sealed class OutputPlan
{
    public ColorPrimaries Primaries { get; private set; }
    public OutputCurve Curve { get; private set; }
    public double WhiteLevel { get; private set; }
    public double? Headroom { get; private set; }

    /// <summary>Gets whether colors are clipped to the working space before blending.</summary>
    public bool IsClipped(BlendSpace blendSpace)
        => Curve == OutputCurve.Srgb && (Primaries == ColorPrimaries.Srgb || (blendSpace.IsDisplayP3() && Primaries == ColorPrimaries.DisplayP3));

    /// <summary>Gets whether the target uses the sRGB curve in 8 or 10 bits and needs dithering against bands.</summary>
    public int GetDitheredBits(BitmapFormat format)
        => Curve == OutputCurve.Srgb ? GetDefaultDitheredBits(format) : 0;

    /// <summary>Gets whether colors are clipped to the working space before blending for the default output of a format.</summary>
    public static bool IsDefaultClipped(BitmapFormat format, BlendSpace blendSpace = BlendSpace.Linear)
        => blendSpace.IsDisplayP3()
            ? format != BitmapFormat.RgbaF16Linear
            : format is not (BitmapFormat.RgbaF16Linear or BitmapFormat.Rgba8DisplayP3);

    /// <summary>Gets the dithered bit depth for the default output of a format.</summary>
    public static int GetDefaultDitheredBits(BitmapFormat format) => format switch
    {
        BitmapFormat.RgbaF16Linear => 0,
        BitmapFormat.Rgb10Srgb => 10,
        _ => 8,
    };

    /// <summary>Gets the effective display headroom for gain maps and HDR roll-off, or <c>null</c> when no headroom was specified.</summary>
    public static double? GetEffectiveHeadroom(BitmapFormat format, in OutputColor output)
    {
        if (output.Headroom is not { } headroom)
        {
            return null;
        }
        var curve = output.Curve == OutputCurve.Automatic
            ? (format == BitmapFormat.RgbaF16Linear ? OutputCurve.Linear : OutputCurve.Srgb)
            : output.Curve;
        return GainMapFormula.GetTargetHeadroom(headroom, curve);
    }

    /// <summary>
    /// Resolves and validates <see cref="RenderOptions.Output"/> for a <see cref="BitmapFormat"/>.
    /// Returns <c>null</c> when the target's default path produces the same pixels.
    /// </summary>
    public static OutputPlan? Resolve(BitmapFormat format, in RenderOptions options, ref OutputPlan? cache, CancellationToken cancellationToken)
    {
        var output = options.Output;
        if (output.IsDefault)
        {
            return null;
        }

        var primaries = output.Primaries == ColorPrimaries.Automatic
            ? (format == BitmapFormat.Rgba8DisplayP3 ? ColorPrimaries.DisplayP3 : ColorPrimaries.Srgb)
            : output.Primaries;
        var curve = output.Curve == OutputCurve.Automatic
            ? (format == BitmapFormat.RgbaF16Linear ? OutputCurve.Linear : OutputCurve.Srgb)
            : output.Curve;

        var isSupported = format switch
        {
            BitmapFormat.Gray8Srgb => primaries == ColorPrimaries.Srgb && curve == OutputCurve.Srgb,
            BitmapFormat.Rgba8DisplayP3 => primaries == ColorPrimaries.DisplayP3 && curve == OutputCurve.Srgb,
            BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb => curve == OutputCurve.Srgb,
            BitmapFormat.Rgb10Srgb => curve is OutputCurve.Srgb or OutputCurve.Pq or OutputCurve.Hlg,
            BitmapFormat.RgbaF16Linear => curve != OutputCurve.ScRgb || primaries == ColorPrimaries.Srgb,
            _ => false,
        };
        if (!isSupported)
        {
            throw new ArgumentException($"The output ({primaries}, {curve}) is not supported for {format}.", "options");
        }

        var isDefault = format switch
        {
            BitmapFormat.Rgba8DisplayP3 => true,
            BitmapFormat.RgbaF16Linear => primaries == ColorPrimaries.Srgb && curve == OutputCurve.Linear && output.Headroom is null,
            _ => primaries == ColorPrimaries.Srgb && curve == OutputCurve.Srgb,
        };
        if (isDefault)
        {
            return null;
        }

        // An already cancelled frame validates its arguments but leaves even the cached plan alone.
        cancellationToken.ThrowIfCancellationRequested();
        var plan = cache ??= new OutputPlan();
        plan.Primaries = primaries;
        plan.Curve = curve;
        plan.WhiteLevel = output.WhiteLevel;
        plan.Headroom = output.Headroom;
        return plan;
    }
}

/// <summary>Reads and writes pixels of a bitmap target with a non-default <see cref="OutputColor"/>.</summary>
internal static class OutputEncoder
{
    /// <summary>Writes colors to a row of pixels with the given output plan.</summary>
    /// <param name="colors">The colors, not multiplied by their alpha (except when <paramref name="alpha"/> is <see cref="BitmapAlpha.Straight"/> for premultiplied sRGB pass-through). They may be overwritten.</param>
    /// <param name="format">The storage format of the target.</param>
    /// <param name="alpha">What the alpha of the target means.</param>
    /// <param name="row">The destination bytes.</param>
    /// <param name="plan">The resolved output plan.</param>
    /// <param name="blendSpace">What the cells mix.</param>
    public static void Write(Span<Color> colors, BitmapFormat format, BitmapAlpha alpha, Span<byte> row, OutputPlan plan, BlendSpace blendSpace)
    {
        var source = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        var keepsDisplayP3 = blendSpace.IsDisplayP3() && plan.Primaries == ColorPrimaries.DisplayP3;
        if (blendSpace.IsEncoded())
        {
            foreach (ref var color in source)
            {
                color = ColorKernels.Decode(color).WithElement(3, color[3]);
            }
            if (blendSpace.IsDisplayP3() && !keepsDisplayP3)
            {
                ColorKernels.FromDisplayP3(source);
            }
        }

        // Integer sRGB targets share the exact ColorKernels path as Rgba8DisplayP3 with default OutputColor.
        if (plan.Curve == OutputCurve.Srgb && format != BitmapFormat.RgbaF16Linear)
        {
            if (alpha == BitmapAlpha.PremultipliedLinear)
            {
                foreach (ref var color in colors)
                {
                    color = Color.FromLinear(color.ToPremultiplied());
                }
            }
            if (!keepsDisplayP3)
            {
                ApplyPrimaries(source, plan.Primaries);
            }
            CleanAfterMatrix(source);
            ColorKernels.Write(colors, format.WithSrgbPrimaries, alpha == BitmapAlpha.PremultipliedLinear ? BitmapAlpha.Straight : alpha, row);
            return;
        }

        // Clean NaN before matrices so one bad channel does not poison others, and again after matrices because (+inf, -inf) creates NaN.
        CleanAll(source);
        if (plan.Primaries != ColorPrimaries.Srgb && !keepsDisplayP3)
        {
            ApplyPrimaries(source, plan.Primaries);
            CleanAfterMatrix(source);
        }

        switch (plan.Curve)
        {
            case OutputCurve.Srgb:
                // RgbaF16Linear with sRGB curve
                foreach (ref var color in source)
                {
                    var clamped = Vector128.MinNative(Vector128.MaxNative(color, Vector128<float>.Zero), Vector128<float>.One);
                    color = ColorKernels.EncodeSrgb(clamped).WithElement(3, color[3]);
                }
                WriteHalf(colors, alpha, row);
                break;

            case OutputCurve.Linear:
                ApplyLinearBounds(source, plan.Primaries, plan.Headroom);
                WriteHalf(colors, alpha, row);
                break;

            case OutputCurve.ScRgb:
                if (plan.Headroom is { } scrgbHeadroom)
                {
                    BoundInRec2020(source, (float)scrgbHeadroom);
                }
                // Cap scale to float.MaxValue so WhiteLevel = double.MaxValue never produces 0 * +Infinity = NaN.
                var scale = (float)Math.Min(plan.WhiteLevel / 80.0, float.MaxValue);
                foreach (ref var color in source)
                {
                    color = (color * scale).WithElement(3, color[3]);
                }
                WriteHalf(colors, alpha, row);
                break;

            case OutputCurve.Pq:
            {
                var max = Vector128.Create((float)Math.Min(plan.Headroom ?? float.PositiveInfinity, float.PositiveInfinity));
                var pqScale = Vector128.Create((float)Math.Min(plan.WhiteLevel / ToneCurve.PqPeakNits, float.MaxValue));
                ref var lines = ref HdrLines.PqReference;
                foreach (ref var color in source)
                {
                    var clamped = Vector128.MinNative(Vector128.MaxNative(color, Vector128<float>.Zero), max);
                    color = HdrLines.EncodePq(clamped * pqScale, ref lines).WithElement(3, color[3]);
                }
                WriteEncodedHdr(colors, format, alpha, row);
                break;
            }

            case OutputCurve.Hlg:
            {
                var max = Vector128.Create((float)Math.Min(plan.Headroom ?? ToneCurve.HlgPeak, ToneCurve.HlgPeak));
                var invPeak = Vector128.Create((float)(1.0 / ToneCurve.HlgPeak));
                ref var lines = ref HdrLines.HlgReference;
                foreach (ref var color in source)
                {
                    var clamped = Vector128.MinNative(Vector128.MaxNative(color, Vector128<float>.Zero), max);
                    color = HdrLines.EncodeHlg(clamped * invPeak, ref lines).WithElement(3, color[3]);
                }
                WriteEncodedHdr(colors, format, alpha, row);
                break;
            }
        }
    }

    /// <summary>Reads pixels of a target with a non-default <see cref="OutputPlan"/> into working colors (not premultiplied).</summary>
    public static void Read(ReadOnlySpan<byte> row, BitmapFormat format, BitmapAlpha alpha, Span<Color> colors, OutputPlan plan, BlendSpace blendSpace)
    {
        var result = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        var keepsDisplayP3 = blendSpace.IsDisplayP3() && plan.Primaries == ColorPrimaries.DisplayP3;
        if (plan.Curve == OutputCurve.Srgb && format != BitmapFormat.RgbaF16Linear)
        {
            ColorKernels.Read(row, format.WithSrgbPrimaries, alpha, colors);
            if (!keepsDisplayP3)
            {
                ApplyInversePrimaries(result, plan.Primaries);
            }
        }
        else
        {
            // RgbaF16Linear with Srgb, Linear, or ScRgb (Pq and Hlg require Background so Read is never called for them).
            ColorKernels.Read(row, format, alpha, colors);
            if (plan.Curve == OutputCurve.Srgb)
            {
                foreach (ref var color in result)
                {
                    color = ColorKernels.Decode(color).WithElement(3, color[3]);
                }
            }
            else if (plan.Curve == OutputCurve.ScRgb)
            {
                var invScale = (float)(80.0 / plan.WhiteLevel);
                foreach (ref var color in result)
                {
                    color = (color * invScale).WithElement(3, color[3]);
                }
            }
            if (!keepsDisplayP3)
            {
                ApplyInversePrimaries(result, plan.Primaries);
            }
        }

        if (blendSpace.IsEncoded())
        {
            if (blendSpace.IsDisplayP3() && !keepsDisplayP3)
            {
                ColorKernels.ToDisplayP3(result);
            }
            foreach (ref var color in result)
            {
                color = ColorKernels.EncodeSrgb(color).WithElement(3, color[3]);
            }
        }
    }

    private static void CleanAll(Span<Vector128<float>> colors)
    {
        foreach (ref var color in colors)
        {
            var a = color[3];
            a = float.IsNaN(a) ? 0 : Math.Clamp(a, 0, 1);
            var clean = Vector128.Equals(color, color) & color;
            color = clean.WithElement(3, a);
        }
    }

    // Infinities of opposite signs produce NaN inside a 3x3 matrix; MaxNative(NaN, 0) differs between ARM64 and x64.
    private static void CleanAfterMatrix(Span<Vector128<float>> colors)
    {
        foreach (ref var color in colors)
        {
            var clean = Vector128.Equals(color, color) & color;
            color = clean.WithElement(3, color[3]);
        }
    }

    private static void ApplyPrimaries(Span<Vector128<float>> colors, ColorPrimaries primaries)
    {
        if (primaries == ColorPrimaries.DisplayP3)
        {
            ColorKernels.ToDisplayP3(colors);
        }
        else if (primaries == ColorPrimaries.Rec2020)
        {
            ColorKernels.ToRec2020(colors);
        }
    }

    private static void ApplyInversePrimaries(Span<Vector128<float>> colors, ColorPrimaries primaries)
    {
        if (primaries == ColorPrimaries.DisplayP3)
        {
            ColorKernels.FromDisplayP3(colors);
        }
        else if (primaries == ColorPrimaries.Rec2020)
        {
            ColorKernels.FromRec2020(colors);
        }
    }

    private static void ApplyLinearBounds(Span<Vector128<float>> colors, ColorPrimaries primaries, double? headroom)
    {
        if (primaries == ColorPrimaries.Srgb)
        {
            if (headroom is { } h)
            {
                BoundInRec2020(colors, (float)h);
            }
            return;
        }

        var max = headroom is { } limit ? Vector128.Create((float)limit) : Vector128.Create(float.PositiveInfinity);
        foreach (ref var color in colors)
        {
            color = Vector128.MinNative(Vector128.MaxNative(color, Vector128<float>.Zero), max).WithElement(3, color[3]);
        }
    }

    private static void BoundInRec2020(Span<Vector128<float>> colors, float headroom)
    {
        ColorKernels.ToRec2020(colors);
        CleanAfterMatrix(colors);
        var limit = Vector128.Create(headroom);
        foreach (ref var color in colors)
        {
            color = Vector128.MinNative(Vector128.MaxNative(color, Vector128<float>.Zero), limit).WithElement(3, color[3]);
        }
        ColorKernels.FromRec2020(colors);
        CleanAfterMatrix(colors);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteHalf(Span<Color> colors, BitmapAlpha alpha, Span<byte> row)
        => ColorKernels.Write(colors, BitmapFormat.RgbaF16Linear, alpha, row);

    private static void WriteEncodedHdr(Span<Color> colors, BitmapFormat format, BitmapAlpha alpha, Span<byte> row)
    {
        if (format == BitmapFormat.RgbaF16Linear)
        {
            WriteHalf(colors, alpha, row);
            return;
        }

        // Rgb10Srgb: always opaque, 10 bits per channel directly from encoded [0, 1] values.
        var packed = MemoryMarshal.Cast<byte, uint>(row);
        for (var i = 0; i < colors.Length; i++)
        {
            var c = colors[i];
            var r = (uint)Math.Clamp((int)MathF.Round(c.R * 1023f), 0, 1023);
            var g = (uint)Math.Clamp((int)MathF.Round(c.G * 1023f), 0, 1023);
            var b = (uint)Math.Clamp((int)MathF.Round(c.B * 1023f), 0, 1023);
            packed[i] = 0xC0000000u | (b << 20) | (g << 10) | r;
        }
    }
}
