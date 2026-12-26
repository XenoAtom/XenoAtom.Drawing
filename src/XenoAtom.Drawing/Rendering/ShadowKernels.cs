// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Computes the shadow of a rounded rectangle for a cell, four pixels at once.</summary>
/// <remarks>
/// <para>
/// These are the formulas of <c>Shadow.glsl</c>, where all lengths are in standard deviations of the blur. Along one direction, the blur of a row of the
/// rectangle is a difference of two normal distributions. Along the other one, it is a sum: the rows between the corners are all the same, and those of
/// the corners need 7 of them.
/// </para>
/// <para>The colors have the layout of a cell of <see cref="TileBlendKernels"/>.</para>
/// </remarks>
internal static class ShadowKernels
{
    private const int TileSize = TileBuilder.TileSize;
    private const int ColumnLength = 4 * TileSize;

    // The rows farther away count with the width of the last one before them. More reach needs more nodes.
    private const float Reach = 2.4f;

    // A frame ends the shadow at 3 standard deviations, and what is left there would be an edge. So the ends of the curve become 0 and 1.
    private const float End = 0.00158f;

    // The places and weights of a sum of Gauss and Legendre with 7 nodes.
    private static ReadOnlySpan<float> Nodes => [-0.94910791f, -0.74153119f, -0.40584515f, 0, 0.40584515f, 0.74153119f, 0.94910791f];

    private static ReadOnlySpan<float> Weights => [0.12948497f, 0.27970539f, 0.38183005f, 0.41795918f, 0.38183005f, 0.27970539f, 0.12948497f];

