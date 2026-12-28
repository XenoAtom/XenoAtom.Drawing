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
        ReadRowOrNothing(map, left, y, pixels);
        var area = surface.Pixels;
        for (var x = 0; x < pixels.Length; x++)
        {
            var color = GetVisibleLight(pixels[x]);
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

    private static void AddNoise(ReadOnlySpan<GpuGradientStop> items, Point32 place, Span<Vector4> pixels)
    {
        const int itemsPerOctave = 3;
        var (count, isFractal) = ((int)items[0].Color.Y, items[0].Color.Z != 0);
        var start = new Vector2(place.X - items[1].Color.X, place.Y - items[1].Color.Y);
        var table = items[(2 + itemsPerOctave * count)..];
        var slopes = table[(NoiseFilter.CellCount / 4)..];
        pixels.Clear();
        var strength = 1f;
        for (var octave = 0; octave < count; octave++, strength /= 2)
        {
            var (step, first, wrap) = (items[2 + itemsPerOctave * octave].Color, items[3 + itemsPerOctave * octave].Color, items[4 + itemsPerOctave * octave].Color);
            for (var x = 0; x < pixels.Length; x++)
            {
                var way = start + new Vector2(x, 0);
                var point = new Vector2(first.X + way.X * step.X + way.Y * step.Z, first.Y + way.X * step.Y + way.Y * step.W);
                var cell = new Vector2(MathF.Floor(point.X), MathF.Floor(point.Y));
                var near = point - cell;
                var far = near - Vector2.One;
                var share = near * near * (new Vector2(3) - 2 * near);
                var (left, right) = (GetCell(cell.X + first.Z, wrap.X, wrap.Z), GetCell(cell.X + 1 + first.Z, wrap.X, wrap.Z));
                var (top, bottom) = (GetCell(cell.Y + first.W, wrap.Y, wrap.W), GetCell(cell.Y + 1 + first.W, wrap.Y, wrap.W));
                left = GetHash(table, left);
                right = GetHash(table, right);
                var above = Vector4.Lerp(GetHeight(table, slopes, left + top, near.X, near.Y), GetHeight(table, slopes, right + top, far.X, near.Y), share.X);
                var below = Vector4.Lerp(GetHeight(table, slopes, left + bottom, near.X, far.Y), GetHeight(table, slopes, right + bottom, far.X, far.Y), share.X);
                var noise = Vector4.Lerp(above, below, share.Y);
                pixels[x] += (isFractal ? noise : Vector4.Abs(noise)) * strength;
            }
        }
        foreach (ref var pixel in pixels)
        {
            var color = Vector4.Clamp(isFractal ? (pixel + Vector4.One) * 0.5f : pixel, Vector4.Zero, Vector4.One);
            pixel = color with { W = 1 } * color.W;
        }

        // Of a noise that repeats, a cell behind the last one is one at the beginning. Without this, both numbers are 0.
        static int GetCell(float cell, float first, float count) => (int)(cell >= 0 ? cell - count + first : cell + first) & (NoiseFilter.CellCount - 1);

        static int GetHash(ReadOnlySpan<GpuGradientStop> table, int index) => (int)table[(index & (NoiseFilter.CellCount - 1)) / 4].Color[index & 3];

        static Vector4 GetHeight(ReadOnlySpan<GpuGradientStop> table, ReadOnlySpan<GpuGradientStop> slopes, int index, float x, float y)
        {
            var slope = 2 * GetHash(table, index);
            return x * slopes[slope].Color + y * slopes[slope + 1].Color;
        }
    }

    private void ApplyLight(ReadOnlySpan<GpuGradientStop> items, LightSurface? surface, int left, int y, Point32 place, Span<Vector4> pixels)
    {
        // Three rows, with one more pixel at both sides
        var length = pixels.Length + 2;
        var source = GetSource(3 * length);
        for (var i = 0; i < 3; i++)
        {
            ReadRowOrNothing(surface, left - 1L, y + i - 1L, source.Slice(i * length, length));
        }
        var (area, toLayer, start, slopes) = (items[0].Color, items[1].Color, items[2].Color, items[3].Color);
        var (position, axis, color, strengths) = (items[4].Color, items[5].Color, items[6].Color, items[7].Color);
        var (kind, height, strength, exponentOfSpot, exponent) = ((LightSourceKind)position.W, color.W, strengths.X, strengths.Y, strengths.Z);
        var isRowInside = place.Y >= area.Y && place.Y < area.W ? Vector128<float>.AllBitsSet : default;
        var (isFirstRow, isLastRow) = (place.Y == area.Y ? isRowInside : default, place.Y == area.W - 1 ? isRowInside : default);
        var one = Vector128<float>.One;
        var row = Vector128.Create(place.Y - start.Y);
        for (var x = 0; x < pixels.Length; x += Vector128<float>.Count)
        {
            // Beside an edge of the area, the pixel itself stands for the one beyond it, and counts less. Pixels beyond the area know nothing of it.
            var column = Vector128.Create((float)(place.X + x)) + Vector128.Create(0f, 1, 2, 3);
            var isInside = Vector128.GreaterThanOrEqual(column, Vector128.Create(area.X)) & Vector128.LessThan(column, Vector128.Create(area.Z)) & isRowInside;
            Vector128<float> isFirst = Vector128.Equals(column, Vector128.Create(area.X)) & isInside, isLast = Vector128.Equals(column, Vector128.Create(area.Z - 1)) & isInside;
            Vector128<float> isTop = isFirstRow & isInside, isBottom = isLastRow & isInside;
            Vector128<float> hasLeft = Vector128.AndNot(one, isFirst), hasRight = Vector128.AndNot(one, isLast), hasAbove = Vector128.AndNot(one, isTop), hasBelow = Vector128.AndNot(one, isBottom);
            GetAlphas(source[x..], out var aboveLeft, out var above, out var aboveRight);
            GetAlphas(source[(length + x)..], out var middleLeft, out var middle, out var middleRight);
            GetAlphas(source[(2 * length + x)..], out var belowLeft, out var below, out var belowRight);
            var sumX = hasAbove * GetChange(aboveLeft, above, aboveRight, isFirst, isLast) + 2 * GetChange(middleLeft, middle, middleRight, isFirst, isLast)
                + hasBelow * GetChange(belowLeft, below, belowRight, isFirst, isLast);
            var sumY = hasLeft * GetChange(aboveLeft, middleLeft, belowLeft, isTop, isBottom) + 2 * GetChange(above, middle, below, isTop, isBottom)
                + hasRight * GetChange(aboveRight, middleRight, belowRight, isTop, isBottom);
            var slopeX = 2 * sumX / ((hasAbove + hasBelow + Vector128.Create(2f)) * VectorHelper.Max(hasLeft + hasRight, one));
            var slopeY = 2 * sumY / ((hasLeft + hasRight + Vector128.Create(2f)) * VectorHelper.Max(hasAbove + hasBelow, one));
            var normal = new Directions(-(slopeX * slopes.X + slopeY * slopes.Y), -(slopeX * slopes.Z + slopeY * slopes.W), one).Normalize();

            var toLight = new Directions(Vector128.Create(position.X), Vector128.Create(position.Y), Vector128.Create(position.Z));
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
            var isDiffuse = exponent < 0;
            light *= isDiffuse ? normal.Dot(toLight) : PowOrZero(normal.Dot(new Directions(toLight.X, toLight.Y, toLight.Z + one).Normalize()), exponent);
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
