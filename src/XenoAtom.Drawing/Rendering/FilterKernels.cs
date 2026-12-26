// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws the programs of a <see cref="FilterPlan"/>, row by row. Each thread needs one of its own.</summary>
/// <remarks>
/// The formulas are the ones of FilterProgram.glsl. The time only depends on the program and on the number of pixels, and never on their colors: a page must not
/// find out what it is not allowed to read. So nothing here asks whether a pixel is transparent.
/// </remarks>
internal sealed class FilterKernels
{
    // The stack: what is read, and what is mixed with it. A row has room for a multiple of four pixels.
    private UnsafeList<Vector4> _colors = new();
    private UnsafeList<Vector4> _others = new();

    // Four rows of a picture that is read between its pixels, and one that is mixed of them.
    private UnsafeList<Vector4> _source = new();
    private UnsafeList<BlurKernels.SplinePlace> _places = new();

    private long _listSize;

    /// <summary>Gets the bytes needed for the largest row since the last call.</summary>
    public long TakeListSize()
    {
        var size = _listSize;
        _listSize = 0;
        return size;
    }

    /// <summary>Draws some rows of a pass.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="pass">The pass. It has a program.</param>
    /// <param name="first">The first picture that it reads, or null if it has no pixels.</param>
    /// <param name="second">The second one, or null.</param>
    /// <param name="target">Gets the rows. It has the pixels of the pass.</param>
    /// <param name="firstRow">The first row.</param>
    /// <param name="endRow">The end of the rows.</param>
    public void Draw(FilterPlan plan, in FilterPass pass, LightSurface? first, LightSurface? second, LightSurface target, int firstRow, int endRow)
    {
        var (width, left) = (target.Pixels.Width, target.Pixels.Left);
        var length = (width + 3) & ~3;
        _colors.UnsafeSetCount(length);
        _others.UnsafeSetCount(length);
        Span<Vector4> below = _colors.AsSpan(), top = _others.AsSpan();
        var program = plan.Program.Slice(pass.FirstItem, pass.ItemCount);
        _source.Clear();
        _places.Clear();
        for (var y = firstRow; y < endRow; y++)
        {
            var count = 0;
            for (var i = 0; i < program.Length; i++)
            {
                ref readonly var item = ref program[i];
                var pixels = count == 2 ? top : below; // Of the last color of the stack
                switch ((FilterOperation)item.Offset)
                {
                    case FilterOperation.Read:
                        Debug.Assert(count < 2);
                        pixels = count++ == 0 ? below : top;
                        var (surface, read) = item.Color.X == 0 ? (first, pass.First) : (second, pass.Second);
                        if (item.Color.X >= 2 || surface is null)
                        {
                            pixels.Clear();
                        }
                        else
                        {
                            Read(surface, plan.Passes[read.Pass].Step, read, left, y, pixels[..width]);
                            pixels[width..].Clear();
                        }
                        break;
                    case FilterOperation.Matrix:
                        ApplyMatrix(program.Slice(i, 5), pixels);
                        i += 4;
                        break;
                    case FilterOperation.Encode:
                        Encode(pixels);
                        break;
                    case FilterOperation.Decode:
                        Decode(pixels);
                        break;
                    case FilterOperation.Tint:
                        foreach (ref var pixel in pixels)
                        {
                            pixel = item.Color * pixel.W;
                        }
                        break;
                    case FilterOperation.Over:
                        count--;
                        for (var x = 0; x < below.Length; x++)
                        {
                            below[x] = top[x] + below[x] * (1 - top[x].W);
                        }
                        break;
                    default:
                        throw new UnreachableException();
                }
            }
            Debug.Assert(count == 1);
            below[..width].CopyTo(target.GetRow(y));
        }
        _listSize = Math.Max(_listSize, (long)Unsafe.SizeOf<Vector4>() * (2 * length + _source.Count) + (long)Unsafe.SizeOf<BlurKernels.SplinePlace>() * _places.Count);
    }