    /// <summary>Computes the colors of a shadow for pixels of a cell.</summary>
    /// <param name="paint">The shadow.</param>
    /// <param name="allStops">The stops of the frame, where the radii are.</param>
    /// <param name="opacity">What the colors are multiplied by.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them get colors too.</param>
    /// <param name="cell">Gets the colors, multiplied by their alpha.</param>
    [SkipLocalsInit]
    public static void Compute(in GpuPaint paint, ReadOnlySpan<GpuGradientStop> allStops, float opacity, int left, int top, TileBox box, Span<float> cell)
    {
        var target = (GpuPaintTarget)(paint.Flags >> 16);
        var isInner = (GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.InnerShadow;
        var stops = allStops.Slice((int)paint.FirstStop, 2);
        var shape = new Shape(paint.End.X, paint.End.Y, stops[0].Color, stops[1].Color);
        var color = paint.Start * opacity;
        Span<float> changes = stackalloc float[TileSize * TileSize];
        ref var pixels = ref MemoryMarshal.GetReference(cell[..TileBlendKernels.CellLength]);
        ref var masks = ref MemoryMarshal.GetReference(changes);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var x = left + column + 0.5f;
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var y = Vector128.Create(top + row + 0.5f) + Vector128.Create(0f, 1, 2, 3);
                var share = GetShare(
                    Vector128.Create(paint.Matrix.X * x) + y * paint.Matrix.Z + Vector128.Create(paint.Offset.X),
                    Vector128.Create(paint.Matrix.Y * x) + y * paint.Matrix.W + Vector128.Create(paint.Offset.Y),
                    shape);
                var isChanging = Vector128.GreaterThan(share, Vector128<float>.Zero) & Vector128.LessThan(share, Vector128<float>.One);
                (new PixelColors(color) * (isInner ? Vector128<float>.One - share : share)).Store(ref pixels, (nuint)(column * ColumnLength + row));
                isChanging.StoreUnsafe(ref masks, (nuint)(column * TileSize + row));
            }
        }
        if ((target & GpuPaintTarget.Dithered) != 0)
        {
            GradientKernels.AddPattern(cell, box, left, top, target, changes);
        }
    }

    // How much four places get of the rectangle. They count from its middle.
    private static Vector128<float> GetShare(Vector128<float> x, Vector128<float> y, in Shape shape)
    {
        var result = GetShareOfRows(x, y, shape);

        // A NaN becomes 0.
        result = (result - Vector128.Create(End)) * (1 / (1 - 2 * End));
        return Vector128.Min(Vector128.ConditionalSelect(Vector128.GreaterThan(result, Vector128<float>.Zero), result, Vector128<float>.Zero), Vector128<float>.One);
    }

    private static Vector128<float> GetShareOfRows(Vector128<float> x, Vector128<float> y, in Shape shape)
    {
        if (!shape.HasCorners)
        {
            return GetNormal(x - shape.HalfWidth, x + shape.HalfWidth) * GetNormal(y - shape.HalfHeight, y + shape.HalfHeight);
        }

        // Where the sum goes over the columns, the rectangle is turned around the line from its upper left corner.
        var isTurned = IsSumOfColumns(x, y, shape);
        Turn(isTurned, ref x, ref y);
        var (halfWidth, halfHeight) = (shape.HalfWidth, shape.HalfHeight);
        Turn(isTurned, ref halfWidth, ref halfHeight);
        var (topLeft, topRight, bottomRight, bottomLeft) = (shape.TopLeft, shape.TopRight, shape.BottomRight, shape.BottomLeft);
        Turn(isTurned, ref topLeft.X, ref topLeft.Y);
        Turn(isTurned, ref bottomRight.X, ref bottomRight.Y);
        var (otherRight, otherLeft) = (bottomLeft, topRight);
        Turn(isTurned, ref otherRight.X, ref otherRight.Y);
        Turn(isTurned, ref otherLeft.X, ref otherLeft.Y);
        topRight = Radius.Select(isTurned, otherRight, topRight);
        bottomLeft = Radius.Select(isTurned, otherLeft, bottomLeft);

        Vector128<float> top = Vector128.MaxNative(topLeft.Y, topRight.Y), bottom = Vector128.MaxNative(bottomLeft.Y, bottomRight.Y);
        var result = GetNormal(x - halfWidth, x + halfWidth) * GetNormal(y - halfHeight + bottom, y + halfHeight - top);
        result += GetShareOfCorners(x, top - halfHeight - y, halfWidth, topLeft, topRight, top);
        return result + GetShareOfCorners(x, y - halfHeight + bottom, halfWidth, bottomLeft, bottomRight, bottom);
    }

    // Whether the sum goes over the columns, and not over the rows. The edge near the pixel must be steep across them, or it would need more nodes.
    private static Vector128<float> IsSumOfColumns(Vector128<float> x, Vector128<float> y, in Shape shape)
    {
        var isLeft = Vector128.LessThan(x, Vector128<float>.Zero);
        var isTop = Vector128.LessThan(y, Vector128<float>.Zero);
        var radius = Radius.Select(isTop, Radius.Select(isLeft, shape.TopLeft, shape.TopRight), Radius.Select(isLeft, shape.BottomLeft, shape.BottomRight));
        Vector128<float> radiusX = Vector128.MaxNative(radius.X, Vector128.Create(1e-3f)), radiusY = Vector128.MaxNative(radius.Y, Vector128.Create(1e-3f));
        Vector128<float> placeX = Vector128.Abs(x) - shape.HalfWidth + radiusX, placeY = Vector128.Abs(y) - shape.HalfHeight + radiusY;

        // Without a corner that is near, it can still be the one on the other side of a thin shape.
        var isNear = Vector128.GreaterThan(placeX, Vector128<float>.Zero) | Vector128.GreaterThan(placeY, Vector128<float>.Zero);
        if (isNear.AsInt32() == Vector128<int>.Zero)
        {
            return shape.IsSumOfColumns;
        }

        // The nearest point of the corner's curve decides. One step towards it from the middle of the curve is enough: around the center of the circle
        // that has the same bend there. The point is divided by the radii.
        var difference = (radiusX * radiusX - radiusY * radiusY) * 0.35355339f;
        Vector128<float> centerX = difference / radiusX, centerY = -difference / radiusY;
        Vector128<float> wayX = Vector128.MaxNative(placeX, Vector128<float>.Zero) - centerX, wayY = Vector128.MaxNative(placeY, Vector128<float>.Zero) - centerY;
        var scale = GetLength(radiusX * 0.70710678f - centerX, radiusY * 0.70710678f - centerY) / Vector128.MaxNative(GetLength(wayX, wayY), Vector128.Create(1e-6f));
        var nearestX = Vector128.MaxNative((wayX * scale + centerX) / radiusX, Vector128<float>.Zero);
        var nearestY = Vector128.MaxNative((wayY * scale + centerY) / radiusY, Vector128<float>.Zero);
        return Vector128.ConditionalSelect(isNear, Vector128.LessThan(nearestX * radiusY, nearestY * radiusX), shape.IsSumOfColumns);
    }

    // The rows of two corners beside each other. y goes from the start of the corners at 0 to the end of the rectangle at the height of the larger one.
    private static Vector128<float> GetShareOfCorners(Vector128<float> x, Vector128<float> y, Vector128<float> halfWidth, in Radius left, in Radius right, Vector128<float> height)
    {
        var hasCorners = Vector128.GreaterThan(height, Vector128<float>.Zero);
        if (hasCorners.AsInt32() == Vector128<int>.Zero)
        {
            return Vector128<float>.Zero;
        }
        var result = Vector128<float>.Zero;
        var first = Clamp(y - Vector128.Create(Reach), height);
        var end = Clamp(y + Vector128.Create(Reach), height);
        var hasRows = Vector128.LessThan(first, end);
        if (hasRows.AsInt32() != Vector128<int>.Zero)
        {
            // The angle on the larger corner. With it, the width changes smoothly up to the last row.
            var from = VectorMath.Asin(Vector128.MinNative(first / height, Vector128<float>.One));
            var to = VectorMath.Asin(Vector128.MinNative(end / height, Vector128<float>.One));
            Vector128<float> middle = (from + to) * 0.5f, reach = (to - from) * 0.5f;
            for (var i = 0; i < Nodes.Length; i++)
            {
                var angle = middle + reach * Nodes[i];
                var row = height * VectorMath.Sin(angle);
                var distance = row - y;
                var weight = VectorMath.Exp(distance * distance * -0.5f) * VectorMath.Sin(Vector128.Create(MathF.PI / 2) - angle) * Weights[i];
                result += weight * GetShareOfRow(x, halfWidth, left, right, height, row);
            }
            result = result * reach * height * 0.39894228f & hasRows;
        }
        var hasRowsBefore = Vector128.GreaterThan(first, Vector128<float>.Zero);
        if (hasRowsBefore.AsInt32() != Vector128<int>.Zero)
        {
            result += GetNormal(-y, first - y) * GetShareOfRow(x, halfWidth, left, right, height, first) & hasRowsBefore;
        }
        var hasRowsAfter = Vector128.LessThan(end, height);
        if (hasRowsAfter.AsInt32() != Vector128<int>.Zero)
        {
            result += GetNormal(end - y, height - y) * GetShareOfRow(x, halfWidth, left, right, height, end) & hasRowsAfter;
        }
        return result & hasCorners;
    }

    // A row of the rectangle, without what the corners take from it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetShareOfRow(Vector128<float> x, Vector128<float> halfWidth, in Radius left, in Radius right, Vector128<float> height, Vector128<float> row)
        => GetNormal(x - halfWidth + GetCut(right, row - height), x + halfWidth - GetCut(left, row - height));

    // What a corner takes from a row that is so far away from the end of the rectangle.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetCut(in Radius radius, Vector128<float> distance)
    {
        var place = Clamp((distance + radius.Y) / Vector128.MaxNative(radius.Y, Vector128.Create(1e-6f)), Vector128<float>.One);
        return radius.X * (Vector128<float>.One - Vector128.Sqrt(Vector128<float>.One - place * place));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetNormal(Vector128<float> from, Vector128<float> to) => GetNormal(to) - GetNormal(from);

    // The share of a normal distribution that is below a value: Abramowitz and Stegun, 7.1.27, with an error of 0.00025.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetNormal(Vector128<float> value)
    {
        var x = Vector128.Abs(value) * 0.70710678f;
        var rest = x * 0.078108f + Vector128.Create(0.000972f);
        rest = rest * x + Vector128.Create(0.230389f);
        rest = rest * x + Vector128.Create(0.278393f);
        rest = rest * x + Vector128<float>.One;
        rest *= rest;
        rest = Vector128.Create(0.5f) / (rest * rest);
        return Vector128.ConditionalSelect(Vector128.LessThan(value, Vector128<float>.Zero), rest, Vector128<float>.One - rest);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Clamp(Vector128<float> value, Vector128<float> max) => Vector128.MinNative(Vector128.MaxNative(value, Vector128<float>.Zero), max);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetLength(Vector128<float> x, Vector128<float> y) => Vector128.Sqrt(x * x + y * y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Turn(Vector128<float> condition, ref Vector128<float> x, ref Vector128<float> y)
        => (x, y) = (Vector128.ConditionalSelect(condition, y, x), Vector128.ConditionalSelect(condition, x, y));

    // The width and the height of a corner, for four pixels.
    private struct Radius(Vector128<float> x, Vector128<float> y)
    {
        public Vector128<float> X = x;
        public Vector128<float> Y = y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Radius Select(Vector128<float> condition, in Radius left, in Radius right)
            => new(Vector128.ConditionalSelect(condition, left.X, right.X), Vector128.ConditionalSelect(condition, left.Y, right.Y));
    }

    // The rectangle. All four numbers of a vector are the same.
    private readonly struct Shape(float halfWidth, float halfHeight, Vector4 radiusX, Vector4 radiusY)
    {
        public readonly Vector128<float> HalfWidth = Vector128.Create(halfWidth);
        public readonly Vector128<float> HalfHeight = Vector128.Create(halfHeight);
        public readonly Radius TopLeft = new(Vector128.Create(radiusX.X), Vector128.Create(radiusY.X));
        public readonly Radius TopRight = new(Vector128.Create(radiusX.Y), Vector128.Create(radiusY.Y));
        public readonly Radius BottomRight = new(Vector128.Create(radiusX.Z), Vector128.Create(radiusY.Z));
        public readonly Radius BottomLeft = new(Vector128.Create(radiusX.W), Vector128.Create(radiusY.W));

        /// <summary>What <see cref="ShadowKernels.IsSumOfColumns"/> gives far away from the corners.</summary>
        public readonly Vector128<float> IsSumOfColumns = GetMax(radiusX) > GetMax(radiusY) ? Vector128<float>.AllBitsSet : Vector128<float>.Zero;

        public readonly bool HasCorners = GetMax(radiusX) > 0 && GetMax(radiusY) > 0;

        private static float GetMax(Vector4 values) => MathF.Max(MathF.Max(values.X, values.Y), MathF.Max(values.Z, values.W));
    }
}
