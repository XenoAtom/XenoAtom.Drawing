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
/// A gradient has <see cref="GradientPieces"/>, as the shaders for Vulkan read them, so both renderers have the same colors. They have the layout of a cell
/// of <see cref="TileBlendKernels"/>.
/// </remarks>
internal static class GradientKernels
{
    private const int TileSize = TileBuilder.TileSize;
    private const int ColumnLength = 4 * TileSize;

    // The smallest number that is not denormal. A color with less alpha is nothing.
    private const float MinAlpha = 1.17549435e-38f;

    // An ordered pattern of 8 x 8 pixels with the numbers from -63/128 to 63/128, column by column, in steps of a target with 8 bits and of one with 10.
    private static readonly float[] s_patternOf8Bits = CreatePattern(255);
    private static readonly float[] s_patternOf10Bits = CreatePattern(1023);

    /// <summary>Computes the colors of a gradient for pixels of a cell.</summary>
    /// <param name="paint">The gradient.</param>
    /// <param name="allStops">The stops of the frame, where its pieces are.</param>
    /// <param name="opacity">What the colors are multiplied by.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them get colors too.</param>
    /// <param name="cell">Gets the colors, multiplied by their alpha.</param>
    [SkipLocalsInit]
    public static void Compute(in GpuPaint paint, ReadOnlySpan<GpuGradientStop> allStops, float opacity, int left, int top, TileBox box, Span<float> cell)
    {
        // Each step goes through the pixels on its own. The JIT would not inline all formulas into one loop.
        var gradient = GradientPieces.ReadRecords(allStops[(int)paint.FirstStop..], (int)paint.End.X);
        var target = (GpuPaintTarget)(paint.Flags >> 16);
        Span<float> places = stackalloc float[TileSize * TileSize];
        Span<float> masks = stackalloc float[TileSize * TileSize];
        cell = cell[..TileBlendKernels.CellLength];
        var (lowest, highest) = ComputePlaces(paint, left, top, box, places, masks);

        // The places become a mask for the pixels where the colors change. Most cells are in one piece.
        var piece = gradient.Find(lowest);
        if (piece == gradient.Find(highest))
        {
            ComputeColors(gradient.Pieces[piece], opacity, target, box, places, cell);
        }
        else
        {
            ComputeColors(gradient, opacity, target, box, places, cell);
        }
        if ((GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.RadialStops)
        {
            Keep(cell, places, box, masks);
        }
        if ((target & GpuPaintTarget.Dithered) != 0)
        {
            AddPattern(cell, box, left, top, target, places);
        }
    }

    // The place of each pixel in the gradient, and for two circles whether it has one. Returns the lowest place and the highest one.
    private static (float Lowest, float Highest) ComputePlaces(in GpuPaint paint, int left, int top, TileBox box, Span<float> places, Span<float> masks)
    {
        var kind = (GpuPaintKind)(paint.Flags & 0xFF);
        var spread = (GradientSpread)((paint.Flags >> 8) & 0xF);
        ref var firstPlace = ref MemoryMarshal.GetReference(places);
        ref var firstMask = ref MemoryMarshal.GetReference(masks);
        var (low, high) = (Vector128.Create(float.PositiveInfinity), Vector128.Create(float.NegativeInfinity));
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var x = left + column + 0.5f;
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                // The middles of four pixels that are below each other, in the space of the paint
                var y = Vector128.Create(top + row + 0.5f) + Vector128.Create(0f, 1, 2, 3);
                var place = Vector128.Create(paint.Matrix.X * x) + y * paint.Matrix.Z + Vector128.Create(paint.Offset.X);
                var i = (nuint)(column * TileSize + row);
                if (kind != GpuPaintKind.LinearStops)
                {
                    var positionY = Vector128.Create(paint.Matrix.Y * x) + y * paint.Matrix.W + Vector128.Create(paint.Offset.Y);
                    if (kind == GpuPaintKind.RadialStops)
                    {
                        // A pixel without a place must not make the range larger.
                        place = GetPlaceBetweenCircles(place, positionY, paint.Start, out var hasPlace) & hasPlace;
                        hasPlace.StoreUnsafe(ref firstMask, i);
                    }
                    else
                    {
                        place = kind == GpuPaintKind.CircleStops ? GetDistance(place, positionY) : VectorMath.GetTurns(place, positionY);
                        place = place * paint.Start.X + Vector128.Create(paint.Start.Y);
                    }
                }

                // Two stops at the start are a hard change there, which a place before it must not see. What is no number is before all stops.
                place = spread == GradientSpread.Pad
                    ? Vector128.ConditionalSelect(Vector128.Equals(place, place), place, Vector128.Create(-GradientPieces.MaxPlace))
                    : GetPlaceInGradient(place, spread);
                place.StoreUnsafe(ref firstPlace, i);
                low = Vector128.MinNative(low, place);
                high = Vector128.MaxNative(high, place);
            }
        }
        low = Vector128.MinNative(low, Vector128.Shuffle(low, Vector128.Create(2, 3, 0, 1)));
        high = Vector128.MaxNative(high, Vector128.Shuffle(high, Vector128.Create(2, 3, 0, 1)));
        return (Math.Min(low[0], low[1]), Math.Max(high[0], high[1]));
    }

    // The colors of a cell in one piece. Each place becomes a mask for a color that changes there.
    private static void ComputeColors(in GradientPiece piece, float opacity, GpuPaintTarget target, TileBox box, Span<float> places, Span<float> cell)
    {
        var isClipped = (target & GpuPaintTarget.Clipped) != 0;
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var firstPlace = ref MemoryMarshal.GetReference(places);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                ref var place = ref Unsafe.Add(ref firstPlace, column * TileSize + row);
                var share = GetShare(Vector128.LoadUnsafe(ref place), Vector128.Create(piece.Start), Vector128.Create(piece.Scale));
                (GetColors(piece, share, isClipped) * Vector128.Create(opacity)).Store(ref pixels, (nuint)(column * ColumnLength + row));
                IsChanging(share).StoreUnsafe(ref place);
            }
        }
    }

    // The same for a cell in several pieces.
    private static void ComputeColors(in GradientRecords gradient, float opacity, GpuPaintTarget target, TileBox box, Span<float> places, Span<float> cell)
    {
        var isClipped = (target & GpuPaintTarget.Clipped) != 0;
        var pieces = gradient.Pieces;
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var firstPlace = ref MemoryMarshal.GetReference(places);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                ref var firstOfFour = ref Unsafe.Add(ref firstPlace, column * TileSize + row);
                var place = Vector128.LoadUnsafe(ref firstOfFour);
                ref readonly var first = ref pieces[gradient.Find(place[0])];
                ref readonly var second = ref pieces[gradient.Find(place[1])];
                ref readonly var third = ref pieces[gradient.Find(place[2])];
                ref readonly var fourth = ref pieces[gradient.Find(place[3])];
                PixelColors colors;
                Vector128<float> share;
                if (Unsafe.AreSame(in first, in second) && Unsafe.AreSame(in first, in third) && Unsafe.AreSame(in first, in fourth))
                {
                    share = GetShare(place, Vector128.Create(first.Start), Vector128.Create(first.Scale));
                    colors = GetColors(first, share, isClipped);
                }
                else
                {
                    share = GetShare(place, Vector128.Create(first.Start, second.Start, third.Start, fourth.Start),
                        Vector128.Create(first.Scale, second.Scale, third.Scale, fourth.Scale));
                    colors = PixelColors.FromPixels(first.GetColor(place[0], isClipped), second.GetColor(place[1], isClipped), third.GetColor(place[2], isClipped),
                        fourth.GetColor(place[3], isClipped));
                }
                (colors * Vector128.Create(opacity)).Store(ref pixels, (nuint)(column * ColumnLength + row));
                IsChanging(share).StoreUnsafe(ref firstOfFour);
            }
        }
    }

    // How far places are in their piece, from 0 to 1. NaN becomes 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetShare(Vector128<float> place, Vector128<float> start, Vector128<float> scale)
    {
        var share = (place - start) * scale;
        return Vector128.MinNative(share & Vector128.GreaterThan(share, Vector128<float>.Zero), Vector128<float>.One);
    }

    // At the start and the end of a piece, the color does not change any more, or another piece begins.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> IsChanging(Vector128<float> share)
        => Vector128.GreaterThan(share, Vector128<float>.Zero) & Vector128.LessThan(share, Vector128<float>.One);

    // GradientPiece.GetColor for four pixels
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors GetColors(in GradientPiece piece, Vector128<float> share, bool isClipped)
    {
        var alpha = share * piece.Color1.W + Vector128.Create(piece.Color0.W);
        var red = ((share * piece.Color3.X + Vector128.Create(piece.Color2.X)) * share + Vector128.Create(piece.Color1.X)) * share + Vector128.Create(piece.Color0.X);
        var green = ((share * piece.Color3.Y + Vector128.Create(piece.Color2.Y)) * share + Vector128.Create(piece.Color1.Y)) * share + Vector128.Create(piece.Color0.Y);
        var blue = ((share * piece.Color3.Z + Vector128.Create(piece.Color2.Z)) * share + Vector128.Create(piece.Color1.Z)) * share + Vector128.Create(piece.Color0.Z);
        if (isClipped)
        {
            var zero = Vector128<float>.Zero;
            red = Vector128.MinNative(Vector128.MaxNative(red, zero), alpha);
            green = Vector128.MinNative(Vector128.MaxNative(green, zero), alpha);
            blue = Vector128.MinNative(Vector128.MaxNative(blue, zero), alpha);
        }
        return new(red, green, blue, alpha);
    }

    // The pixels whose bits are not set become transparent, and do not change.
    private static void Keep(Span<float> cell, Span<float> changes, TileBox box, ReadOnlySpan<float> masks)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var firstChange = ref MemoryMarshal.GetReference(changes);
        ref var firstMask = ref MemoryMarshal.GetReference(masks);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var (i, j) = ((nuint)(column * ColumnLength + row), (nuint)(column * TileSize + row));
                var mask = Vector128.LoadUnsafe(ref firstMask, j);
                var colors = PixelColors.Load(ref pixels, i);
                colors.Keep(mask);
                colors.Store(ref pixels, i);
                (Vector128.LoadUnsafe(ref firstChange, j) & mask).StoreUnsafe(ref firstChange, j);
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
                (colors * Vector128.Create(factor)).Store(ref pixels, i);
            }
        }
    }

    /// <summary>Gives all pixels one color, multiplied by the alpha that they have.</summary>
    /// <param name="cell">The colors.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    /// <param name="color">What the target gets for an alpha of 1.</param>
    public static void SetColor(Span<float> cell, TileBox box, Vector4 color)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        var (red, green, blue, alpha) = (Vector128.Create(color.X), Vector128.Create(color.Y), Vector128.Create(color.Z), Vector128.Create(color.W));
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                var share = PixelColors.Load(ref pixels, i).Alpha;
                new PixelColors(red * share, green * share, blue * share, alpha * share).Store(ref pixels, i);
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

    private static float[] CreatePattern(float steps)
    {
        var pattern = new float[64];
        for (var i = 0; i < pattern.Length; i++)
        {
            pattern[i] = GetPattern(i / 8, i % 8) / steps;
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

    // The distance from the center. The square of a larger number could be infinite.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetDistance(Vector128<float> x, Vector128<float> y)
    {
        (x, y) = (LimitPosition(x), LimitPosition(y));
        return Vector128.Sqrt(x * x + y * y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> LimitPosition(Vector128<float> position)
        => Vector128.MinNative(Vector128.MaxNative(position, Vector128.Create(-1e15f)), Vector128.Create(1e15f));

    // The place between two circles, and whether there is one. The start is at (0, 0), and the end on the axis of x. A circle at the place t has its
    // center at t * way and the radius r(t) = radius + t * growth, and the pixel is on it if (x - t * way)^2 + y^2 = r(t)^2. That is
    // factor * t^2 - 2 * middle * t + rest = 0. The larger t with a radius that is not negative wins, because its circle is drawn last.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetPlaceBetweenCircles(Vector128<float> x, Vector128<float> y, Vector4 circles, out Vector128<float> hasPlace)
    {
        float way = circles.X, growth = circles.Y, radius = circles.Z, factor = circles.W;
        var zero = Vector128<float>.Zero;
        (x, y) = (LimitPosition(x), LimitPosition(y));
        var middle = x * way + Vector128.Create(radius * growth);
        var rest = x * x + y * y - Vector128.Create(radius * radius);
        var atCenter = x * growth + Vector128.Create(way * radius);
        var discriminant = atCenter * atCenter - y * factor * y;
        hasPlace = Vector128.GreaterThanOrEqual(discriminant, zero);

        var root = Vector128.Sqrt(discriminant & hasPlace);
        var sum = Vector128.ConditionalSelect(Vector128.LessThan(middle, zero), middle - root, middle + root);
        var second = Vector128.AndNot(rest / sum, Vector128.Equals(sum, zero));
        var first = factor != 0 ? sum / Vector128.Create(factor) : second;
        Vector128<float> large = VectorHelper.Max(first, second), small = VectorHelper.Min(first, second);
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
        else
        {
            // At the tip, way is one and both roots are x. Rounding them can make the radius negative.
            var tip = Vector128.Equals(y, zero) & Vector128.Equals(atCenter, zero);
            place = Vector128.ConditionalSelect(tip, x, place);
            hasPlace |= tip;
        }
        return place;
    }

    /// <summary>Turns colors in linear light into what the target gets.</summary>
    /// <param name="cell">The colors, multiplied by their alpha.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    /// <param name="target">What the target gets. A pattern against bands is not added here.</param>
    public static void ToTarget(Span<float> cell, TileBox box, GpuPaintTarget target)
    {
        bool isEncoded = (target & GpuPaintTarget.Encoded) != 0, isClipped = (target & GpuPaintTarget.Clipped) != 0;
        if (!isEncoded && !isClipped)
        {
            return;
        }
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        if (!isEncoded)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
                {
                    var i = (nuint)(column * ColumnLength + row);
                    var colors = PixelColors.Load(ref pixels, i);
                    var alpha = Clamp(colors.Alpha);
                    colors = new(
                        VectorHelper.Min(VectorHelper.Max(colors.Red, Vector128<float>.Zero), alpha),
                        VectorHelper.Min(VectorHelper.Max(colors.Green, Vector128<float>.Zero), alpha),
                        VectorHelper.Min(VectorHelper.Max(colors.Blue, Vector128<float>.Zero), alpha),
                        alpha);
                    colors.Keep(Vector128.GreaterThanOrEqual(alpha, Vector128.Create(MinAlpha)));
                    colors.Store(ref pixels, i);
                }
            }
            return;
        }
        ref var lines = ref SrgbLines.Reference;
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                var colors = PixelColors.Load(ref pixels, i);
                var alpha = colors.Alpha;
                if (Vector128.EqualsAll(alpha, Vector128<float>.One))
                {
                    Vector128<float> r = colors.Red, g = colors.Green, b = colors.Blue;
                    var smallest = Vector128.MinNative(Vector128.MinNative(r, g), b);
                    var largest = Vector128.MaxNative(Vector128.MaxNative(r, g), b);
                    Vector128<float> er = SrgbLines.Encode(r, ref lines), eg = SrgbLines.Encode(g, ref lines), eb = SrgbLines.Encode(b, ref lines);
                    if (!isClipped && (Vector128.LessThan(smallest, Vector128<float>.Zero) | Vector128.GreaterThan(largest, Vector128<float>.One)) != Vector128<float>.Zero)
                    {
                        (er, eg, eb) = (SrgbLines.EncodeOutside(r, er), SrgbLines.EncodeOutside(g, eg), SrgbLines.EncodeOutside(b, eb));
                    }
                    new PixelColors(er, eg, eb, alpha).Store(ref pixels, i);
                    continue;
                }
                Vector128<float> red = colors.Red / alpha, green = colors.Green / alpha, blue = colors.Blue / alpha;
                var (light, minVal, maxVal) = (new PixelColors(red, green, blue, alpha), Vector128.MinNative(Vector128.MinNative(red, green), blue), Vector128.MaxNative(Vector128.MaxNative(red, green), blue));
                (red, green, blue) = (SrgbLines.Encode(red, ref lines), SrgbLines.Encode(green, ref lines), SrgbLines.Encode(blue, ref lines));

                // An image can have colors that are larger than their alpha, or outside of sRGB. Only a pixel without alpha has NaN, and it is cleared below.
                if (!isClipped && (Vector128.LessThan(minVal, Vector128<float>.Zero) | Vector128.GreaterThan(maxVal, Vector128<float>.One)) != Vector128<float>.Zero)
                {
                    (red, green, blue) = (SrgbLines.EncodeOutside(light.Red, red), SrgbLines.EncodeOutside(light.Green, green), SrgbLines.EncodeOutside(light.Blue, blue));
                }
                colors = new(red * alpha, green * alpha, blue * alpha, alpha);
                colors.Keep(Vector128.GreaterThanOrEqual(alpha, Vector128.Create(MinAlpha)));
                colors.Store(ref pixels, i);
            }
        }
    }

    /// <summary>Adds the pattern against bands to a paint, where its colors change.</summary>
    /// <param name="cell">The colors, multiplied by their alpha.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them can change too.</param>
    /// <param name="left">The column of the target where the cell begins.</param>
    /// <param name="top">Its row.</param>
    /// <param name="target">What the target gets, with how many bits it has.</param>
    /// <param name="changes">For each pixel, column by column, a number whose bits are all set where the colors change.</param>
    public static void AddPattern(Span<float> cell, TileBox box, int left, int top, GpuPaintTarget target, ReadOnlySpan<float> changes)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var masks = ref MemoryMarshal.GetReference(changes);
        ref var pattern = ref GetPatternOfTarget(target);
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
                PixelColors.Select(isChanging, AddPattern(colors, GetPatternOfPixels(ref pattern, left + column, top + row), target), colors).Store(ref pixels, i);
            }
        }
    }

    /// <summary>Adds the pattern against bands to a finished layer, where it is not empty.</summary>
    /// <param name="cell">The colors, multiplied by their alpha.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them can change too.</param>
    /// <param name="left">The column of the target where the cell begins.</param>
    /// <param name="top">Its row.</param>
    /// <param name="target">What the target gets, with how many bits it has.</param>
    public static void AddPattern(Span<float> cell, TileBox box, int left, int top, GpuPaintTarget target)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell[..TileBlendKernels.CellLength]);
        ref var pattern = ref GetPatternOfTarget(target);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var i = (nuint)(column * ColumnLength + row);
                var colors = PixelColors.Load(ref pixels, i);
                var hasColor = Vector128.GreaterThan(colors.Alpha, Vector128<float>.Zero);
                if (hasColor.AsInt32() != Vector128<int>.Zero)
                {
                    PixelColors.Select(hasColor, AddPattern(colors, GetPatternOfPixels(ref pattern, left + column, top + row), target), colors).Store(ref pixels, i);
                }
            }
        }
    }

    private static ref float GetPatternOfTarget(GpuPaintTarget target)
        => ref MemoryMarshal.GetArrayDataReference((target & GpuPaintTarget.Dithered8) != 0 ? s_patternOf8Bits : s_patternOf10Bits);

    // The pattern of four pixels below each other. The first row is a multiple of 4.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetPatternOfPixels(ref float pattern, int column, int row)
        => Vector128.LoadUnsafe(ref pattern, (nuint)((column & 7) * 8 + (row & 4)));

    // Moves colors by less than half a step of the final target. In linear light, a step depends on how bright the pixel gets. What
    // is below is not known. It can be brighter and have larger steps, up to the ones of white, and black has nothing to take away. The part that is
    // missing goes into the alpha, and is never too much.
    // When clipped, each result is between 0 and 1, whatever the colors are. When unclipped, colors outside of sRGB keep their range while alpha stays in 0 to 1.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors AddPattern(in PixelColors colors, Vector128<float> pattern, GpuPaintTarget target)
    {
        var one = Vector128<float>.One;
        Vector128<float> red = pattern, green = pattern, blue = pattern, alpha = default;
        if ((target & GpuPaintTarget.Encoded) == 0)
        {
            var largest = Vector128.MaxNative(Vector128.MaxNative(colors.Red, colors.Green), colors.Blue);
            (red, green, blue, alpha) = (GetStep(colors.Red), GetStep(colors.Green), GetStep(colors.Blue), GetStep(largest + (one - colors.Alpha)));
            alpha = pattern * (alpha - Vector128.MaxNative(Vector128.MaxNative(red, green), blue));
            (red, green, blue) = (pattern * red, pattern * green, pattern * blue);
        }
        (red, green, blue) = (colors.Red + red, colors.Green + green, colors.Blue + blue);
        if ((target & GpuPaintTarget.Clipped) != 0)
        {
            var below = one - colors.Alpha + alpha + Vector128.MinNative(Vector128.MinNative(Vector128.MinNative(red, green), blue), Vector128<float>.Zero);
            return new(Clamp(red), Clamp(green), Clamp(blue), Clamp(one - below));
        }
        return new(red, green, blue, Clamp(colors.Alpha - alpha));
    }

    // How much light a step of the target is. The mix of a mode can be a little less than 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetStep(Vector128<float> light) => GradientPieces.GetStep(Vector128.MaxNative(light, Vector128<float>.Zero));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Clamp(Vector128<float> value)
        => Vector128.MinNative(value & Vector128.GreaterThan(value, Vector128<float>.Zero), Vector128<float>.One);
}
