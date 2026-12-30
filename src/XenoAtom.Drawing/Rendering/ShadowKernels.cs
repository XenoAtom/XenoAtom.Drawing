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
/// the corners need 2 to 7 of them.
/// </para>
/// <para>
/// If the sides of the rectangle are horizontal and vertical, all pixels of a row add the same rows of the rectangle, so a cell finds them once for each of
/// its rows. Where the sum goes over the columns, it does the same for its columns.
/// </para>
/// <para>The colors have the layout of a cell of <see cref="TileBlendKernels"/>.</para>
/// </remarks>
internal static class ShadowKernels
{
    private const int TileSize = TileBuilder.TileSize;
    private const int ColumnLength = 4 * TileSize;

    // The pixels of a cell are computed in blocks of 4 x 4.
    private const int BlockSize = 4;

    // The rows farther away count with the width of the last one before them. More reach needs more nodes.
    private const float Reach = 2.4f;

    // What is farther away does not change a pixel by more than 0.0001.
    private const float Distance = 4;

    // The same after the numbers were rounded
    private const float FarDistance = 3.99f;

    // A frame ends the shadow at 3 standard deviations, and what is left there would be an edge. So the ends of the curve become 0 and 1.
    private const float End = 0.00158f;

    // The places and weights of a sum of Gauss and Legendre with 2, 3, 5 and 7 nodes.
    private static ReadOnlySpan<float> Nodes2 => [-0.57735027f, 0.57735027f];

    private static ReadOnlySpan<float> Weights2 => [1, 1];

    private static ReadOnlySpan<float> Nodes3 => [-0.77459667f, 0, 0.77459667f];

    private static ReadOnlySpan<float> Weights3 => [0.55555556f, 0.88888889f, 0.55555556f];

    private static ReadOnlySpan<float> Nodes5 => [-0.90617985f, -0.53846931f, 0, 0.53846931f, 0.90617985f];

    private static ReadOnlySpan<float> Weights5 => [0.23692689f, 0.47862867f, 0.56888889f, 0.47862867f, 0.23692689f];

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
        var color = paint.Start * opacity;
        Span<float> shares = stackalloc float[TileSize * TileSize];
        var size = new Vector2(paint.End.X, paint.End.Y);
        ComputeShares(paint, new Shape(size, stops[0].Color, stops[1].Color), Shape.CreateTurned(size, stops[0].Color, stops[1].Color), left, top, box, shares);

        ref var pixels = ref MemoryMarshal.GetReference(cell[..TileBlendKernels.CellLength]);
        ref var places = ref MemoryMarshal.GetReference(shares);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                ref var place = ref Unsafe.Add(ref places, column * TileSize + row);
                var share = Vector128.LoadUnsafe(ref place);
                (new PixelColors(color) * (isInner ? Vector128<float>.One - share : share)).Store(ref pixels, (nuint)(column * ColumnLength + row));

