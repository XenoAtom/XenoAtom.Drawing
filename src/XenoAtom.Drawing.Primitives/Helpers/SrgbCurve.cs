// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The way from linear light to sRGB with 8 bits as a formula, for vectors of many colors on x64. <see cref="SrgbKernels"/> has the loops.</summary>
/// <remarks>
/// The curve is a root. That of a number is the product of the root of its power of 2, of which there are 13, and that of its mantissa, for which
/// a polynomial is near enough. The result is rounded right, except beside the middle of two values, and there the methods say so.
/// </remarks>
internal static class SrgbCurve
{
    // How far the result of the formula, from 0 to 255, can be from the exact one. The tests compare it with the tables for all numbers.
    private const float LargestError = 4e-4f;

    // Alpha and dark colors are on a line and not on the curve. No alpha is above its limit.
    private const float ColorFactor = 12.92f * 255;
    private const float AlphaFactor = 255;
    private const float ColorLimit = 0.0031308f;
    private const float AlphaLimit = 2;

    /// <summary>Computes the values of four colors, from linear light. What is outside of 0 to 1 is clipped, and NaN is 0.</summary>
    /// <param name="colors">The colors.</param>
    /// <param name="numbers">The values, from 0 to 255.</param>
    /// <returns>Whether the values are certain. If not, the tables have to give those of all four colors.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryEncode(Vector512<float> colors, out Vector512<int> numbers)
    {
        var factor = Vector512.Create(
            ColorFactor, ColorFactor, ColorFactor, AlphaFactor, ColorFactor, ColorFactor, ColorFactor, AlphaFactor,
            ColorFactor, ColorFactor, ColorFactor, AlphaFactor, ColorFactor, ColorFactor, ColorFactor, AlphaFactor);
        var limit = Vector512.Create(
            ColorLimit, ColorLimit, ColorLimit, AlphaLimit, ColorLimit, ColorLimit, ColorLimit, AlphaLimit,
            ColorLimit, ColorLimit, ColorLimit, AlphaLimit, ColorLimit, ColorLimit, ColorLimit, AlphaLimit);
        colors = Vector512.ConditionalSelect(Vector512.GreaterThan(colors, Vector512<float>.Zero), colors, Vector512<float>.Zero);
        colors = Vector512.MinNative(colors, Vector512.Create(SrgbTables.HighestBits).AsSingle());
        var bits = colors.AsInt32();
        var scale = Vector512.ShuffleNative(
            Vector512.Create(6.298157f, 8.407031f, 11.22204f, 14.979627f, 19.995403f, 26.69066f, 35.627758f, 47.55735f, 63.481445f, 84.737564f, 113.11108f, 150.98518f, 201.54103f, 0f, 0f, 0f),
            (bits >>> 23) - Vector512.Create((int)(SrgbTables.LowestBits >> 23)));
        var mantissa = (bits & Vector512.Create(0x007FFFFF) | Vector512.Create(0x3F800000)).AsSingle();
        var root = Vector512.MultiplyAddEstimate(mantissa, Vector512.Create(0.0054354057f), Vector512.Create(-0.051417265f));
        root = Vector512.MultiplyAddEstimate(root, mantissa, Vector512.Create(0.20856854f));
        root = Vector512.MultiplyAddEstimate(root, mantissa, Vector512.Create(-0.4917313f));
        root = Vector512.MultiplyAddEstimate(root, mantissa, Vector512.Create(0.9528157f));
        root = Vector512.MultiplyAddEstimate(root, mantissa, Vector512.Create(0.37633008f));

        // Half of a step is added already, so the integer part is the rounded number.
        var curve = Vector512.MultiplyAddEstimate(root, scale, Vector512.Create(0.5f - 0.055f * 255));
        var line = Vector512.MultiplyAddEstimate(colors, factor, Vector512.Create(0.5f));
        var result = Vector512.ConditionalSelect(Vector512.LessThanOrEqual(colors, limit), line, curve);
        numbers = Vector512.ConvertToInt32Native(result);
        var distance = Vector512.Abs(result - Vector512.ConvertToSingle(numbers) - Vector512.Create(0.5f));
        return Vector512.LessThanOrEqualAll(distance, Vector512.Create(0.5f - LargestError));
    }

    /// <summary>Computes the values of two colors.</summary>
    /// <inheritdoc cref="TryEncode(Vector512{float}, out Vector512{int})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryEncode(Vector256<float> colors, out Vector256<int> numbers)
    {
        var factor = Vector256.Create(ColorFactor, ColorFactor, ColorFactor, AlphaFactor, ColorFactor, ColorFactor, ColorFactor, AlphaFactor);
        var limit = Vector256.Create(ColorLimit, ColorLimit, ColorLimit, AlphaLimit, ColorLimit, ColorLimit, ColorLimit, AlphaLimit);
        colors &= Vector256.GreaterThan(colors, Vector256<float>.Zero);
        colors = Vector256.MinNative(colors, Vector256.Create(SrgbTables.HighestBits).AsSingle());
        var bits = colors.AsInt32();
        var power = (bits >>> 23) - Vector256.Create((int)(SrgbTables.LowestBits >> 23));
        var scale = Avx.BlendVariable(
            Vector256.ShuffleNative(Vector256.Create(6.298157f, 8.407031f, 11.22204f, 14.979627f, 19.995403f, 26.69066f, 35.627758f, 47.55735f), power),
            Vector256.ShuffleNative(Vector256.Create(63.481445f, 84.737564f, 113.11108f, 150.98518f, 201.54103f, 0f, 0f, 0f), power),
            (power << 28).AsSingle());
        var mantissa = (bits & Vector256.Create(0x007FFFFF) | Vector256.Create(0x3F800000)).AsSingle();
        var root = Vector256.MultiplyAddEstimate(mantissa, Vector256.Create(0.0054354057f), Vector256.Create(-0.051417265f));
        root = Vector256.MultiplyAddEstimate(root, mantissa, Vector256.Create(0.20856854f));
        root = Vector256.MultiplyAddEstimate(root, mantissa, Vector256.Create(-0.4917313f));
        root = Vector256.MultiplyAddEstimate(root, mantissa, Vector256.Create(0.9528157f));
        root = Vector256.MultiplyAddEstimate(root, mantissa, Vector256.Create(0.37633008f));

        var curve = Vector256.MultiplyAddEstimate(root, scale, Vector256.Create(0.5f - 0.055f * 255));
        var line = Vector256.MultiplyAddEstimate(colors, factor, Vector256.Create(0.5f));
        var result = Vector256.ConditionalSelect(Vector256.LessThanOrEqual(colors, limit), line, curve);
        numbers = Vector256.ConvertToInt32Native(result);
        var distance = Vector256.Abs(result - Vector256.ConvertToSingle(numbers) - Vector256.Create(0.5f));
        return Vector256.LessThanOrEqualAll(distance, Vector256.Create(0.5f - LargestError));
    }
}