    // Reads a row of a picture that can be halved and moved.
    private void Read(LightSurface surface, in FilterStep step, in FilterRead read, int left, int y, Span<Vector4> pixels)
    {
        if (step.HalvingsX == 0 && step.HalvingsY == 0 && read.IsWhole)
        {
            ReadRow(surface, step.RepeatsEdge, left - (long)read.ShiftX, y - (long)read.ShiftY, pixels);
            return;
        }

        // Its rows are mixed first, because these are fewer pixels.
        _places.UnsafeSetCount(pixels.Length);
        var places = _places.AsSpan();
        var (firstColumn, columnCount) = BlurKernels.GetPlaces(left, step.HalvingsX, read.ShiftX, places);
        BlurKernels.SplinePlace rowPlace = default;
        var (firstRow, _) = BlurKernels.GetPlaces(y, step.HalvingsY, read.ShiftY, new Span<BlurKernels.SplinePlace>(ref rowPlace));
        _source.UnsafeSetCount(5 * columnCount);
        var rows = _source.AsSpan();
        Span<Vector4> first = rows[..columnCount], second = rows.Slice(columnCount, columnCount), third = rows.Slice(2 * columnCount, columnCount), fourth = rows.Slice(3 * columnCount, columnCount);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow, first);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 1L, second);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 2L, third);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 3L, fourth);
        var mixed = rows.Slice(4 * columnCount, columnCount);
        for (var x = 0; x < mixed.Length; x++)
        {
            mixed[x] = BlurKernels.Mix(rowPlace, first[x], second[x], third[x], fourth[x]);
        }
        for (var x = 0; x < pixels.Length; x++)
        {
            ref readonly var place = ref places[x];
            var four = mixed.Slice(place.First, 4);
            pixels[x] = BlurKernels.Mix(place, four[0], four[1], four[2], four[3]);
        }
    }

    // What is beyond the picture is transparent, or as its last pixel.
    private static void ReadRow(LightSurface surface, bool repeatsEdge, long left, long y, Span<Vector4> pixels)
    {
        var area = surface.Pixels;
        if (y < area.Top || y >= area.Bottom)
        {
            if (!repeatsEdge)
            {
                pixels.Clear();
                return;
            }
            y = y < area.Top ? area.Top : area.Bottom - 1;
        }
        BlurKernels.ReadRow(surface.GetRow((int)y), left - area.Left, repeatsEdge, pixels);
    }

    private static void ApplyMatrix(ReadOnlySpan<GpuGradientStop> rows, Span<Vector4> pixels)
    {
        var matrix = new ColorMatrix(rows[0].Color, rows[1].Color, rows[2].Color, rows[3].Color, rows[4].Color);
        ref var first = ref MemoryMarshal.GetReference(pixels);
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            LayerKernels.ApplyMatrix(matrix, Load(ref first, i), isClipped: true).CopyTo(ref Unsafe.Add(ref first, i));
        }
    }

    // Numbers below 0 and above 1 keep their meaning, and take no more time than others.
    private static void Encode(Span<Vector4> pixels)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        ref var lines = ref SrgbLines.Reference;
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            var light = Divide(Load(ref first, i), out var alpha, out var hasColor);
            light = new(SrgbLines.EncodeSigned(light.Red, ref lines), SrgbLines.EncodeSigned(light.Green, ref lines), SrgbLines.EncodeSigned(light.Blue, ref lines), light.Alpha);
            Multiply(light, alpha, hasColor).CopyTo(ref Unsafe.Add(ref first, i));
        }
    }

    private static void Decode(Span<Vector4> pixels)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            var numbers = Divide(Load(ref first, i), out var alpha, out var hasColor);
            numbers = new(VectorMath.DecodeSrgb(numbers.Red), VectorMath.DecodeSrgb(numbers.Green), VectorMath.DecodeSrgb(numbers.Blue), numbers.Alpha);
            Multiply(numbers, alpha, hasColor).CopyTo(ref Unsafe.Add(ref first, i));
        }
    }

    // Takes the alpha out of the colors. A pixel without one has nothing to divide.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors Divide(PixelColors colors, out Vector128<float> alpha, out Vector128<float> hasColor)
    {
        hasColor = Vector128.GreaterThanOrEqual(colors.Alpha, Vector128.Create(Paint.MinAlpha));
        alpha = Vector128.ConditionalSelect(hasColor, colors.Alpha, Vector128<float>.One);
        return new(colors.Red / alpha, colors.Green / alpha, colors.Blue / alpha, colors.Alpha);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors Multiply(PixelColors colors, Vector128<float> alpha, Vector128<float> hasColor)
    {
        colors = new(colors.Red * alpha, colors.Green * alpha, colors.Blue * alpha, colors.Alpha);
        colors.Keep(hasColor);
        return colors;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors Load(ref Vector4 first, nint index)
    {
        ref var pixels = ref Unsafe.Add(ref first, index);
        return PixelColors.FromPixels(pixels, Unsafe.Add(ref pixels, 1), Unsafe.Add(ref pixels, 2), Unsafe.Add(ref pixels, 3));
    }
}