                // Only what changes gets the pattern
                (Vector128.GreaterThan(share, Vector128<float>.Zero) & Vector128.LessThan(share, Vector128<float>.One)).StoreUnsafe(ref place);
            }
        }
        if ((target & GpuPaintTarget.Dithered) != 0)
        {
            GradientKernels.AddPattern(cell, box, left, top, target, shares);
        }
    }

    // How much the pixels of a cell get of the rectangle, column by column. Up to three more pixels on each side get a number too. The second shape is the
    // first one with rows in place of its columns.
    [SkipLocalsInit]
    private static void ComputeShares(in GpuPaint paint, in Shape shape, in Shape turned, int left, int top, TileBox box, Span<float> shares)
    {
        ref var result = ref MemoryMarshal.GetReference(shares[..(TileSize * TileSize)]);
        var centers = Vector128.Create(0.5f, 1.5f, 2.5f, 3.5f);
        Unsafe.SkipInit(out Sum rows);
        if (paint.Matrix.Y != 0 || paint.Matrix.Z != 0)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var x = left + column + 0.5f;
                for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
                {
                    var y = Vector128.Create((float)(top + row)) + centers;
                    var placeX = Vector128.Create(paint.Matrix.X * x) + y * paint.Matrix.Z + Vector128.Create(paint.Offset.X);
                    var placeY = Vector128.Create(paint.Matrix.Y * x) + y * paint.Matrix.W + Vector128.Create(paint.Offset.Y);
                    var straight = Vector128.LessThanOrEqual(Vector128.Abs(placeX), shape.Straight) | Vector128.LessThanOrEqual(Vector128.Abs(placeY), turned.Straight);
                    if (straight.AsInt32() == Vector128<int>.AllBitsSet)
                    {
                        Finish(shape.Box(placeX) * turned.Box(placeY)).StoreUnsafe(ref result, (nuint)(column * TileSize + row));
                        continue;
                    }
                    var isTurned = IsSumOfColumns(placeX, placeY, shape);
                    var share = Vector128<float>.Zero;
                    if (isTurned.AsInt32() != Vector128<int>.AllBitsSet)
                    {
                        rows.Initialize(placeY, shape);
                        share = rows.GetShare(placeX, shape);
                    }
                    if (isTurned.AsInt32() != Vector128<int>.Zero)
                    {
                        rows.Initialize(placeX, turned);
                        share = Vector128.ConditionalSelect(isTurned, rows.GetShare(placeY, turned), share);
                    }
                    if (straight.AsInt32() != Vector128<int>.Zero)
                    {
                        share = Vector128.ConditionalSelect(straight, shape.Box(placeX) * turned.Box(placeY), share);
                    }
                    Finish(share).StoreUnsafe(ref result, (nuint)(column * TileSize + row));
                }
            }
            return;
        }

        Unsafe.SkipInit(out Sums sumsOfColumns);
        var hasSumOfColumns = 0;
        for (var row = box.Top & ~3; row <= box.LastRow; row += BlockSize)
        {
            var y = (Vector128.Create((float)(top + row)) + centers) * paint.Matrix.W + Vector128.Create(paint.Offset.Y);
            var straightY = Vector128.LessThanOrEqual(Vector128.Abs(y), turned.Straight);
            Vector128<float> boxY = default;
            var hasBoxY = false;
            var hasRows = false;
            for (var column = box.Left & ~3; column <= box.LastColumn; column += BlockSize)
            {
                var x = (Vector128.Create((float)(left + column)) + centers) * paint.Matrix.X + Vector128.Create(paint.Offset.X);
                var straightX = Vector128.LessThanOrEqual(Vector128.Abs(x), shape.Straight);
                ref var first = ref Unsafe.Add(ref result, column * TileSize + row);
                var hasStraight = (straightX | straightY).AsInt32() != Vector128<int>.Zero;
                Vector128<float> boxX = default;
                if (hasStraight)
                {
                    if (!hasBoxY)
                    {
                        boxY = turned.Box(y);
                        hasBoxY = true;
                    }
                    boxX = shape.Box(x);
                    if (straightY.AsInt32() == Vector128<int>.AllBitsSet || straightX.AsInt32() == Vector128<int>.AllBitsSet)
                    {
                        Finish(boxY * boxX[0]).StoreUnsafe(ref first);
                        Finish(boxY * boxX[1]).StoreUnsafe(ref first, TileSize);
                        Finish(boxY * boxX[2]).StoreUnsafe(ref first, 2 * TileSize);
                        Finish(boxY * boxX[3]).StoreUnsafe(ref first, 3 * TileSize);
                        continue;
                    }
                }
                var isTurned0 = IsSumOfColumns(Vector128.Create(x[0]), y, shape);
                var isTurned1 = IsSumOfColumns(Vector128.Create(x[1]), y, shape);
                var isTurned2 = IsSumOfColumns(Vector128.Create(x[2]), y, shape);
                var isTurned3 = IsSumOfColumns(Vector128.Create(x[3]), y, shape);
                Vector128<float> share0 = default, share1 = default, share2 = default, share3 = default;
                if ((isTurned0 & isTurned1 & isTurned2 & isTurned3).AsInt32() != Vector128<int>.AllBitsSet)
                {
                    if (!hasRows)
                    {
                        rows.Initialize(y, shape);
                        hasRows = true;
                    }
                    share0 = rows.GetShare(x[0], shape);
                    share1 = rows.GetShare(x[1], shape);
                    share2 = rows.GetShare(x[2], shape);
                    share3 = rows.GetShare(x[3], shape);
                }
                if ((isTurned0 | isTurned1 | isTurned2 | isTurned3).AsInt32() != Vector128<int>.Zero)
                {
                    var block = column / BlockSize;
                    ref var columns = ref sumsOfColumns[block];
                    if ((hasSumOfColumns & 1 << block) == 0)
                    {
                        columns.Initialize(x, turned);
                        hasSumOfColumns |= 1 << block;
                    }

                    // These are the shares of four columns for each row.
                    var turned0 = columns.GetShare(y[0], turned);
                    var turned1 = columns.GetShare(y[1], turned);
                    var turned2 = columns.GetShare(y[2], turned);
                    var turned3 = columns.GetShare(y[3], turned);
                    Vector128Helper.Transpose(ref turned0, ref turned1, ref turned2, ref turned3);
                    share0 = Vector128.ConditionalSelect(isTurned0, turned0, share0);
                    share1 = Vector128.ConditionalSelect(isTurned1, turned1, share1);
                    share2 = Vector128.ConditionalSelect(isTurned2, turned2, share2);
                    share3 = Vector128.ConditionalSelect(isTurned3, turned3, share3);
                }
                // A block can straddle the start of a corner. Choose per pixel as for slanted sides.
                if (hasStraight)
                {
                    share0 = Vector128.ConditionalSelect(straightY | Vector128.Create(straightX[0]), boxY * boxX[0], share0);
                    share1 = Vector128.ConditionalSelect(straightY | Vector128.Create(straightX[1]), boxY * boxX[1], share1);
                    share2 = Vector128.ConditionalSelect(straightY | Vector128.Create(straightX[2]), boxY * boxX[2], share2);
                    share3 = Vector128.ConditionalSelect(straightY | Vector128.Create(straightX[3]), boxY * boxX[3], share3);
                }
                Finish(share0).StoreUnsafe(ref first);
                Finish(share1).StoreUnsafe(ref first, TileSize);
                Finish(share2).StoreUnsafe(ref first, 2 * TileSize);
                Finish(share3).StoreUnsafe(ref first, 3 * TileSize);
            }
        }
    }

    // Moves the ends of the curve to 0 and 1. A NaN becomes 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Finish(Vector128<float> share)
    {
        share = (share - Vector128.Create(End)) * (1 / (1 - 2 * End));
        return VectorHelper.Min(share & Vector128.GreaterThan(share, Vector128<float>.Zero), Vector128<float>.One);
    }

    // Whether the sum goes over the columns, and not over the rows. The edge near the pixel must be steep across them, or it would need more nodes.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> IsSumOfColumns(Vector128<float> x, Vector128<float> y, in Shape shape)
    {
        if (!shape.HasCorners)
        {
            return Vector128<float>.Zero;
        }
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
        if (shape.IsCircular)
        {
            // On a circle the nearest point is in the direction of the radius from the center.
            return Vector128.ConditionalSelect(isNear, Vector128.LessThan(placeX, placeY), shape.IsSumOfColumns);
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

    // Rows of the rectangle whose sum is the share of four places. The places can be anywhere along the rows.
    private struct Sum
    {
        // The rows between the corners, and for each of two pairs of corners 7 rows and the ones before and after them
        private const int MaxCount = 1 + 2 * 9;

        private int _count;
        private Vectors _weights;
        private Vectors _left;
        private Vectors _right;
        private Vector128<float> _total;
        private Vector128<float> _lastShare;
        private float _lastX;

        /// <summary>Finds the rows.</summary>
        /// <param name="y">The places across the rows.</param>
        /// <param name="shape">The rectangle.</param>
        public void Initialize(Vector128<float> y, in Shape shape)
        {
            _count = 0;
            _total = default;
            _lastX = float.NaN;
            Add(GetNormal(y - shape.HalfHeight + shape.BottomCorners, y + shape.HalfHeight - shape.TopCorners), shape.HalfWidth, shape.HalfWidth);
            AddCorners(shape.TopCorners - shape.HalfHeight - y, shape.HalfWidth, shape.TopLeft, shape.TopRight, shape.TopCorners);
            AddCorners(y - shape.HalfHeight + shape.BottomCorners, shape.HalfWidth, shape.BottomLeft, shape.BottomRight, shape.BottomCorners);
        }

        /// <summary>Gets the shares of four places that are in one line across the rows.</summary>
        /// <param name="x">Where they are along the rows.</param>
        /// <param name="shape">The rectangle.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<float> GetShare(float x, in Shape shape)
        {
            // Far away from the corners, the next place is the same one.
            if (x != _lastX)
            {
                _lastShare = GetShare(Vector128.Create(x), shape);
                _lastX = x;
            }
            return _lastShare;
        }

        /// <summary>Gets the shares of the places.</summary>
        /// <param name="x">Where they are along the rows.</param>
        /// <param name="shape">The rectangle.</param>
        public readonly Vector128<float> GetShare(Vector128<float> x, in Shape shape)
        {
            // How much is on the right side of the left ends of the rows, without what is on the right side of their right ends
            var result = _total;
            var isFar = Vector128.GreaterThan(x + shape.InnerWidth, Vector128.Create(FarDistance));
            if (isFar.AsInt32() != Vector128<int>.AllBitsSet)
            {
                ref readonly var ends = ref _left;
                var sum = Vector128<float>.Zero;
                for (var i = 0; i < _count; i++)
                {
                    sum += _weights[i] * GetNormal(x + ends[i]);
                }
                result = Vector128.ConditionalSelect(isFar, result, sum);
            }
            isFar = Vector128.LessThan(x - shape.InnerWidth, Vector128.Create(-FarDistance));
            if (isFar.AsInt32() != Vector128<int>.AllBitsSet)
            {
                ref readonly var ends = ref _right;
                var sum = Vector128<float>.Zero;
                for (var i = 0; i < _count; i++)
                {
                    sum += _weights[i] * GetNormal(x - ends[i]);
                }
                result -= Vector128.AndNot(sum, isFar);
            }
            return result;
        }

        // The rows of two corners beside each other. y goes from the start of the corners at 0 to the end of the rectangle at the height of the larger one.
        private void AddCorners(Vector128<float> y, Vector128<float> halfWidth, in Radius left, in Radius right, Vector128<float> height)
        {
            if (!(height.ToScalar() > 0) || Vector128.LessThanOrEqualAll(y, Vector128.Create(-Distance)))
            {
                return;
            }
            var first = Clamp(y - Vector128.Create(Reach), height);
            var end = Clamp(y + Vector128.Create(Reach), height);
            var hasRows = Vector128.LessThan(first, end);
            if (hasRows.AsInt32() != Vector128<int>.Zero)
            {
                // The angle on the larger corner. With it, the width changes smoothly up to the last row.
                var from = VectorMath.Asin(Vector128.MinNative(first / height, Vector128<float>.One));
                var to = VectorMath.Asin(Vector128.MinNative(end / height, Vector128<float>.One));
                Vector128<float> middle = (from + to) * 0.5f, reach = (to - from) * 0.5f;
                var scale = reach * height * 0.39894228f & hasRows;
                // Bound every interval by the corner height. Grouping a pixel with other lanes must not change its node count.
                var maxCorner = Vector128.MaxNative(height, Vector128.MaxNative(left.X, right.X));
                ReadOnlySpan<float> nodes;
                ReadOnlySpan<float> weights;
                if (Vector128.LessThanOrEqualAll(maxCorner, Vector128.Create(0.6f)))
                {
                    nodes = Nodes2;
                    weights = Weights2;
                }
                else if (Vector128.LessThanOrEqualAll(maxCorner, Vector128.Create(1.2f)))
                {
                    nodes = Nodes3;
                    weights = Weights3;
                }
                else if (Vector128.LessThanOrEqualAll(maxCorner, Vector128.Create(2.6f)))
                {
                    nodes = Nodes5;
                    weights = Weights5;
                }
                else
                {
                    nodes = Nodes;
                    weights = Weights;
                }
                for (var i = 0; i < nodes.Length; i++)
                {
                    var angle = middle + reach * nodes[i];
                    var sine = VectorMath.Sin(angle);
                    var cosine = Vector128.Sqrt(Vector128.MaxNative(Vector128<float>.One - sine * sine, Vector128<float>.Zero));
                    var row = height * sine;
                    var distance = row - y;
                    var weight = VectorMath.Exp(distance * distance * -0.5f) * cosine * weights[i];
                    AddRow(weight * scale, row - height, halfWidth, left, right);
                }
            }
            var hasBefore = Vector128.GreaterThan(first, Vector128<float>.Zero);
            if (hasBefore.AsInt32() != Vector128<int>.Zero)
            {
                AddRow(GetNormal(-y, first - y) & hasBefore, first - height, halfWidth, left, right);
            }
            var hasAfter = Vector128.LessThan(end, height) & Vector128.GreaterThan(y, Vector128.Create(-Distance));
            if (hasAfter.AsInt32() != Vector128<int>.Zero)
            {
                AddRow(GetNormal(end - y, height - y) & hasAfter, end - height, halfWidth, left, right);
            }
        }

        // Adds a row without what the corners take from it. The distance goes from the end of the rectangle to the row.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void AddRow(Vector128<float> weight, Vector128<float> distance, Vector128<float> halfWidth, in Radius left, in Radius right)
        {
            if (weight != Vector128<float>.Zero)
            {
                Add(weight, halfWidth - left.GetCut(distance), halfWidth - right.GetCut(distance));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Add(Vector128<float> weight, Vector128<float> left, Vector128<float> right)
        {
            _weights[_count] = weight;
            _left[_count] = left;
            _right[_count] = right;
            _total += weight;
            _count++;
        }

        [InlineArray(MaxCount)]
        private struct Vectors
        {
            private Vector128<float> _first;
        }
    }

    [InlineArray(TileSize / BlockSize)]
    private struct Sums
    {
        private Sum _first;
    }

    // The width and the height of a corner, for four pixels.
    private readonly struct Radius(Vector128<float> x, Vector128<float> y)
    {
        public readonly Vector128<float> X = x;
        public readonly Vector128<float> Y = y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Radius Select(Vector128<float> condition, in Radius left, in Radius right)
            => new(Vector128.ConditionalSelect(condition, left.X, right.X), Vector128.ConditionalSelect(condition, left.Y, right.Y));

        /// <summary>Gets what the corner takes from a row that is so far away from the end of the rectangle.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<float> GetCut(Vector128<float> distance)
        {
            var place = Clamp((distance + Y) / Vector128.MaxNative(Y, Vector128.Create(1e-6f)), Vector128<float>.One);
            return X * (Vector128<float>.One - Vector128.Sqrt(Vector128<float>.One - place * place));
        }
    }

    // The rectangle. All four numbers of a vector are the same. The radii are of the corners top left, top right, bottom right and bottom left.
    private readonly struct Shape(Vector2 halfSize, Vector4 radiusX, Vector4 radiusY)
    {
        public readonly Vector128<float> HalfWidth = Vector128.Create(halfSize.X);
        public readonly Vector128<float> HalfHeight = Vector128.Create(halfSize.Y);
        public readonly Radius TopLeft = new(Vector128.Create(radiusX.X), Vector128.Create(radiusY.X));
        public readonly Radius TopRight = new(Vector128.Create(radiusX.Y), Vector128.Create(radiusY.Y));
        public readonly Radius BottomRight = new(Vector128.Create(radiusX.Z), Vector128.Create(radiusY.Z));
        public readonly Radius BottomLeft = new(Vector128.Create(radiusX.W), Vector128.Create(radiusY.W));

        public readonly bool HasCorners = GetMax(radiusX) > 0 && GetMax(radiusY) > 0;

        public readonly bool IsCircular = radiusX == radiusY;

        /// <summary>The height of the larger one of the upper corners.</summary>
        public readonly Vector128<float> TopCorners = Vector128.Create(GetMax(radiusX) > 0 ? MathF.Max(radiusY.X, radiusY.Y) : 0);

        /// <summary>The height of the larger one of the lower corners.</summary>
        public readonly Vector128<float> BottomCorners = Vector128.Create(GetMax(radiusX) > 0 ? MathF.Max(radiusY.Z, radiusY.W) : 0);

        /// <summary>Half of the width without the corners.</summary>
        public readonly Vector128<float> InnerWidth = Vector128.Create(halfSize.X - GetMax(radiusX));

        /// <summary>The share along a row when no corner is near.</summary>
        public Vector128<float> Box(Vector128<float> x) => GetNormal(x - HalfWidth, x + HalfWidth);

        /// <summary>Along a row, how far from its middle the corners are at least four standard deviations away (negative if none).</summary>
        public readonly Vector128<float> Straight = Vector128.Create(halfSize.X - GetMax(radiusX) - Distance);

        /// <summary>What <see cref="ShadowKernels.IsSumOfColumns"/> gives far away from the corners.</summary>
        public readonly Vector128<float> IsSumOfColumns = GetMax(radiusX) > GetMax(radiusY) ? Vector128<float>.AllBitsSet : Vector128<float>.Zero;

        /// <summary>Creates a rectangle, turned around the line from its upper left corner: its rows are the columns of the other one.</summary>
        public static Shape CreateTurned(Vector2 halfSize, Vector4 radiusX, Vector4 radiusY) => new(new(halfSize.Y, halfSize.X), Turn(radiusY), Turn(radiusX));

        private static Vector4 Turn(Vector4 radii) => new(radii.X, radii.W, radii.Z, radii.Y);

        private static float GetMax(Vector4 values) => MathF.Max(MathF.Max(values.X, values.Y), MathF.Max(values.Z, values.W));
    }
}
