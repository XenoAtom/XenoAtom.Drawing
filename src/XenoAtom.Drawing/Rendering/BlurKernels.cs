// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A finished blur: the picture of its last step, and how a cell reads it.</summary>
/// <param name="last">The last step.</param>
/// <param name="surface">The picture, or null as long as there is none.</param>
internal struct CellBlur(in FilterStep last, LightSurface? surface)
{
    /// <summary>The picture, or null if there was no place for it.</summary>
    public LightSurface? Surface = surface;

    /// <summary>How often its columns are halved.</summary>
    public readonly int HalvingsX = last.HalvingsX;

    /// <summary>How often its rows are halved.</summary>
    public readonly int HalvingsY = last.HalvingsY;

    /// <summary>Whether the pixels at the edge go on beyond it. Otherwise, what is there is transparent.</summary>
    public readonly bool RepeatsEdge = last.RepeatsEdge;

    /// <summary>Whether this blur enlarges with bilinear filtering instead of a cubic B-spline.</summary>
    public readonly bool IsFast = last.IsFast;
}

/// <summary>Draws the steps of a <see cref="BlurPlan"/>, with the weights of <see cref="BlurFormula"/>. Each thread needs one of its own.</summary>
/// <remarks>
/// <para>
/// A step reads the picture of the step before it, and writes one of its own. The color of a pixel does not depend on which others are written, so a part
/// of a frame has the same ones as the whole frame.
/// </para>
/// <para>
/// The GPU mixes up to four pixels with one read, at a place that it rounds to 1/256. Here, each pixel has a weight of its own, which is the same.
/// </para>
/// </remarks>
internal sealed class BlurKernels
{
    private const int TileSize = TileBuilder.TileSize;

    // A row of the step before, with the pixels beyond both of its ends.
    private UnsafeList<Vector4> _row = new();

    // A row of transparent pixels.
    private UnsafeList<Vector4> _nothing = new();

    /// <summary>Draws some rows of a step.</summary>
    /// <param name="step">The step: a <see cref="FilterStepKind.Halve"/>, or the blur of the rows or of the columns.</param>
    /// <param name="before">The step before it.</param>
    /// <param name="source">The picture of the step before.</param>
    /// <param name="target">Gets the rows. It has the pixels of the step.</param>
    /// <param name="firstRow">The first row.</param>
    /// <param name="endRow">The end of the rows.</param>
    [SkipLocalsInit]
    public void Draw(in FilterStep step, in FilterStep before, LightSurface source, LightSurface target, int firstRow, int endRow)
    {
        if (step.Kind == FilterStepKind.Halve)
        {
            if (step.IsFast)
            {
                HalveFast(source, target, step.HalvingsX > before.HalvingsX, step.HalvingsY > before.HalvingsY, before.RepeatsEdge, firstRow, endRow);
            }
            else
            {
                Halve(source, target, step.HalvingsX > before.HalvingsX, step.HalvingsY > before.HalvingsY, before.RepeatsEdge, firstRow, endRow);
            }
            return;
        }
        if (step.Blur.Slope != 0)
        {
            BlurSlanted(source, target, step.Blur, step.Kind == FilterStepKind.BlurRows, before.RepeatsEdge, firstRow, endRow);
            return;
        }
        Span<float> weights = stackalloc float[2 * BlurFormula.MaxTaps];
        weights = weights[..GetWeights(step.Blur.Variance, weights)];
        if (step.Kind == FilterStepKind.BlurRows)
        {
            BlurRows(source, target, weights, before.RepeatsEdge, firstRow, endRow);
        }
        else
        {
            BlurColumns(source, target, weights, before.RepeatsEdge, firstRow, endRow);
        }
    }

