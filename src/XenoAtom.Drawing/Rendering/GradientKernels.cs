// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Computes the colors of gradients for a cell, four pixels at once.</summary>
/// <remarks>
/// The formulas are the exact ones that the docs of the gradients describe. The renderer for the GPU may take a shorter way, and its colors are within
/// one step of 255. The colors have the layout of a cell of <see cref="TileBlendKernels"/>.
/// </remarks>
internal static class GradientKernels
{
    private const int TileSize = TileBuilder.TileSize;
    private const int ColumnLength = 4 * TileSize;

    // Up to here, all stops are compared with four places at once. Then a search for each place is faster.
    private const int MaxComparedStops = 16;

    // The smallest number that is not denormal. A color with less alpha is nothing.
    private const float MinAlpha = 1.17549435e-38f;

    // An ordered pattern of 8 x 8 pixels with the numbers from -63/128 to 63/128, column by column.
    private static readonly float[] s_pattern = CreatePattern();

    /// <summary>Computes the colors of a gradient for pixels of a cell.</summary>
    /// <param name="paint">The gradient.</param>
    /// <param name="allStops">The stops of the frame.</param>
    /// <param name="opacity">What the colors are multiplied by.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them get colors too.</param>
    /// <param name="cell">Gets the colors, multiplied by their alpha.</param>
    [SkipLocalsInit]
    public static void Compute(in GpuPaint paint, ReadOnlySpan<GpuGradientStop> allStops, float opacity, int left, int top, TileBox box, Span<float> cell)
    {
        // Each step goes through the pixels on its own. The JIT would not inline all formulas into one loop.
        var stops = (GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.LinearGradient ? default : allStops.Slice((int)paint.FirstStop, (int)paint.End.X);
        var target = (GpuPaintTarget)(paint.Flags >> 16);
        Span<float> changes = stackalloc float[TileSize * TileSize];
        cell = cell[..TileBlendKernels.CellLength];
        ComputeColors(paint, stops, left, top, box, cell, changes);
        ToTarget(cell, box, (GpuPaintSpace)((paint.Flags >> 12) & 0xF), target);
        if (opacity != 1)
        {
            Multiply(cell, box, opacity);
        }
        if ((target & GpuPaintTarget.Dithered) != 0)
        {
            AddPattern(cell, box, left, top, target, changes);
        }
    }

    // The colors in the space of the paint, and a mask for the pixels where they change.
    private static void ComputeColors(in GpuPaint paint, ReadOnlySpan<GpuGradientStop> stops, int left, int top, TileBox box, Span<float> cell, Span<float> changes)
    {
        var kind = (GpuPaintKind)(paint.Flags & 0xFF);
        var spread = (GradientSpread)((paint.Flags >> 8) & 0xF);
        var hasTwoColors = paint.Start != paint.End;
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var masks = ref MemoryMarshal.GetReference(changes);
        var firstRow = box.Top & ~3;
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var x = left + column + 0.5f;
            for (var row = firstRow; row <= box.LastRow; row += 4)
            {
                // The middles of four pixels that are below each other, in the space of the paint
                var y = Vector128.Create(top + row + 0.5f) + Vector128.Create(0f, 1, 2, 3);
                var positionX = Vector128.Create(paint.Matrix.X * x) + y * paint.Matrix.Z + Vector128.Create(paint.Offset.X);
                PixelColors colors;
                Vector128<float> isChanging;
                if (kind == GpuPaintKind.LinearGradient)
                {
                    var place = GetPlaceInGradient(positionX, spread);
                    isChanging = hasTwoColors ? Vector128.GreaterThan(place, Vector128<float>.Zero) & Vector128.LessThan(place, Vector128<float>.One) : default;
                    colors = PixelColors.Mix(new(paint.Start), new(paint.End), place);
                }
                else
                {
                    var place = positionX;
                    var hasColor = Vector128<float>.AllBitsSet;
                    if (kind != GpuPaintKind.LinearStops)
                    {
                        var positionY = Vector128.Create(paint.Matrix.Y * x) + y * paint.Matrix.W + Vector128.Create(paint.Offset.Y);
                        place = kind == GpuPaintKind.RadialStops
                            ? GetPlaceBetweenCircles(positionX, positionY, paint.Start, out hasColor)
                            : VectorMath.GetTurns(positionX, positionY) * paint.Start.X + Vector128.Create(paint.Start.Y);
                    }

                    // Two stops at the start are a hard change there, which a place before it must not see.
                    place = spread == GradientSpread.Pad ? place : GetPlaceInGradient(place, spread);
                    colors = GetColorsOfStops(stops, place, out isChanging);
                    colors.Keep(hasColor);
                    isChanging &= hasColor;
                }
                colors.Store(ref pixels, (nuint)(column * ColumnLength + row));
                isChanging.StoreUnsafe(ref masks, (nuint)(column * TileSize + row));
            }
        }
    }

