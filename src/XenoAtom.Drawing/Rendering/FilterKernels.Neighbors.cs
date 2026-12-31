// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// The operations from FilterOperation.Largest on. FilterNeighbors.glsl has the same formulas.
internal sealed partial class FilterKernels
{
    // The softness of the edge of a cone, as in browsers: the cosine of the angle changes by so much.
    private const float EdgeOfCone = 0.016f;

    // Puts the color of an operation on the stack. Returns the number of its items. The place is the one of the first pixel, from the first one of the pass on.
    private int ReadNeighbors(ReadOnlySpan<GpuGradientStop> items, LightSurface? first, LightSurface? second, int left, int y, Point32 place, Span<Vector4> pixels)
    {
        ref readonly var item = ref items[0];
        switch ((FilterOperation)item.Offset)
        {
            case FilterOperation.Largest or FilterOperation.Smallest:
                var (picture, isColumn) = ((int)item.Color.W / 2, ((int)item.Color.W & 1) != 0);
                ReadWindow(item.Color, Get(picture), (FilterOperation)item.Offset == FilterOperation.Largest, isColumn, left, y, pixels);
                return 1;
            case FilterOperation.Kernel:
                items = items[..(int)item.Color.X];
                ApplyKernel(items, Get((int)items[1].Color.W), left, y, pixels);
                return items.Length;
            case FilterOperation.Light:
                const int itemsOfLight = 8;
                ApplyLight(items[..itemsOfLight], Get((int)items[itemsOfLight - 1].Color.W), left, y, place, pixels);
                return itemsOfLight;
            case FilterOperation.Displace:
                Displace(items, Get((int)items[1].Color.X), Get((int)items[1].Color.Y), left, y, pixels);
                return 2;
            default:
                items = items[..(int)item.Color.X];
                AddNoise(items, place, pixels);
                return items.Length;
        }

        LightSurface? Get(int picture) => picture switch { 0 => first, 1 => second, _ => null };
    }

    // The list for the pixels that a row reads.
    private Span<Vector4> GetSource(int count)
    {
        _source.UnsafeSetCount(count);
        _sourceCount = Math.Max(_sourceCount, count);
        return _source.AsSpan();
    }

    // Nothing is there without a picture.
    private static void ReadRowOrNothing(LightSurface? surface, long left, long y, Span<Vector4> pixels)
    {
        if (surface is null)
        {
            pixels.Clear();
            return;
        }
        ReadRow(surface, repeatsEdge: false, left, y, pixels);
    }