    // Fast 2x2 box halving: pixel i covers 2*i and 2*i + 1 with equal weight 0.5 in each halved direction.
    private void HalveFast(LightSurface source, LightSurface target, bool isHalvedX, bool isHalvedY, bool repeatsEdge, int firstRow, int endRow)
    {
        const int pad = 1;
        var (left, before) = (target.Pixels.Left, source.Pixels);
        _row.UnsafeSetCount(before.Width + 2 * pad);
        var all = _row.AsSpan();
        var row = all[pad..^pad];
        for (var y = firstRow; y < endRow; y++)
        {
            if (isHalvedY)
            {
                var r0 = GetRow(source, 2L * y, repeatsEdge);
                var r1 = GetRow(source, 2L * y + 1, repeatsEdge);
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = (r0[x] + r1[x]) * 0.5f;
                }
            }
            else
            {
                GetRow(source, y, repeatsEdge).CopyTo(row);
            }
            var result = target.GetRow(y);
            if (!isHalvedX)
            {
                ReadRow(row, (long)left - before.Left, repeatsEdge, result);
                continue;
            }
            all[0] = repeatsEdge ? row[0] : default;
            all[^1] = repeatsEdge ? row[^1] : default;
            var first = 2L * left - before.Left + pad;
            for (var x = 0; x < result.Length; x++, first += 2)
            {
                if (first >= 0 && first + 1 < all.Length)
                {
                    ref readonly var pixels = ref all[(int)first];
                    result[x] = (pixels + Unsafe.Add(ref Unsafe.AsRef(in pixels), 1)) * 0.5f;
                }
                else
                {
                    result[x] = (all[(int)Math.Clamp(first, 0, all.Length - 1)] + all[(int)Math.Clamp(first + 1, 0, all.Length - 1)]) * 0.5f;
                }
            }
        }
    }

    // Each pixel gets 1, 3, 3 and 1 eighths of four, in one direction or in both. Pixel i covers the two from 2 * i on.
    private void Halve(LightSurface source, LightSurface target, bool isHalvedX, bool isHalvedY, bool repeatsEdge, int firstRow, int endRow)
    {
        // Two more pixels at each side of a row are the ones beyond it.
        const int pad = 2;
        var (left, before) = (target.Pixels.Left, source.Pixels);
        _row.UnsafeSetCount(before.Width + 2 * pad);
        var all = _row.AsSpan();
        var row = all[pad..^pad];
        for (var y = firstRow; y < endRow; y++)
        {
            if (isHalvedY)
            {
                MixRows(GetRow(source, 2L * y - 1, repeatsEdge), GetRow(source, 2L * y, repeatsEdge), GetRow(source, 2L * y + 1, repeatsEdge), GetRow(source, 2L * y + 2, repeatsEdge), row);
            }
            else
            {
                GetRow(source, y, repeatsEdge).CopyTo(row);
            }
            var result = target.GetRow(y);
            if (!isHalvedX)
            {
                ReadRow(row, (long)left - before.Left, repeatsEdge, result);
                continue;
            }
            all[..pad].Fill(repeatsEdge ? row[0] : default);
            all[^pad..].Fill(repeatsEdge ? row[^1] : default);
            HalveRow(all, 2L * left - 1 - before.Left + pad, result);
        }
    }

    // All pixels before the row are as its first one, and all after it as its last one.
    private static void HalveRow(ReadOnlySpan<Vector4> row, long first, Span<Vector4> result)
    {
        for (var x = 0; x < result.Length; x++, first += 2)
        {
            if (first >= 0 && first + 3 < row.Length)
            {
                ref readonly var pixels = ref row[(int)first];
                result[x] = (pixels + Unsafe.Add(ref Unsafe.AsRef(in pixels), 3)) * 0.125f + (Unsafe.Add(ref Unsafe.AsRef(in pixels), 1) + Unsafe.Add(ref Unsafe.AsRef(in pixels), 2)) * 0.375f;
            }
            else
            {
                result[x] = (Get(row, first) + Get(row, first + 3)) * 0.125f + (Get(row, first + 1) + Get(row, first + 2)) * 0.375f;
            }
        }

        static Vector4 Get(ReadOnlySpan<Vector4> row, long x) => row[(int)Math.Clamp(x, 0, row.Length - 1)];
    }

    private static void MixRows(ReadOnlySpan<Vector4> first, ReadOnlySpan<Vector4> second, ReadOnlySpan<Vector4> third, ReadOnlySpan<Vector4> fourth, Span<Vector4> result)
    {
        first = first[..result.Length];
        second = second[..result.Length];
        third = third[..result.Length];
        fourth = fourth[..result.Length];
        for (var x = 0; x < result.Length; x++)
        {
            result[x] = (first[x] + fourth[x]) * 0.125f + (second[x] + third[x]) * 0.375f;
        }
    }

    private void BlurRows(LightSurface source, LightSurface target, ReadOnlySpan<float> weights, bool repeatsEdge, int firstRow, int endRow)
    {
        // A blur moves light beyond the pixels of its source, so the target can be larger.
        var reach = weights.Length - 1;
        _row.UnsafeSetCount(target.Pixels.Width + 2 * reach);
        var row = _row.AsSpan();
        for (var y = firstRow; y < endRow; y++)
        {
            ReadRow(GetRow(source, y, repeatsEdge), (long)target.Pixels.Left - reach - source.Pixels.Left, repeatsEdge, row);
            BlurRow(row, weights, target.GetRow(y));
        }
    }

    // The row has as many pixels more on each side as there are weights after the first one.
    private static void BlurRow(ReadOnlySpan<Vector4> row, ReadOnlySpan<float> weights, Span<Vector4> result)
    {
        var reach = weights.Length - 1;
        ref var source = ref Unsafe.Add(ref MemoryMarshal.GetReference(row), reach);
        ref var target = ref MemoryMarshal.GetReference(result);
        var x = 0;
        for (; x <= result.Length - 4; x += 4)
        {
            // Four sums at once, because each one waits for its last addition.
            ref var middle = ref Unsafe.Add(ref source, x);
            Vector4 first = middle * weights[0], second = Unsafe.Add(ref middle, 1) * weights[0];
            Vector4 third = Unsafe.Add(ref middle, 2) * weights[0], fourth = Unsafe.Add(ref middle, 3) * weights[0];
            for (var i = 1; i < weights.Length; i++)
            {
                var weight = weights[i];
                ref var before = ref Unsafe.Add(ref middle, -i);
                ref var after = ref Unsafe.Add(ref middle, i);
                first += (before + after) * weight;
                second += (Unsafe.Add(ref before, 1) + Unsafe.Add(ref after, 1)) * weight;
                third += (Unsafe.Add(ref before, 2) + Unsafe.Add(ref after, 2)) * weight;
                fourth += (Unsafe.Add(ref before, 3) + Unsafe.Add(ref after, 3)) * weight;
            }
            Unsafe.Add(ref target, x) = first;
            Unsafe.Add(ref target, x + 1) = second;
            Unsafe.Add(ref target, x + 2) = third;
            Unsafe.Add(ref target, x + 3) = fourth;
        }
        for (; x < result.Length; x++)
        {
            ref var middle = ref Unsafe.Add(ref source, x);
            var sum = middle * weights[0];
            for (var i = 1; i < weights.Length; i++)
            {
                sum += (Unsafe.Add(ref middle, -i) + Unsafe.Add(ref middle, i)) * weights[i];
            }
            Unsafe.Add(ref target, x) = sum;
        }
    }

    private void BlurColumns(LightSurface source, LightSurface target, ReadOnlySpan<float> weights, bool repeatsEdge, int firstRow, int endRow)
    {
        // A source can have fewer columns than the target. If it repeats its edge, all columns beside it are as its last one, so that one is always blurred.
        var (left, columnCount) = (target.Pixels.Left - source.Pixels.Left, source.Pixels.Width);
        var first = Math.Clamp(left, 0, columnCount - 1);
        var count = Math.Clamp(left + target.Pixels.Width, first + 1, columnCount) - first;
        var start = Math.Clamp(first - left, 0, target.Pixels.Width - 1);
        for (var y = firstRow; y < endRow; y++)
        {
            var row = target.GetRow(y);
            var result = row.Slice(start, count);
            Multiply(GetRow(source, y, repeatsEdge).Slice(first, count), weights[0], result);
            for (var i = 1; i < weights.Length; i++)
            {
                AddProduct(GetRow(source, (long)y - i, repeatsEdge).Slice(first, count), GetRow(source, (long)y + i, repeatsEdge).Slice(first, count), weights[i], result);
            }
            row[..start].Fill(repeatsEdge ? result[0] : default);
            row[(start + count)..].Fill(repeatsEdge ? result[^1] : default);
            if (!repeatsEdge && (left >= columnCount || left + target.Pixels.Width <= 0))
            {
                result.Clear(); // Not one column of the source is in the target
            }
        }
    }

    // Each tap reads a 1D or 2D bilinear position along the slanted line and its opposite side.
    [SkipLocalsInit]
    private void BlurSlanted(LightSurface source, LightSurface target, BlurPass blur, bool isRow, bool repeatsEdge, int firstRow, int endRow)
    {
        Span<(float Along, float Across, float Weight)> taps = stackalloc (float, float, float)[BlurFormula.MaxSlantedTaps];
        taps = taps[..BlurFormula.GetSlantedTaps(blur, taps)];
        var left = (long)target.Pixels.Left - source.Pixels.Left;
        for (var y = firstRow; y < endRow; y++)
        {
            var result = target.GetRow(y);
            result.Clear();
            foreach (var (along, across, weight) in taps)
            {
                var firstAlong = MathF.Floor(along);
                var (nearAlong, shareAlong) = ((int)firstAlong, along - firstAlong);
                var firstAcross = MathF.Floor(across);
                var (nearAcross, shareAcross) = ((int)firstAcross, across - firstAcross);
                if (isRow)
                {
                    var w0 = weight * (1 - shareAcross);
                    if (w0 > 0)
                    {
                        AddRowPair(source, y, nearAcross, left + nearAlong, left - nearAlong, w0 * (1 - shareAlong), w0 * shareAlong, repeatsEdge, result);
                    }
                    var w1 = weight * shareAcross;
                    if (w1 > 0)
                    {
                        AddRowPair(source, y, nearAcross + 1, left + nearAlong, left - nearAlong, w1 * (1 - shareAlong), w1 * shareAlong, repeatsEdge, result);
                    }
                }
                else
                {
                    var w0 = weight * (1 - shareAlong);
                    if (w0 > 0)
                    {
                        AddRowPair(source, y, nearAlong, left + nearAcross, left - nearAcross, w0 * (1 - shareAcross), w0 * shareAcross, repeatsEdge, result);
                    }
                    var w1 = weight * shareAlong;
                    if (w1 > 0)
                    {
                        AddRowPair(source, y, nearAlong + 1, left + nearAcross, left - nearAcross, w1 * (1 - shareAcross), w1 * shareAcross, repeatsEdge, result);
                    }
                }
            }
        }
    }

    // Adds (rowPlus[firstPlus + x] + rowMinus[firstMinus + x]) * w0 + (rowPlus[firstPlus + 1 + x] + rowMinus[firstMinus - 1 + x]) * w1.
    private void AddRowPair(LightSurface source, int y, int down, long firstPlus, long firstMinus, float w0, float w1, bool repeatsEdge, Span<Vector4> result)
    {
        var rowPlus = GetRow(source, (long)y + down, repeatsEdge);
        var rowMinus = GetRow(source, (long)y - down, repeatsEdge);
        var maxPlus = w1 > 0 ? rowPlus.Length - 1 : rowPlus.Length;
        var minMinus = w1 > 0 ? 1L : 0L;
        var start = (int)Math.Clamp(Math.Max(-firstPlus, minMinus - firstMinus), 0, result.Length);
        var end = (int)Math.Clamp(Math.Min(maxPlus - firstPlus, rowMinus.Length - firstMinus), start, result.Length);
        if (start > 0)
        {
            var head = result[..start];
            AddRow(rowPlus, firstPlus, repeatsEdge, w0, head);
            AddRow(rowMinus, firstMinus, repeatsEdge, w0, head);
            if (w1 > 0)
            {
                AddRow(rowPlus, firstPlus + 1, repeatsEdge, w1, head);
                AddRow(rowMinus, firstMinus - 1, repeatsEdge, w1, head);
            }
        }
        if (end > start)
        {
            ref var dst = ref Unsafe.Add(ref MemoryMarshal.GetReference(result), start);
            ref var plus = ref Unsafe.Add(ref MemoryMarshal.GetReference(rowPlus), (int)(firstPlus + start));
            ref var minus = ref Unsafe.Add(ref MemoryMarshal.GetReference(rowMinus), (int)(firstMinus + start));
            var count = end - start;
            if (w1 > 0)
            {
                for (var x = 0; x < count; x++)
                {
                    Unsafe.Add(ref dst, x) += (Unsafe.Add(ref plus, x) + Unsafe.Add(ref minus, x)) * w0
                        + (Unsafe.Add(ref plus, x + 1) + Unsafe.Add(ref minus, x - 1)) * w1;
                }
            }
            else
            {
                for (var x = 0; x < count; x++)
                {
                    Unsafe.Add(ref dst, x) += (Unsafe.Add(ref plus, x) + Unsafe.Add(ref minus, x)) * w0;
                }
            }
        }
        if (end < result.Length)
        {
            var tail = result[end..];
            AddRow(rowPlus, firstPlus + end, repeatsEdge, w0, tail);
            AddRow(rowMinus, firstMinus + end, repeatsEdge, w0, tail);
            if (w1 > 0)
            {
                AddRow(rowPlus, firstPlus + 1 + end, repeatsEdge, w1, tail);
                AddRow(rowMinus, firstMinus - 1 + end, repeatsEdge, w1, tail);
            }
        }
    }

    // Adds the pixels of a row from one on. What is before the row and after it is transparent, or as its first and its last pixel.
    private static void AddRow(ReadOnlySpan<Vector4> row, long first, bool repeatsEdge, float weight, Span<Vector4> result)
    {
        var start = (int)Math.Clamp(-first, 0, result.Length);
        var end = (int)Math.Clamp(row.Length - first, start, result.Length);
        if (repeatsEdge)
        {
            AddColor(row[0] * weight, result[..start]);
            AddColor(row[^1] * weight, result[end..]);
        }
        if (end > start)
        {
            result = result[start..end];
            row = row.Slice((int)(first + start), result.Length);
            for (var x = 0; x < result.Length; x++)
            {
                result[x] += row[x] * weight;
            }
        }

        static void AddColor(Vector4 color, Span<Vector4> result)
        {
            foreach (ref var pixel in result)
            {
                pixel += color;
            }
        }
    }

    private static void Multiply(ReadOnlySpan<Vector4> row, float weight, Span<Vector4> result)
    {
        row = row[..result.Length];
        for (var x = 0; x < result.Length; x++)
        {
            result[x] = row[x] * weight;
        }
    }

    private static void AddProduct(ReadOnlySpan<Vector4> above, ReadOnlySpan<Vector4> below, float weight, Span<Vector4> result)
    {
        above = above[..result.Length];
        below = below[..result.Length];
        for (var x = 0; x < result.Length; x++)
        {
            result[x] += (above[x] + below[x]) * weight;
        }
    }

    /// <summary>
    /// Reads pixels of the target from the last picture of a blur. In a direction in which it was halved, a cubic B-spline gives a smooth picture without
    /// the small pixels: each pixel mixes four of them.
    /// </summary>
    /// <param name="blur">The blur. Its picture has all pixels that are read, or what is beyond them is transparent or repeated.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them get a color too.</param>
    /// <param name="cell">Gets the colors, as <see cref="TileBlendKernels"/> has them.</param>
    [SkipLocalsInit]
    public static void ReadCell(in CellBlur blur, int left, int top, TileBox box, Span<float> cell)
    {
        if (blur.IsFast && (blur.HalvingsX > 0 || blur.HalvingsY > 0))
        {
            ReadCellLinear(blur, left, top, box, cell);
            return;
        }
        // First the columns of the cell, in each row of the picture that it needs. These are the most without a halving. With one, there are 12.
        const int maxCount = TileSize;
        Span<Vector4> rows = stackalloc Vector4[TileSize * maxCount], pixels = stackalloc Vector4[maxCount], colors = stackalloc Vector4[TileSize * TileSize];
        Span<SplinePlace> columnPlaces = stackalloc SplinePlace[TileSize], rowPlaces = stackalloc SplinePlace[TileSize];
        var (top4, end4) = (box.Top & ~3, (box.LastRow | 3) + 1);
        columnPlaces = columnPlaces[..(box.LastColumn + 1 - box.Left)];
        rowPlaces = rowPlaces[..(end4 - top4)];
        var (firstColumn, columnCount) = blur.HalvingsX == 0 ? (left + box.Left, columnPlaces.Length) : GetPlaces(left + box.Left, blur.HalvingsX, shift: 0, columnPlaces);
        var (firstRow, rowCount) = blur.HalvingsY == 0 ? (top + top4, rowPlaces.Length) : GetPlaces(top + top4, blur.HalvingsY, shift: 0, rowPlaces);
        for (var i = 0; i < rowCount; i++)
        {
            var row = Read(blur, firstColumn, (long)firstRow + i, pixels[..columnCount]);
            for (var x = 0; x < columnPlaces.Length; x++)
            {
                ref readonly var place = ref columnPlaces[x];
                rows[x * maxCount + i] = blur.HalvingsX == 0 ? row[x] : Mix(place, row.Slice(place.First, 4));
            }
        }
        for (var x = 0; x < columnPlaces.Length; x++)
        {
            var column = rows.Slice(x * maxCount, rowCount);
            var result = colors.Slice((box.Left + x) * TileSize + top4, rowPlaces.Length);
            if (blur.HalvingsY == 0)
            {
                column.CopyTo(result);
                continue;
            }
            for (var y = 0; y < result.Length; y++)
            {
                ref readonly var place = ref rowPlaces[y];
                result[y] = Mix(place, column.Slice(place.First, 4));
            }
        }
        TileBlendKernels.WriteColumns(colors, box, cell);
    }

    // Fast bilinear upsampling, matching GPU ReadLayer (1/256 place rounding).
    [SkipLocalsInit]
    private static void ReadCellLinear(in CellBlur blur, int left, int top, TileBox box, Span<float> cell)
    {
        const int maxCount = TileSize;
        Span<Vector4> rows = stackalloc Vector4[TileSize * maxCount], pixels = stackalloc Vector4[maxCount], colors = stackalloc Vector4[TileSize * TileSize];
        Span<LinearPlace> columnPlaces = stackalloc LinearPlace[TileSize], rowPlaces = stackalloc LinearPlace[TileSize];
        var (top4, end4) = (box.Top & ~3, (box.LastRow | 3) + 1);
        columnPlaces = columnPlaces[..(box.LastColumn + 1 - box.Left)];
        rowPlaces = rowPlaces[..(end4 - top4)];
        var (firstColumn, columnCount) = blur.HalvingsX == 0 ? (left + box.Left, columnPlaces.Length) : GetLinearPlaces(left + box.Left, blur.HalvingsX, shift: 0, columnPlaces);
        var (firstRow, rowCount) = blur.HalvingsY == 0 ? (top + top4, rowPlaces.Length) : GetLinearPlaces(top + top4, blur.HalvingsY, shift: 0, rowPlaces);
        for (var i = 0; i < rowCount; i++)
        {
            var row = Read(blur, firstColumn, (long)firstRow + i, pixels[..columnCount]);
            for (var x = 0; x < columnPlaces.Length; x++)
            {
                if (blur.HalvingsX == 0)
                {
                    rows[x * maxCount + i] = row[x];
                }
                else
                {
                    ref readonly var place = ref columnPlaces[x];
                    var p0 = row[place.First];
                    rows[x * maxCount + i] = p0 + (row[place.First + 1] - p0) * place.Share;
                }
            }
        }
        for (var x = 0; x < columnPlaces.Length; x++)
        {
            var column = rows.Slice(x * maxCount, rowCount);
            var result = colors.Slice((box.Left + x) * TileSize + top4, rowPlaces.Length);
            if (blur.HalvingsY == 0)
            {
                column.CopyTo(result);
                continue;
            }
            for (var y = 0; y < result.Length; y++)
            {
                ref readonly var place = ref rowPlaces[y];
                var p0 = column[place.First];
                result[y] = p0 + (column[place.First + 1] - p0) * place.Share;
            }
        }
        TileBlendKernels.WriteColumns(colors, box, cell);
    }

    internal struct LinearPlace
    {
        public int First;
        public float Share;
    }

    internal static (int First, int Count) GetLinearPlaces(int start, int halvings, double shift, Span<LinearPlace> places)
    {
        var (scale, all) = (Math.ScaleB(1, -halvings), 0);
        for (var i = 0; i < places.Length; i++)
        {
            // Match GPU ReadLayer: add 0.25/256 bias and round place to 1/256 before taking floor and fraction.
            var place = Math.Floor(((start + i + 0.5 - shift) * scale + 0.25 / 256) * 256 + 0.5) / 256 - 0.5;
            var whole = (int)Math.Floor(place);
            all = i == 0 ? whole : all;
            places[i] = new() { First = whole - all, Share = (float)(place - whole) };
        }
        return (all, places[^1].First + 2);
    }

    // Where a pixel of the target reads the picture: four pixels, and how much of each. Two equal colors must give exactly the same one, so each share says
    // how far the way from one color to another is.
    internal struct SplinePlace
    {
        /// <summary>The first of the four, counted from the first pixel that is needed.</summary>
        public int First;
        public float Near;
        public float Far;
        public float High;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Mix(in SplinePlace place, ReadOnlySpan<Vector4> pixels) => Mix(place, pixels[0], pixels[1], pixels[2], pixels[3]);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector4 Mix(in SplinePlace place, Vector4 first, Vector4 second, Vector4 third, Vector4 fourth)
    {
        Vector4 near = second + (first - second) * place.Near, far = third + (fourth - third) * place.Far;
        return near + (far - near) * place.High;
    }

    /// <summary>Finds the places for some pixels beside each other. They count from the first pixel of the picture that is needed.</summary>
    /// <param name="start">The first of these pixels.</param>
    /// <param name="halvings">How often the picture is halved in this direction.</param>
    /// <param name="shift">How far it is moved. Without a halving, a place between two pixels mixes these two.</param>
    /// <param name="places">Gets the places.</param>
    /// <returns>The first pixel of the picture, and how many are needed.</returns>
    internal static (int First, int Count) GetPlaces(int start, int halvings, double shift, Span<SplinePlace> places)
    {
        var (scale, all) = (Math.ScaleB(1, -halvings), 0);
        for (var i = 0; i < places.Length; i++)
        {
            // The two reads of the GPU are at places that it rounds to 1/256.
            var place = (start + i + 0.5 - shift) * scale - 0.5;
            var whole = Math.Floor(place);
            double share = place - whole, rest = 1 - share, first = rest * rest * rest / 6, last = share * share * share / 6;
            var high = (1 + 3 * share * (1 + share * rest)) / 6 + last;
            all = i == 0 ? (int)whole - 1 : all;
            places[i] = halvings == 0 ? new() { First = (int)whole - 1 - all, High = (float)share }
                : new() { First = (int)whole - 1 - all, Near = Round(first / (1 - high)), Far = Round(last / high), High = (float)high };
        }
        return (all, places[^1].First + 4);

        static float Round(double place) => (float)(Math.Floor(place * 256 + 0.5) / 256);
    }

    // Gets pixels of a row, which can lie beyond the picture.
    private static ReadOnlySpan<Vector4> Read(in CellBlur blur, int left, long y, Span<Vector4> pixels)
    {
        var surface = blur.Surface!;
        var area = surface.Pixels;
        if (y < area.Top || y >= area.Bottom)
        {
            if (!blur.RepeatsEdge)
            {
                pixels.Clear();
                return pixels;
            }
            y = y < area.Top ? area.Top : area.Bottom - 1;
        }
        var row = surface.GetRow((int)y);
        var first = (long)left - area.Left;
        if (first >= 0 && first + pixels.Length <= row.Length)
        {
            return row.Slice((int)first, pixels.Length);
        }
        ReadRow(row, first, blur.RepeatsEdge, pixels);
        return pixels;
    }

    /// <summary>Gets the pixels of a row from one on. What is before the row and after it is transparent, or as its first and its last pixel.</summary>
    internal static void ReadRow(ReadOnlySpan<Vector4> row, long first, bool repeatsEdge, Span<Vector4> pixels)
    {
        var start = (int)Math.Clamp(-first, 0, pixels.Length);
        var end = (int)Math.Clamp(row.Length - first, start, pixels.Length);
        pixels[..start].Fill(repeatsEdge ? row[0] : default);
        if (end > start)
        {
            row.Slice((int)(first + start), end - start).CopyTo(pixels[start..end]);
        }
        pixels[end..].Fill(repeatsEdge ? row[^1] : default);
    }

    // The weight of the pixel in the middle, and the ones of the pixels at each distance from it.
    private static int GetWeights(double variance, Span<float> weights)
    {
        Span<(float Offset, float Weight)> taps = stackalloc (float, float)[BlurFormula.MaxTaps];
        var count = BlurFormula.GetTaps(variance, taps);
        for (var i = 0; i < count; i++)
        {
            var share = taps[i].Offset - 2 * i;
            weights[2 * i] = taps[i].Weight * (1 - share);
            weights[2 * i + 1] = taps[i].Weight * share;
        }
        weights[0] *= 2; // Both places of the first tap have it
        return 2 * count;
    }

    private ReadOnlySpan<Vector4> GetRow(LightSurface source, long y, bool repeatsEdge)
    {
        var (top, bottom, width) = (source.Pixels.Top, source.Pixels.Bottom, source.Pixels.Width);
        if (y >= top && y < bottom)
        {
            return source.GetRow((int)y);
        }
        if (repeatsEdge)
        {
            return source.GetRow(y < top ? top : bottom - 1);
        }
        if (_nothing.Count < width)
        {
            _nothing.UnsafeSetCount(width);
            _nothing.AsSpan().Clear();
        }
        return _nothing.AsSpan()[..width];
    }
}