    /// <summary>Multiplies colors by an opacity.</summary>
    /// <param name="cell">The colors.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    /// <param name="factor">The opacity.</param>
    public static void Multiply(Span<float> cell, TileBox box, float factor)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                var colors = PixelColors.Load(ref pixels, i);
                new PixelColors(colors.Red * factor, colors.Green * factor, colors.Blue * factor, colors.Alpha * factor).Store(ref pixels, i);
            }
        }
    }

    /// <summary>Gets the number of the pattern for a pixel. The renderer for Vulkan has the same pattern.</summary>
    internal static float GetPattern(int column, int row)
    {
        int x = column, y = column ^ row;
        var order = (y & 1) << 5 | (x & 1) << 4 | (y & 2) << 2 | (x & 2) << 1 | (y & 4) >> 1 | (x & 4) >> 2;
        return (order - 31.5f) / 64;
    }

    private static float[] CreatePattern()
    {
        var pattern = new float[64];
        for (var i = 0; i < pattern.Length; i++)
        {
            pattern[i] = GetPattern(i / 8, i % 8);
        }
        return pattern;
    }

    // Where places are between the start (0) and the end (1). NaN becomes 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetPlaceInGradient(Vector128<float> place, GradientSpread spread)
    {
        if (spread == GradientSpread.Repeat)
        {
            // At each end, the last color wins over the first one.
            place = Vector128.ConditionalSelect(Vector128.GreaterThan(place, Vector128<float>.Zero),
                place - Vector128.Ceiling(place) + Vector128<float>.One, place - Vector128.Floor(place));
        }
        else if (spread == GradientSpread.Reflect)
        {
            place = Vector128.Abs(place - Vector128.Round(place * 0.5f) * 2);
        }
        place &= Vector128.GreaterThan(place, Vector128<float>.Zero);
        return Vector128.MinNative(place, Vector128<float>.One);
    }

    // The place between two circles, and whether there is one. The start is at (0, 0), and the end on the axis of x. A circle at the place t has its
    // center at t * way and the radius r(t) = radius + t * growth, and the pixel is on it if (x - t * way)^2 + y^2 = r(t)^2. That is
    // factor * t^2 - 2 * middle * t + rest = 0. The larger t with a radius that is not negative wins, because its circle is drawn last.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetPlaceBetweenCircles(Vector128<float> x, Vector128<float> y, Vector4 circles, out Vector128<float> hasPlace)
    {
        float way = circles.X, growth = circles.Y, radius = circles.Z, factor = circles.W;
        var (zero, limit) = (Vector128<float>.Zero, Vector128.Create(1e15f));
        x = Vector128.MinNative(Vector128.MaxNative(x, -limit), limit);
        y = Vector128.MinNative(Vector128.MaxNative(y, -limit), limit);
        var middle = x * way + Vector128.Create(radius * growth);
        var rest = x * x + y * y - Vector128.Create(radius * radius);
        var discriminant = x * growth + Vector128.Create(way * radius);
        discriminant = discriminant * discriminant - y * factor * y;
        hasPlace = Vector128.GreaterThanOrEqual(discriminant, zero);

        var root = Vector128.Sqrt(discriminant & hasPlace);
        var sum = Vector128.ConditionalSelect(Vector128.LessThan(middle, zero), middle - root, middle + root);
        var second = Vector128.AndNot(rest / sum, Vector128.Equals(sum, zero));
        var first = factor != 0 ? sum / Vector128.Create(factor) : second;
        Vector128<float> large = Vector128.Max(first, second), small = Vector128.Min(first, second);
        if (factor < 0)
        {
            return growth > 0 ? large : small; // One circle is in the other, so only one of both radii is positive
        }
        var isLarge = Vector128.GreaterThanOrEqual(large * growth + Vector128.Create(radius), zero);
        var place = Vector128.ConditionalSelect(isLarge, large, small);
        hasPlace &= Vector128.GreaterThanOrEqual(place * growth + Vector128.Create(radius), zero);
        if (factor == 0)
        {
            // The circles touch in one point, and this is the line across it. The point itself is on all of them.
            var isOnLine = Vector128.Equals(middle, zero);
            place = Vector128.ConditionalSelect(isOnLine, Vector128.Create(growth > 0 ? 1 : -radius / growth), place);
            hasPlace = Vector128.ConditionalSelect(isOnLine, Vector128.Equals(y, zero), hasPlace);
        }
        return place;
    }

    // The colors at places that already repeat, and whether they change there.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors GetColorsOfStops(ReadOnlySpan<GpuGradientStop> stops, Vector128<float> place, out Vector128<float> isChanging)
    {
        // The first stop behind each place
        Vector128<int> next;
        if (stops.Length <= MaxComparedStops)
        {
            next = Vector128.Create(stops.Length);
            foreach (ref readonly var stop in stops)
            {
                next += Vector128.GreaterThan(Vector128.Create(stop.Offset), place).AsInt32();
            }
        }
        else
        {
            next = Vector128.Create(FindNext(stops, place[0]), FindNext(stops, place[1]), FindNext(stops, place[2]), FindNext(stops, place[3]));
        }

        var index = next.ToScalar();
        if (next != Vector128.Create(index))
        {
            return GetColorsOfDifferentStops(stops, place, next, out isChanging);
        }
        if (index == 0 || index == stops.Length)
        {
            isChanging = default;
            return new(stops[index == 0 ? 0 : index - 1].Color);
        }
        ref readonly var from = ref stops[index - 1];
        ref readonly var to = ref stops[index];
        isChanging = from.Color != to.Color ? Vector128<float>.AllBitsSet : default;
        return PixelColors.Mix(new(from.Color), new(to.Color), (place - Vector128.Create(from.Offset)) / Vector128.Create(to.Offset - from.Offset));
    }

    private static int FindNext(ReadOnlySpan<GpuGradientStop> stops, float place)
    {
        int low = 0, high = stops.Length;
        while (low < high)
        {
            var middle = (low + high) >> 1;
            if (stops[middle].Offset > place)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }
        return low;
    }

    // The same math as for equal stops.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static PixelColors GetColorsOfDifferentStops(ReadOnlySpan<GpuGradientStop> stops, Vector128<float> place, Vector128<int> next, out Vector128<float> isChanging)
    {
        PixelColors from = default, to = default;
        Vector128<float> start = default, length = default;
        Vector128<int> changes = default;
        for (var i = 0; i < Vector128<float>.Count; i++)
        {
            var index = next[i];
            ref readonly var first = ref stops[Math.Max(index - 1, 0)];
            ref readonly var second = ref stops[Math.Min(index, stops.Length - 1)];
            from.Set(i, first.Color);
            to.Set(i, second.Color);
            changes = changes.WithElement(i, first.Color != second.Color ? -1 : 0);

            // Before the first stop and behind the last one, both are the same.
            var isBetween = index > 0 && index < stops.Length;
            start = start.WithElement(i, isBetween ? first.Offset : place[i]);
            length = length.WithElement(i, isBetween ? second.Offset - first.Offset : 1);
        }
        isChanging = changes.AsSingle();
        return PixelColors.Mix(from, to, (place - start) / length);
    }

    /// <summary>Turns colors in some space into what the target gets.</summary>
    /// <param name="cell">The colors, multiplied by their alpha.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    /// <param name="space">The space of the colors.</param>
    /// <param name="target">What the target gets. A pattern against bands is not added here.</param>
    public static void ToTarget(Span<float> cell, TileBox box, GpuPaintSpace space, GpuPaintTarget target)
    {
        bool isEncoded = (target & GpuPaintTarget.Encoded) != 0, isClipped = (target & GpuPaintTarget.Clipped) != 0;
        if (space == (isEncoded ? GpuPaintSpace.Srgb : GpuPaintSpace.Linear) && !isClipped)
        {
            return;
        }
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                var colors = PixelColors.Load(ref pixels, i);
                var alpha = colors.Alpha;
                Vector128<float> red = colors.Red / alpha, green = colors.Green / alpha, blue = colors.Blue / alpha;
                if (space == GpuPaintSpace.Oklab)
                {
                    var longCone = red + green * 0.39633778f + blue * 0.21580376f;
                    var mediumCone = red - green * 0.10556135f - blue * 0.06385417f;
                    var shortCone = red - green * 0.08948418f - blue * 1.2914855f;
                    longCone = longCone * longCone * longCone;
                    mediumCone = mediumCone * mediumCone * mediumCone;
                    shortCone = shortCone * shortCone * shortCone;
                    red = longCone * 4.0767416f - mediumCone * 3.3077116f + shortCone * 0.23096990f;
                    green = mediumCone * 2.6097574f - longCone * 1.2684380f - shortCone * 0.34131938f;
                    blue = shortCone * 1.7076147f - longCone * 0.0041960761f - mediumCone * 0.70341861f;
                }
                if (isEncoded && space != GpuPaintSpace.Srgb)
                {
                    (red, green, blue) = (VectorMath.EncodeSrgb(red), VectorMath.EncodeSrgb(green), VectorMath.EncodeSrgb(blue));
                }
                else if (!isEncoded && space == GpuPaintSpace.Srgb)
                {
                    (red, green, blue) = (VectorMath.DecodeSrgb(red), VectorMath.DecodeSrgb(green), VectorMath.DecodeSrgb(blue));
                }
                if (isClipped)
                {
                    (red, green, blue) = (Clamp(red), Clamp(green), Clamp(blue));
                }
                colors = new(red * alpha, green * alpha, blue * alpha, alpha);
                colors.Keep(Vector128.GreaterThanOrEqual(alpha, Vector128.Create(MinAlpha)));
                colors.Store(ref pixels, i);
            }
        }
    }

    // Moves colors by less than half a step of the final target, where they change. In linear light, a step depends on how bright the pixel gets. What
    // is below is not known. It can be brighter and have larger steps, up to the ones of white, and black has nothing to take away. The part that is
    // missing goes into the alpha, and is never too much.
    private static void AddPattern(Span<float> cell, TileBox box, int left, int top, GpuPaintTarget target, ReadOnlySpan<float> changes)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var masks = ref MemoryMarshal.GetReference(changes);
        ref var allPatterns = ref MemoryMarshal.GetArrayDataReference(s_pattern);
        var one = Vector128<float>.One;
        var steps = Vector128.Create((target & GpuPaintTarget.Dithered8) != 0 ? 255f : 1023f);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var isChanging = Vector128.LoadUnsafe(ref masks, (nuint)(column * TileSize + row));
                if (isChanging.AsInt32() == Vector128<int>.Zero)
                {
                    continue;
                }
                var i = (nuint)(column * ColumnLength + row);
                var colors = PixelColors.Load(ref pixels, i);
                var pattern = Vector128.LoadUnsafe(ref allPatterns, (nuint)(((left + column) & 7) * 8 + ((top + row) & 4))) / steps;
                Vector128<float> red = pattern, green = pattern, blue = pattern, alpha = default;
                if ((target & GpuPaintTarget.Encoded) == 0)
                {
                    var largest = Vector128.Max(Vector128.Max(colors.Red, colors.Green), colors.Blue);
                    (red, green, blue, alpha) = (GetStep(colors.Red), GetStep(colors.Green), GetStep(colors.Blue), GetStep(largest + (one - colors.Alpha)));
                    alpha = pattern * (alpha - Vector128.Max(Vector128.Max(red, green), blue));
                    (red, green, blue) = (pattern * red, pattern * green, pattern * blue);
                }
                (red, green, blue) = (colors.Red + red, colors.Green + green, colors.Blue + blue);
                var below = one - colors.Alpha + alpha + Vector128.Min(Vector128.Min(Vector128.Min(red, green), blue), Vector128<float>.Zero);
                PixelColors.Select(isChanging, new(Clamp(red), Clamp(green), Clamp(blue), Clamp(one - below)), colors).Store(ref pixels, i);
            }
        }
    }

    // How much light a step of the target is: the derivative of the curve of sRGB. Below the limit of the power, it is the one of the line.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetStep(Vector128<float> light)
        => Vector128.Max(VectorMath.Pow(Vector128.MaxNative(light, Vector128.Create(0.0001f)), 0.58333333f) * 2.275f, Vector128.Create(1 / 12.92f));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Clamp(Vector128<float> value)
        => Vector128.MinNative(value & Vector128.GreaterThan(value, Vector128<float>.Zero), Vector128<float>.One);

    // The colors of four pixels
    private struct PixelColors(Vector128<float> red, Vector128<float> green, Vector128<float> blue, Vector128<float> alpha)
    {
        public Vector128<float> Red = red;
        public Vector128<float> Green = green;
        public Vector128<float> Blue = blue;
        public Vector128<float> Alpha = alpha;

        public PixelColors(Vector4 color) : this(Vector128.Create(color.X), Vector128.Create(color.Y), Vector128.Create(color.Z), Vector128.Create(color.W))
        {
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static PixelColors Load(ref float pixels, nuint index)
            => new(Vector128.LoadUnsafe(ref pixels, index), Vector128.LoadUnsafe(ref pixels, index + TileSize), Vector128.LoadUnsafe(ref pixels, index + 2 * TileSize),
                Vector128.LoadUnsafe(ref pixels, index + 3 * TileSize));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static PixelColors Mix(in PixelColors from, in PixelColors to, Vector128<float> amount)
        {
            var rest = Vector128<float>.One - amount;
            return new(from.Red * rest + to.Red * amount, from.Green * rest + to.Green * amount, from.Blue * rest + to.Blue * amount, from.Alpha * rest + to.Alpha * amount);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static PixelColors Select(Vector128<float> condition, in PixelColors left, in PixelColors right)
            => new(Vector128.ConditionalSelect(condition, left.Red, right.Red), Vector128.ConditionalSelect(condition, left.Green, right.Green),
                Vector128.ConditionalSelect(condition, left.Blue, right.Blue), Vector128.ConditionalSelect(condition, left.Alpha, right.Alpha));

        public void Set(int index, Vector4 color)
        {
            Red = Red.WithElement(index, color.X);
            Green = Green.WithElement(index, color.Y);
            Blue = Blue.WithElement(index, color.Z);
            Alpha = Alpha.WithElement(index, color.W);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Keep(Vector128<float> mask)
        {
            Red &= mask;
            Green &= mask;
            Blue &= mask;
            Alpha &= mask;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void Store(ref float pixels, nuint index)
        {
            Red.StoreUnsafe(ref pixels, index);
            Green.StoreUnsafe(ref pixels, index + TileSize);
            Blue.StoreUnsafe(ref pixels, index + 2 * TileSize);
            Alpha.StoreUnsafe(ref pixels, index + 3 * TileSize);
        }
    }
}