    private void ReadWindow(Vector4 window, LightSurface? surface, bool isLargest, bool isColumn, int left, int y, Span<Vector4> pixels)
    {
        // Pixels of a row that are far apart are read for themselves, and not all between them.
        var (first, last, step) = ((int)window.X, (int)window.Y, (int)window.Z);
        var isApart = isColumn || step >= pixels.Length;
        var source = GetSource(pixels.Length + (isApart ? 0 : last - first));
        ReadRowOrNothing(surface, left + (long)(isColumn ? 0 : first), y + (long)(isColumn ? first : 0), source);
        source[..pixels.Length].CopyTo(pixels);
        for (var next = first; next < last;)
        {
            next = Math.Min(next + step, last);
            if (isApart)
            {
                ReadRowOrNothing(surface, left + (long)(isColumn ? 0 : next), y + (long)(isColumn ? next : 0), source);
            }
            var others = isApart ? source : source.Slice(next - first, pixels.Length);
            if (isLargest)
            {
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = Vector4.Max(pixels[x], others[x]);
                }
            }
            else
            {
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = Vector4.Min(pixels[x], others[x]);
                }
            }
        }
    }

    private void ApplyKernel(ReadOnlySpan<GpuGradientStop> items, LightSurface? surface, int left, int y, Span<Vector4> pixels)
    {
        const int factorsPerItem = 4;
        var (columns, rows, preservesAlpha) = ((int)items[0].Color.Y, (int)items[0].Color.Z, items[0].Color.W != 0);
        var (firstColumn, firstRow, bias) = ((int)items[1].Color.X, (int)items[1].Color.Y, items[1].Color.Z);
        var source = GetSource(pixels.Length + columns - 1);
        pixels.Clear();
        for (var i = 0; i < columns * rows; i++)
        {
            var column = i % columns;
            if (column == 0)
            {
                if (pixels.Length > 4096)
                {
                    Cancellation?.Check();
                }
                ReadRowOrNothing(surface, left + (long)firstColumn, y + (long)firstRow + i / columns, source);
                if (preservesAlpha)
                {
                    foreach (ref var color in source)
                    {
                        color = GetVisibleLight(color);
                    }
                }
            }
            var factor = items[2 + i / factorsPerItem].Color[i % factorsPerItem];
            var colors = source.Slice(column, pixels.Length);
            for (var x = 0; x < pixels.Length; x++)
            {
                pixels[x] += colors[x] * factor;
            }
        }
        if (!preservesAlpha)
        {
            foreach (ref var pixel in pixels)
            {
                pixel = CutColor(pixel + new Vector4(bias));
            }
            return;
        }
        source = source[..pixels.Length];
        ReadRowOrNothing(surface, left, y, source);
        for (var x = 0; x < pixels.Length; x++)
        {
            pixels[x] = Vector4.Clamp((pixels[x] + new Vector4(bias)) with { W = 1 }, Vector4.Zero, Vector4.One) * source[x].W;
        }
    }

    // The place of each pixel is between four others.
    private void Displace(ReadOnlySpan<GpuGradientStop> items, LightSurface? surface, LightSurface? map, int left, int y, Span<Vector4> pixels)
    {
        var (matrix, channelX, channelY) = (items[0].Color, (int)items[1].Color.Z, (int)items[1].Color.W);
        if (surface is null)
        {
            pixels.Clear();
            return;
        }
        ReadOnlySpan<Vector4> mapRow;
        if (map is not null && map.Pixels is var mapArea && y >= mapArea.Top && y < mapArea.Bottom && left >= mapArea.Left && left + pixels.Length <= mapArea.Right)
        {
            mapRow = map.GetRow(y).Slice(left - mapArea.Left, pixels.Length);
        }
        else
        {
            var mapBuf = GetSource(pixels.Length);
            ReadRowOrNothing(map, left, y, mapBuf);
            mapRow = mapBuf;
        }
        var area = surface.Pixels;
        for (var x = 0; x < pixels.Length; x++)
        {
            var color = GetVisibleLight(mapRow[x]);
            var (moveX, moveY) = (Math.Clamp(color[channelX], 0, 1) - 0.5f, Math.Clamp(color[channelY], 0, 1) - 0.5f);
            var move = RoundPlace(moveX * new Vector2(matrix.X, matrix.Y) + moveY * new Vector2(matrix.Z, matrix.W));
            var whole = new Vector2(MathF.Floor(move.X), MathF.Floor(move.Y));
            var (share, column, row) = (move - whole, left + x + (long)whole.X - area.Left, y + (long)whole.Y - area.Top);
            pixels[x] = Vector4.Lerp(Vector4.Lerp(Get(row, column), Get(row, column + 1), share.X), Vector4.Lerp(Get(row + 1, column), Get(row + 1, column + 1), share.X), share.Y);
        }

        Vector4 Get(long row, long column) => (ulong)row < (ulong)area.Height && (ulong)column < (ulong)area.Width ? surface.GetRow(area.Top + (int)row)[(int)column] : default;
    }

    // Takes the alpha out of a color, and keeps it as the fourth number. Below one step of 8 bits, the color counts in proportion: here it changes other pixels, and
    // of one that nobody can see, it is hardly more than a rounding.
    private static Vector4 GetVisibleLight(Vector4 color) => (color / Math.Max(color.W, 1 / 255f)) with { W = color.W };

    // A half goes up, as in the shaders.
    private static Vector2 RoundPlace(Vector2 place)
    {
        place = place * PlacesPerPixel + new Vector2(0.5f);
        return new Vector2(MathF.Floor(place.X), MathF.Floor(place.Y)) / PlacesPerPixel;
    }

    [SkipLocalsInit]
    private static void AddNoise(ReadOnlySpan<GpuGradientStop> items, Point32 place, Span<Vector4> pixels)
    {
        const int itemsPerOctave = 3;
        var (count, isFractal) = ((int)items[0].Color.Y, items[0].Color.Z != 0);
        var start = new Vector2(place.X - items[1].Color.X, place.Y - items[1].Color.Y);
        var table = items[(2 + itemsPerOctave * count)..];
        var slopes = table[(NoiseFilter.CellCount / 4)..];
        if (count == 0)
        {
            pixels.Clear();
        }
        else
        {
            // Unpack the 256-entry permutation table once per row chunk (avoids repeated Vector4[i & 3] indexing in the inner loop).
            Span<byte> perm = stackalloc byte[NoiseFilter.CellCount];
            for (var i = 0; i < NoiseFilter.CellCount / 4; i++)
            {
                var c = table[i].Color;
                perm[i * 4] = (byte)(int)c.X;
                perm[i * 4 + 1] = (byte)(int)c.Y;
                perm[i * 4 + 2] = (byte)(int)c.Z;
                perm[i * 4 + 3] = (byte)(int)c.W;
            }
            ref var permRef = ref MemoryMarshal.GetReference(perm);
            ref var slopesRef = ref MemoryMarshal.GetReference(slopes);

            var strength = 1f;
            for (var octave = 0; octave < count; octave++, strength /= 2)
            {
                var (step, first, wrap) = (items[2 + itemsPerOctave * octave].Color, items[3 + itemsPerOctave * octave].Color, items[4 + itemsPerOctave * octave].Color);
                var baseX = first.X + start.Y * step.Z;
                var baseY = first.Y + start.Y * step.W;
                if (step.Y == 0f)
                {
                    // Axis-aligned row: Y cell, fractional offsets, and vertical smoothstep weight are constant across the row.
                    var cellY = MathF.Floor(baseY);
                    var nearY = baseY - cellY;
                    var farY = nearY - 1f;
                    var shareY = nearY * nearY * (3f - 2f * nearY);
                    var top = GetCell(cellY + first.W, wrap.Y, wrap.W);
                    var bottom = GetCell(cellY + 1f + first.W, wrap.Y, wrap.W);
                    for (var x = 0; x < pixels.Length; x++)
                    {
                        var pointX = baseX + (start.X + x) * step.X;
                        var cellX = MathF.Floor(pointX);
                        var nearX = pointX - cellX;
                        var farX = nearX - 1f;
                        var shareX = nearX * nearX * (3f - 2f * nearX);
                        var left = Unsafe.Add(ref permRef, GetCell(cellX + first.Z, wrap.X, wrap.Z));
                        var right = Unsafe.Add(ref permRef, GetCell(cellX + 1f + first.Z, wrap.X, wrap.Z));
                        var sLT = 2 * Unsafe.Add(ref permRef, (left + top) & (NoiseFilter.CellCount - 1));
                        var sRT = 2 * Unsafe.Add(ref permRef, (right + top) & (NoiseFilter.CellCount - 1));
                        var sLB = 2 * Unsafe.Add(ref permRef, (left + bottom) & (NoiseFilter.CellCount - 1));
                        var sRB = 2 * Unsafe.Add(ref permRef, (right + bottom) & (NoiseFilter.CellCount - 1));
                        var hLT = nearX * Unsafe.Add(ref slopesRef, sLT).Color + nearY * Unsafe.Add(ref slopesRef, sLT + 1).Color;
                        var hRT = farX * Unsafe.Add(ref slopesRef, sRT).Color + nearY * Unsafe.Add(ref slopesRef, sRT + 1).Color;
                        var hLB = nearX * Unsafe.Add(ref slopesRef, sLB).Color + farY * Unsafe.Add(ref slopesRef, sLB + 1).Color;
                        var hRB = farX * Unsafe.Add(ref slopesRef, sRB).Color + farY * Unsafe.Add(ref slopesRef, sRB + 1).Color;
                        var above = hLT + (hRT - hLT) * shareX;
                        var below = hLB + (hRB - hLB) * shareX;
                        var noise = above + (below - above) * shareY;
                        var term = (isFractal ? noise : Vector4.Abs(noise)) * strength;
                        pixels[x] = octave == 0 ? term : pixels[x] + term;
                    }
                }
                else
                {
                    for (var x = 0; x < pixels.Length; x++)
                    {
                        var wx = start.X + x;
                        var point = new Vector2(baseX + wx * step.X, baseY + wx * step.Y);
                        var cell = new Vector2(MathF.Floor(point.X), MathF.Floor(point.Y));
                        var near = point - cell;
                        var far = near - Vector2.One;
                        var share = near * near * (new Vector2(3) - 2 * near);
                        var left = Unsafe.Add(ref permRef, GetCell(cell.X + first.Z, wrap.X, wrap.Z));
                        var right = Unsafe.Add(ref permRef, GetCell(cell.X + 1 + first.Z, wrap.X, wrap.Z));
                        var top = GetCell(cell.Y + first.W, wrap.Y, wrap.W);
                        var bottom = GetCell(cell.Y + 1 + first.W, wrap.Y, wrap.W);
                        var sLT = 2 * Unsafe.Add(ref permRef, (left + top) & (NoiseFilter.CellCount - 1));
                        var sRT = 2 * Unsafe.Add(ref permRef, (right + top) & (NoiseFilter.CellCount - 1));
                        var sLB = 2 * Unsafe.Add(ref permRef, (left + bottom) & (NoiseFilter.CellCount - 1));
                        var sRB = 2 * Unsafe.Add(ref permRef, (right + bottom) & (NoiseFilter.CellCount - 1));
                        var hLT = near.X * Unsafe.Add(ref slopesRef, sLT).Color + near.Y * Unsafe.Add(ref slopesRef, sLT + 1).Color;
                        var hRT = far.X * Unsafe.Add(ref slopesRef, sRT).Color + near.Y * Unsafe.Add(ref slopesRef, sRT + 1).Color;
                        var hLB = near.X * Unsafe.Add(ref slopesRef, sLB).Color + far.Y * Unsafe.Add(ref slopesRef, sLB + 1).Color;
                        var hRB = far.X * Unsafe.Add(ref slopesRef, sRB).Color + far.Y * Unsafe.Add(ref slopesRef, sRB + 1).Color;
                        var above = Vector4.Lerp(hLT, hRT, share.X);
                        var below = Vector4.Lerp(hLB, hRB, share.X);
                        var noise = Vector4.Lerp(above, below, share.Y);
                        var term = (isFractal ? noise : Vector4.Abs(noise)) * strength;
                        pixels[x] = octave == 0 ? term : pixels[x] + term;
                    }
                }
            }
        }
        foreach (ref var pixel in pixels)
        {
            var color = Vector4.Clamp(isFractal ? (pixel + Vector4.One) * 0.5f : pixel, Vector4.Zero, Vector4.One);
            pixel = color with { W = 1 } * color.W;
        }

        // Of a noise that repeats, a cell behind the last one is one at the beginning. Without this, both numbers are 0.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int GetCell(float cell, float first, float count) => (int)(cell >= 0 ? cell - count + first : cell + first) & (NoiseFilter.CellCount - 1);
    }

    private void ApplyLight(ReadOnlySpan<GpuGradientStop> items, LightSurface? surface, int left, int y, Point32 place, Span<Vector4> pixels)
    {
        // Three rows, with one more pixel at both sides
        var length = pixels.Length + 2;
        ReadOnlySpan<Vector4> row0, row1, row2;
        if (surface is not null
            && surface.Pixels is var surfaceArea
            && y - 1 >= surfaceArea.Top && y + 1 < surfaceArea.Bottom
            && (long)left - 1 >= surfaceArea.Left && (long)left + pixels.Length + 1 <= surfaceArea.Right)
        {
            var offset = left - 1 - surfaceArea.Left;
            row0 = surface.GetRow(y - 1).Slice(offset, length);
            row1 = surface.GetRow(y).Slice(offset, length);
            row2 = surface.GetRow(y + 1).Slice(offset, length);
        }
        else
        {
            var source = GetSource(3 * length);
            for (var i = 0; i < 3; i++)
            {
                ReadRowOrNothing(surface, left - 1L, y + i - 1L, source.Slice(i * length, length));
            }
            row0 = source[..length];
            row1 = source.Slice(length, length);
            row2 = source.Slice(2 * length, length);
        }
        var (area, toLayer, start, slopes) = (items[0].Color, items[1].Color, items[2].Color, items[3].Color);
        var (position, axis, color, strengths) = (items[4].Color, items[5].Color, items[6].Color, items[7].Color);
        var (kind, height, strength, exponentOfSpot, exponent) = ((LightSourceKind)position.W, color.W, strengths.X, strengths.Y, strengths.Z);
        var one = Vector128<float>.One;
        var isDiffuse = exponent < 0;
        var intExponent = !isDiffuse && exponent >= 1f && exponent <= 128f && exponent == (int)exponent ? (int)exponent : 0;

        // Interior fast path for distant lights (depends only on pass geometry/parameters, never on pixel colors).
        var maxSlope = Math.Max(Math.Max(Math.Abs(slopes.X), Math.Abs(slopes.Y)), Math.Max(Math.Abs(slopes.Z), Math.Abs(slopes.W)));
        if (kind == LightSourceKind.Distant && maxSlope < 1e14f
            && place.Y > area.Y && place.Y < area.W - 1
            && place.X > area.X && place.X + pixels.Length < area.Z)
        {
            var distantLight = new Directions(Vector128.Create(position.X), Vector128.Create(position.Y), Vector128.Create(position.Z));
            var distantHalfway = new Directions(distantLight.X, distantLight.Y, distantLight.Z + one).Normalize();
            var quarter = Vector128.Create(0.25f);
            var sx0 = Vector128.Create(-slopes.X);
            var sy0 = Vector128.Create(-slopes.Y);
            var sx1 = Vector128.Create(-slopes.Z);
            var sy1 = Vector128.Create(-slopes.W);
            var strengthV = Vector128.Create(strength);
            var colorR = Vector128.Create(color.X);
            var colorG = Vector128.Create(color.Y);
            var colorB = Vector128.Create(color.Z);
            var lightDir = isDiffuse ? distantLight : distantHalfway;
            for (var x = 0; x < pixels.Length; x += Vector128<float>.Count)
            {
                GetAlphas(row0[x..], out var aboveLeft, out var above, out var aboveRight);
                GetAlphas(row1[x..], out var middleLeft, out _, out var middleRight);
                GetAlphas(row2[x..], out var belowLeft, out var below, out var belowRight);
                var sumX = (aboveRight - aboveLeft) + 2f * (middleRight - middleLeft) + (belowRight - belowLeft);
                var sumY = (belowLeft - aboveLeft) + 2f * (below - above) + (belowRight - aboveRight);
                var slopeX = sumX * quarter;
                var slopeY = sumY * quarter;
                var nx = slopeX * sx0 + slopeY * sy0;
                var ny = slopeX * sx1 + slopeY * sy1;
                var invLen = one / Vector128.Sqrt(nx * nx + ny * ny + one);
                var dot = (nx * lightDir.X + ny * lightDir.Y + lightDir.Z) * invLen;
                var light = strengthV * (isDiffuse ? dot : intExponent > 0 ? PowIntOrZero(dot, intExponent) : PowOrZero(dot, exponent));
                Vector128<float> red = Limit(light * colorR), green = Limit(light * colorG), blue = Limit(light * colorB);
                new PixelColors(red, green, blue, isDiffuse ? one : VectorHelper.Max(VectorHelper.Max(red, green), blue)).CopyTo(ref pixels[x]);
            }
            return;
        }

        var isRowInside = place.Y >= area.Y && place.Y < area.W ? Vector128<float>.AllBitsSet : default;
        var (isFirstRow, isLastRow) = (place.Y == area.Y ? isRowInside : default, place.Y == area.W - 1 ? isRowInside : default);
        var row = Vector128.Create(place.Y - start.Y);
        var distantDir = new Directions(Vector128.Create(position.X), Vector128.Create(position.Y), Vector128.Create(position.Z));
        var distantHalf = kind == LightSourceKind.Distant && !isDiffuse ? new Directions(distantDir.X, distantDir.Y, distantDir.Z + one).Normalize() : default;
        for (var x = 0; x < pixels.Length; x += Vector128<float>.Count)
        {
            // Beside an edge of the area, the pixel itself stands for the one beyond it, and counts less. Pixels beyond the area know nothing of it.
            var column = Vector128.Create((float)(place.X + x)) + Vector128.Create(0f, 1, 2, 3);
            var isInside = Vector128.GreaterThanOrEqual(column, Vector128.Create(area.X)) & Vector128.LessThan(column, Vector128.Create(area.Z)) & isRowInside;
            Vector128<float> isFirst = Vector128.Equals(column, Vector128.Create(area.X)) & isInside, isLast = Vector128.Equals(column, Vector128.Create(area.Z - 1)) & isInside;
            Vector128<float> isTop = isFirstRow & isInside, isBottom = isLastRow & isInside;
            Vector128<float> hasLeft = Vector128.AndNot(one, isFirst), hasRight = Vector128.AndNot(one, isLast), hasAbove = Vector128.AndNot(one, isTop), hasBelow = Vector128.AndNot(one, isBottom);
            GetAlphas(row0[x..], out var aboveLeft, out var above, out var aboveRight);
            GetAlphas(row1[x..], out var middleLeft, out var middle, out var middleRight);
            GetAlphas(row2[x..], out var belowLeft, out var below, out var belowRight);
            var sumX = hasAbove * GetChange(aboveLeft, above, aboveRight, isFirst, isLast) + 2 * GetChange(middleLeft, middle, middleRight, isFirst, isLast)
                + hasBelow * GetChange(belowLeft, below, belowRight, isFirst, isLast);
            var sumY = hasLeft * GetChange(aboveLeft, middleLeft, belowLeft, isTop, isBottom) + 2 * GetChange(above, middle, below, isTop, isBottom)
                + hasRight * GetChange(aboveRight, middleRight, belowRight, isTop, isBottom);
            var slopeX = 2 * sumX / ((hasAbove + hasBelow + Vector128.Create(2f)) * VectorHelper.Max(hasLeft + hasRight, one));
            var slopeY = 2 * sumY / ((hasLeft + hasRight + Vector128.Create(2f)) * VectorHelper.Max(hasAbove + hasBelow, one));
            var normal = new Directions(-(slopeX * slopes.X + slopeY * slopes.Y), -(slopeX * slopes.Z + slopeY * slopes.W), one).Normalize();

            var toLight = distantDir;
            if (kind != LightSourceKind.Distant)
            {
                var way = column - Vector128.Create(start.X);
                toLight = new Directions(
                    toLight.X - (way * toLayer.X + row * toLayer.Z), toLight.Y - (way * toLayer.Y + row * toLayer.W), toLight.Z - middle * height).Normalize();
            }
            var light = Vector128.Create(strength);
            if (kind == LightSourceKind.Spot)
            {
                var cosine = -toLight.Dot(new(Vector128.Create(axis.X), Vector128.Create(axis.Y), Vector128.Create(axis.Z)));
                light *= PowOrZero(cosine, exponentOfSpot) * Limit((cosine - Vector128.Create(axis.W)) * (1 / EdgeOfCone));
            }
            if (isDiffuse)
            {
                light *= normal.Dot(toLight);
            }
            else
            {
                var half = kind == LightSourceKind.Distant ? distantHalf : new Directions(toLight.X, toLight.Y, toLight.Z + one).Normalize();
                var dot = normal.Dot(half);
                light *= intExponent > 0 ? PowIntOrZero(dot, intExponent) : PowOrZero(dot, exponent);
            }
            Vector128<float> red = Limit(light * color.X), green = Limit(light * color.Y), blue = Limit(light * color.Z);
            new PixelColors(red, green, blue, isDiffuse ? one : VectorHelper.Max(VectorHelper.Max(red, green), blue)).CopyTo(ref pixels[x]);
        }

        static Vector128<float> Limit(Vector128<float> value) => VectorHelper.Min(VectorHelper.Max(value, Vector128<float>.Zero), Vector128<float>.One);

        // From one pixel to the next but one. The one in the middle stands for a missing one.
        static Vector128<float> GetChange(Vector128<float> first, Vector128<float> middle, Vector128<float> last, Vector128<float> hasNoFirst, Vector128<float> hasNoLast)
            => Vector128.ConditionalSelect(hasNoLast, middle, last) - Vector128.ConditionalSelect(hasNoFirst, middle, first);

        // Below, a number can be denormal, and its power is wrong.
        static Vector128<float> PowOrZero(Vector128<float> value, float power)
        {
            var isPositive = Vector128.GreaterThan(value, Vector128.Create(Paint.MinAlpha));
            return VectorMath.Pow(Vector128.ConditionalSelect(isPositive, value, Vector128<float>.One), power) & isPositive;
        }

        // Exact binary exponentiation for small integer specular exponents (constant-time in pixel values).
        static Vector128<float> PowIntOrZero(Vector128<float> value, int power)
        {
            var isPositive = Vector128.GreaterThan(value, Vector128.Create(Paint.MinAlpha));
            var baseVal = value & isPositive;
            var result = Vector128<float>.One;
            var p = power;
            while (p > 0)
            {
                if ((p & 1) != 0)
                {
                    result *= baseVal;
                }
                p >>= 1;
                if (p > 0)
                {
                    baseVal *= baseVal;
                }
            }
            return result & isPositive;
        }

        // The alpha of four pixels, and of the ones at the left and at the right of each one.
        static void GetAlphas(ReadOnlySpan<Vector4> row, out Vector128<float> left, out Vector128<float> middle, out Vector128<float> right)
        {
            left = Vector128.Create(row[0].W, row[1].W, row[2].W, row[3].W);
            middle = Vector128.Create(left[1], left[2], left[3], row[4].W);
            right = Vector128.Create(left[2], left[3], middle[3], row[5].W);
        }
    }

    // Four directions, or places.
    private readonly struct Directions(Vector128<float> x, Vector128<float> y, Vector128<float> z)
    {
        public readonly Vector128<float> X = x;
        public readonly Vector128<float> Y = y;
        public readonly Vector128<float> Z = z;

        public Vector128<float> Dot(in Directions other) => X * other.X + Y * other.Y + Z * other.Z;

        // The largest number becomes 1 first, or the squares of large ones would be infinite. Without a length, there is no direction.
        public Directions Normalize()
        {
            var largest = VectorHelper.Max(VectorHelper.Max(Vector128.Abs(X), Vector128.Abs(Y)), VectorHelper.Max(Vector128.Abs(Z), Vector128.Create(Paint.MinAlpha)));
            Directions same = new(X / largest, Y / largest, Z / largest);
            var length = VectorHelper.Max(Vector128.Sqrt(same.Dot(same)), Vector128.Create(Paint.MinAlpha));
            return new(same.X / length, same.Y / length, same.Z / length);
        }
    }
}
