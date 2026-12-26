// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>What a shape covers of a cell.</summary>
internal enum CellPart : byte
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>Some of its pixels, or a part of them.</summary>
    Some,

    /// <summary>All pixels.</summary>
    All,
}

/// <summary>Computes the coverage of a <see cref="GpuShape"/>, with the formula of the shader, for four pixels at once.</summary>
/// <remarks>The shader has it in <c>ShapeColor.glsl</c>: <c>GetHalfPlane</c>, <c>GetRoundedRect</c> and <c>GetCoverageOfShape</c>.</remarks>
internal readonly partial struct CellShape
{
    private const int TileSize = TileBuilder.TileSize;

    private readonly GpuShape _shape;
    private readonly bool _hasInner;
    private readonly bool _hasSameCorners;

    // How far the corners of a cell are from its middle in the space of the shape: the first two corners for x, then for y. The other two are at
    // the opposite places. The larger distances have a pixel more on each side, the smaller ones half a pixel.
    private readonly Vector4 _reach;

    /// <summary>Prepares a shape.</summary>
    public CellShape(in GpuShape shape)
    {
        _shape = shape;
        var inner = shape.HalfSize - shape.Inset;
        _hasInner = Math.Min(inner.X, inner.Y) > 0;
        _hasSameCorners = shape.RadiusX == new Vector4(shape.RadiusX.X) && shape.RadiusY == new Vector4(shape.RadiusY.X);
        var matrix = shape.Matrix;
        _reach = new(matrix.X + matrix.Z, matrix.X - matrix.Z, matrix.Y + matrix.W, matrix.Y - matrix.W);
    }

    /// <summary>Gets whether another shape has the same outline.</summary>
    public bool HasSameFormula(in GpuShape other) => _shape.HasSameFormula(other);

    /// <summary>Gets a rectangle around the pixels that the renderer for the GPU draws for a shape.</summary>
    /// <remarks>
    /// Next to a corner of a turned shape, the formula also gives a little to pixels that the shape does not touch. It is 0 from where each pixel
    /// is beyond one of the sides.
    /// </remarks>
    public static Rect32 GetPixels(in ShapeFormula formula)
    {
        var bounds = formula.Bounds;
        if (!formula.IsTurned)
        {
            return bounds.RoundOut();
        }

        // How far the middle of a pixel can be from each side, and what this is in pixels.
        double m11 = formula.Shape.Matrix.X, m12 = formula.Shape.Matrix.Y, m21 = formula.Shape.Matrix.Z, m22 = formula.Shape.Matrix.W;
        double perUnit = 1 / Math.Abs(m11 * m22 - m21 * m12), x = (Math.Abs(m11) + Math.Abs(m21)) * 0.5, y = (Math.Abs(m12) + Math.Abs(m22)) * 0.5;
        double reachX = (Math.Abs(m22) * x + Math.Abs(m21) * y) * perUnit - 0.5, reachY = (Math.Abs(m12) * x + Math.Abs(m11) * y) * perUnit - 0.5;
        return new RectF64(bounds.Left - reachX, bounds.Top - reachY, bounds.Right + reachX, bounds.Bottom + reachY).RoundOut();
    }

    /// <summary>Finds out how much of a cell the shape covers, without a look at its pixels.</summary>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <returns><see cref="CellPart.Some"/> also where the answer needs the pixels.</returns>
    public CellPart GetPart(int left, int top)
    {
        // A shape with a hole covers a cell if the outer one does, and the hole does not touch it.
        var part = GetPart(left, top, _shape.HalfSize, Vector2.Zero);
        if (!_hasInner || part == CellPart.None)
        {
            return part;
        }
        return GetPart(left, top, _shape.HalfSize - _shape.Inset, _shape.Inset) switch
        {
            CellPart.All => CellPart.None,
            CellPart.None => part,
            _ => CellPart.Some,
        };
    }

    /// <summary>
    /// Finds out whether only the upper and the lower side of the shape can go through cells below each other. Then all pixels of a row have the same coverage.
    /// </summary>
    /// <param name="left">The first column of pixels of the cells.</param>
    /// <returns><c>false</c> also for a shape that is turned.</returns>
    public bool HasOneShareInRows(int left)
        => _shape.Matrix is { Y: 0, Z: 0 } && IsBetweenCorners(_shape.Matrix.X, left - _shape.X, _shape.Offset.X, _shape.HalfSize.X, _hasInner ? _shape.Inset.X : 0,
            Math.Max(_shape.RadiusX.X, _shape.RadiusX.W), Math.Max(_shape.RadiusX.Y, _shape.RadiusX.Z));

    /// <summary>
    /// Finds out whether only the left and the right side of the shape can go through cells beside each other. Then all pixels of a column have the same coverage.
    /// </summary>
    /// <param name="top">The first row of pixels of the cells.</param>
    /// <returns><c>false</c> also for a shape that is turned.</returns>
    public bool HasOneShareInColumns(int top)
        => _shape.Matrix is { Y: 0, Z: 0 } && IsBetweenCorners(_shape.Matrix.W, top - _shape.Y, _shape.Offset.Y, _shape.HalfSize.Y, _hasInner ? _shape.Inset.Y : 0,
            Math.Max(_shape.RadiusY.X, _shape.RadiusY.Y), Math.Max(_shape.RadiusY.Z, _shape.RadiusY.W));

    // Whether the pixels of a cell in one direction, and one more on each side for the rounding, are where both sides are straight and far away.
    private static bool IsBetweenCorners(float scale, float first, float offset, float halfSize, float inset, float radiusBefore, float radiusAfter)
    {
        float start = scale * (first - 1) + offset, end = scale * (first + TileSize + 1) + offset;
        return Math.Min(start, end) >= Math.Max(radiusBefore, inset) - halfSize && Math.Max(start, end) <= halfSize - Math.Max(radiusAfter, inset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private CellPart GetPart(int left, int top, Vector2 halfSize, Vector2 inset)
    {
        const float half = TileSize * 0.5f;
        float columns = left - _shape.X + half, rows = top - _shape.Y + half;
        float x = _shape.Matrix.X * columns + _shape.Matrix.Z * rows + _shape.Offset.X, y = _shape.Matrix.Y * columns + _shape.Matrix.W * rows + _shape.Offset.Y;

        // The four corners, a little nearer to the shape. If they are all at the same side of it, it does not touch the cell.
        const float far = half + 1, near = half + 0.5f;
        float reachX = Math.Max(Math.Abs(_reach.X), Math.Abs(_reach.Y)) * far, reachY = Math.Max(Math.Abs(_reach.Z), Math.Abs(_reach.W)) * far;
        float leastX = Math.Max(Math.Abs(x) - reachX, 0), leastY = Math.Max(Math.Abs(y) - reachY, 0);
        if (!(leastX < halfSize.X && leastY < halfSize.Y))
        {
            return CellPart.None;
        }
        var split = _shape.Split;
        if (Math.Abs(x - split.X) >= reachX && Math.Abs(y - split.Y) >= reachY)
        {
            // The whole cell belongs to one corner. This one can reach beyond the middle of the shape, so the cell can be at the other side of it.
            bool isRight = x >= split.X, isBottom = y >= split.Y;
            var radius = Vector2.Max(GetRadius(isRight, isBottom) - inset, Vector2.Zero);
            if (radius.X > 0 && radius.Y > 0)
            {
                float unitX = Math.Max((isRight ? x : -x) - reachX - (halfSize.X - radius.X), 0) / radius.X;
                float unitY = Math.Max((isBottom ? y : -y) - reachY - (halfSize.Y - radius.Y), 0) / radius.Y;
                if (unitX * unitX + unitY * unitY > 1)
                {
                    return CellPart.None;
                }
            }
        }

        // The shape has no dent, so it covers the cell if it has its four corners.
        return IsInside(x + _reach.X * near, y + _reach.Z * near, halfSize, inset) && IsInside(x - _reach.X * near, y - _reach.Z * near, halfSize, inset)
            && IsInside(x + _reach.Y * near, y + _reach.W * near, halfSize, inset) && IsInside(x - _reach.Y * near, y - _reach.W * near, halfSize, inset)
            ? CellPart.All
            : CellPart.Some;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector2 GetRadius(bool isRight, bool isBottom)
    {
        // In the order of the shader: top left, top right, bottom right, bottom left.
        var corner = isBottom ? (isRight ? 2 : 3) : isRight ? 1 : 0;
        return new(_shape.RadiusX[corner], _shape.RadiusY[corner]);
    }

    private bool IsInside(float x, float y, Vector2 halfSize, Vector2 inset)
    {
        if (!(Math.Abs(x) <= halfSize.X && Math.Abs(y) <= halfSize.Y))
        {
            return false;
        }
        bool isRight = x >= _shape.Split.X, isBottom = y >= _shape.Split.Y;
        var radius = Vector2.Max(GetRadius(isRight, isBottom) - inset, Vector2.Zero);
        float cornerX = (isRight ? x : -x) - (halfSize.X - radius.X), cornerY = (isBottom ? y : -y) - (halfSize.Y - radius.Y);
        if (!(cornerX > 0 && cornerY > 0))
        {
            return true;
        }
        (cornerX, cornerY) = (cornerX / radius.X, cornerY / radius.Y);
        return cornerX * cornerX + cornerY * cornerY <= 1;
    }

    /// <summary>Computes the coverage of the pixels of a cell.</summary>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed.</param>
    /// <param name="coverage">Gets the coverage, column by column, of these pixels, and of up to three rows above and below them.</param>
    /// <remarks>
    /// Most cells touch one side or one corner of a shape. What the others would give is known, and left out. This never changes a bit: a pixel
    /// has the same coverage in each box.
    /// </remarks>
    [SkipLocalsInit] // Nearly 3 KB
    [MethodImpl(MethodImplOptions.NoInlining)] // In a caller, the JIT with its profile has no room left for the small methods of the loop, and calls them
    public void Compute(int left, int top, TileBox box, Span<float> coverage)
    {
        ref var result = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        var matrix = _shape.Matrix;
        float firstX = left - _shape.X, firstY = top - _shape.Y + 0.5f;
        int firstRow = box.Top & ~3, lastRow = box.LastRow & ~3;

        // The positions only grow or only shrink along a side of the box, also with the rounding. So the ends are in its corners.
        float x0 = firstX + box.Left + 0.5f, x1 = firstX + box.LastColumn + 0.5f, y0 = firstY + firstRow, y1 = firstY + 3 + lastRow;
        var columnsX = Vector128.Create(x0, x0, x1, x1) * matrix.X + Vector128.Create(_shape.Offset.X);
        var columnsY = Vector128.Create(x0, x0, x1, x1) * matrix.Y + Vector128.Create(_shape.Offset.Y);
        var rows = Vector128.Create(y0, y1, y0, y1);
        var range = new Range(columnsX + rows * matrix.Z, columnsY + rows * matrix.W);

        var outer = new Part(this, range, Vector2.Zero);
        var hasInner = _hasInner && GetPart(left, top, _shape.HalfSize - _shape.Inset, _shape.Inset) != CellPart.None;
        var inner = hasInner ? new Part(this, range, _shape.Inset) : default;
        var rowsOfVector = Vector128.Create(firstY) + Vector128.Create(0f, 1, 2, 3);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var x = firstX + column + 0.5f;
            Vector128<float> startX = Vector128.Create(matrix.X * x + _shape.Offset.X), startY = Vector128.Create(matrix.Y * x + _shape.Offset.Y);
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var y = rowsOfVector + Vector128.Create((float)row);
                Vector128<float> positionX = startX + y * matrix.Z, positionY = startY + y * matrix.W;
                var value = GetRoundedRect(positionX, positionY, outer);
                if (hasInner)
                {
                    value -= GetRoundedRect(positionX, positionY, inner);
                }
                Vector128.MinNative(Vector128.MaxNative(value, Vector128<float>.Zero), Vector128<float>.One).StoreUnsafe(ref result, (nuint)(column * TileSize + row));
            }
        }
    }

    // How much of each pixel is in a rounded rectangle.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector128<float> GetRoundedRect(Vector128<float> x, Vector128<float> y, in Part part)
    {
        var width = part.HasRight ? part.X.Get(x - Vector128.Create(part.HalfSize.X)) : Vector128<float>.One;
        if (part.HasLeft)
        {
            width = Vector128.MaxNative(width - part.X.Get(x + Vector128.Create(part.HalfSize.X)), Vector128<float>.Zero);
        }
        var height = part.HasBottom ? part.Y.Get(y - Vector128.Create(part.HalfSize.Y)) : Vector128<float>.One;
        if (part.HasTop)
        {
            height = Vector128.MaxNative(height - part.Y.Get(y + Vector128.Create(part.HalfSize.Y)), Vector128<float>.Zero);
        }
        var coverage = width * height;
        if (!part.HasCorners)
        {
            return coverage;
        }

        Vector128<float> fromCenterX, fromCenterY, perRadiusX, perRadiusY, turn;
        if (_hasSameCorners)
        {
            // The corners are the same seen from the middle.
            (perRadiusX, perRadiusY) = (part.PerRadiusX, part.PerRadiusY);
            (fromCenterX, fromCenterY) = (Vector128.Abs(x) - part.CenterX, Vector128.Abs(y) - part.CenterY);
            turn = x ^ y;
        }
        else
        {
            // On which side of the point where the corners meet each pixel is.
            Vector128<float> isRight = Vector128.GreaterThanOrEqual(x, Vector128.Create(_shape.Split.X)), isBottom = Vector128.GreaterThanOrEqual(y, Vector128.Create(_shape.Split.Y));
            (perRadiusX, perRadiusY) = (Select(isRight, isBottom, part.PerRadiusX), Select(isRight, isBottom, part.PerRadiusY));
            fromCenterX = Vector128.ConditionalSelect(isRight, x, -x) - Select(isRight, isBottom, part.CenterX);
            fromCenterY = Vector128.ConditionalSelect(isBottom, y, -y) - Select(isRight, isBottom, part.CenterY);
            turn = isRight ^ isBottom;
        }
        var isCorner = Vector128.GreaterThan(Vector128.MinNative(fromCenterX, fromCenterY), Vector128<float>.Zero);
        if (isCorner == Vector128<float>.Zero)
        {
            return coverage;
        }
        return Vector128.ConditionalSelect(isCorner, Vector128.MinNative(coverage, GetShareOfCorner(fromCenterX, fromCenterY, perRadiusX, perRadiusY, turn)), coverage);
    }

    // In a corner, where the ellipse is a circle with the radius 1. The line that touches it is moved by the mean distance to it in the pixel.
    // All lengths are multiplied by the distance from the center, which changes no share and needs fewer divisions than the shader has.
    // Two corners beside each other are mirrored: the sign of the turn says it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector128<float> GetShareOfCorner(Vector128<float> fromCenterX, Vector128<float> fromCenterY, Vector128<float> perRadiusX, Vector128<float> perRadiusY, Vector128<float> turn)
    {
        var matrix = _shape.Matrix;
        Vector128<float> unitX = fromCenterX * perRadiusX, unitY = fromCenterY * perRadiusY;
        var square = unitX * unitX + unitY * unitY;
        var distance = Vector128.Sqrt(square);
        Vector128<float> normalX = unitX * perRadiusX, normalY = unitY * perRadiusY ^ (turn & Vector128.Create(-0f));
        var gradientX = Vector128.Abs(normalX * matrix.X + normalY * matrix.Y);
        var gradientY = Vector128.Abs(normalX * matrix.Z + normalY * matrix.W);
        var scale = perRadiusX * perRadiusY * (matrix.X * matrix.W - matrix.Z * matrix.Y);

        // Next to the center, the numbers can be too small for a division. The pixel is far inside there.
        var tiny = Vector128.Create(1e-30f);
        var value = square - distance + scale * scale * square * distance / Vector128.MaxNative((gradientX * gradientX + gradientY * gradientY) * 24, tiny);

        // As in HalfPlane, with one division for both cases.
        Vector128<float> large = Vector128.MaxNative(gradientX, gradientY), small = Vector128.MinNative(gradientX, gradientY);
        var fromLine = Vector128.Abs(value);
        var rest = Vector128.MaxNative((large + small) * 0.5f - fromLine, Vector128<float>.Zero);
        var isMiddle = Vector128.LessThanOrEqual(fromLine, (large - small) * 0.5f);
        var share = Vector128.ConditionalSelect(isMiddle, large * 0.5f - value, rest * rest)
            / Vector128.ConditionalSelect(isMiddle, Vector128.MaxNative(large, tiny), Vector128.MaxNative(large * small * 2, tiny));
        return Vector128.ConditionalSelect(isMiddle | Vector128.GreaterThan(value, Vector128<float>.Zero), share, Vector128<float>.One - share);
    }

    // The value of one of the four corners.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Select(Vector128<float> isRight, Vector128<float> isBottom, Vector128<float> corners)
        => Vector128.ConditionalSelect(isBottom,
            Vector128.ConditionalSelect(isRight, Vector128.Create(corners[2]), Vector128.Create(corners[3])),
            Vector128.ConditionalSelect(isRight, Vector128.Create(corners[1]), Vector128.Create(corners[0])));

    // The smallest and the largest position of the pixels of a box in the space of the shape.
    private readonly struct Range
    {
        public readonly float MinX, MaxX, MinY, MaxY;

        public Range(Vector128<float> x, Vector128<float> y)
        {
            (MinX, MaxX) = (Math.Min(Math.Min(x[0], x[1]), Math.Min(x[2], x[3])), Math.Max(Math.Max(x[0], x[1]), Math.Max(x[2], x[3])));
            (MinY, MaxY) = (Math.Min(Math.Min(y[0], y[1]), Math.Min(y[2], y[3])), Math.Max(Math.Max(y[0], y[1]), Math.Max(y[2], y[3])));
        }
    }

    // What the pixels of a box need of a rounded rectangle.
    private readonly struct Part
    {
        public readonly HalfPlane X;
        public readonly HalfPlane Y;
        public readonly Vector2 HalfSize;

        // The sides that go through a pixel, and whether one is in a round corner. NaN needs all.
        public readonly bool HasLeft, HasTop, HasRight, HasBottom, HasCorners;

        // For each corner, how far the center of its ellipse is from the middle, and 1 / radius. If all are the same, any of them. Infinity is a
        // center that no pixel is beyond, for a corner that is not round.
        public readonly Vector128<float> CenterX, CenterY, PerRadiusX, PerRadiusY;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Part(in CellShape owner, in Range range, Vector2 inset)
        {
            ref readonly var shape = ref owner._shape;
            var halfSize = shape.HalfSize - inset;
            HalfSize = halfSize;
            X = new(Vector128.Create(shape.Matrix.X), Vector128.Create(shape.Matrix.Z));
            Y = new(Vector128.Create(shape.Matrix.Y), Vector128.Create(shape.Matrix.W));
            HasRight = !(range.MaxX - halfSize.X < -X.Reach);
            HasLeft = !(range.MinX + halfSize.X > X.Reach);
            HasBottom = !(range.MaxY - halfSize.Y < -Y.Reach);
            HasTop = !(range.MinY + halfSize.Y > Y.Reach);

            // Which corners are at the right, and which are at the bottom.
            Vector128<float> right = Vector128.Create(0u, ~0u, ~0u, 0u).AsSingle(), bottom = Vector128.Create(0u, 0u, ~0u, ~0u).AsSingle();
            var radiusX = shape.RadiusX.AsVector128() - Vector128.Create(inset.X);
            var radiusY = shape.RadiusY.AsVector128() - Vector128.Create(inset.Y);
            var isRound = Vector128.GreaterThan(Vector128.MinNative(radiusX, radiusY), Vector128<float>.Zero);
            CenterX = Vector128.ConditionalSelect(isRound, Vector128.Create(halfSize.X) - radiusX, Vector128<float>.PositiveInfinity);
            CenterY = Vector128.ConditionalSelect(isRound, Vector128.Create(halfSize.Y) - radiusY, Vector128<float>.PositiveInfinity);
            var farX = Vector128.ConditionalSelect(right, Vector128.Create(range.MaxX), Vector128.Create(-range.MinX));
            var farY = Vector128.ConditionalSelect(bottom, Vector128.Create(range.MaxY), Vector128.Create(-range.MinY));
            HasCorners = (Vector128.GreaterThan(farX, CenterX) & Vector128.GreaterThan(farY, CenterY)) != Vector128<float>.Zero;
            if (HasCorners)
            {
                (PerRadiusX, PerRadiusY) = (Vector128<float>.One / radiusX, Vector128<float>.One / radiusY);
            }
        }
    }

    /// <summary>The share of a pixel where a linear function is negative, for all functions with one gradient.</summary>
    private readonly struct HalfPlane
    {
        private readonly Vector128<float> _perLarge;
        private readonly Vector128<float> _middle;
        private readonly Vector128<float> _reach;
        private readonly Vector128<float> _perCorner;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HalfPlane(Vector128<float> gradientX, Vector128<float> gradientY)
        {
            (gradientX, gradientY) = (Vector128.Abs(gradientX), Vector128.Abs(gradientY));
            Vector128<float> large = Vector128.MaxNative(gradientX, gradientY), small = Vector128.MinNative(gradientX, gradientY);
            _perLarge = Vector128<float>.One / large;
            _middle = (large - small) * 0.5f;
            _reach = (large + small) * 0.5f;
            _perCorner = Vector128<float>.One / Vector128.MaxNative(large * small * 2, Vector128.Create(1e-30f));
        }

        /// <summary>Gets the largest value of a pixel that the line touches. Beyond it, the share is exactly 0 or 1.</summary>
        public float Reach => _reach.ToScalar();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<float> Get(Vector128<float> value)
        {
            // The line leaves the pixel at two opposite sides, or it cuts a corner, or nothing.
            var distance = Vector128.Abs(value);
            var rest = Vector128.MaxNative(_reach - distance, Vector128<float>.Zero);
            var share = rest * rest * _perCorner;
            share = Vector128.ConditionalSelect(Vector128.GreaterThan(value, Vector128<float>.Zero), share, Vector128<float>.One - share);
            return Vector128.ConditionalSelect(Vector128.LessThanOrEqual(distance, _middle), Vector128.Create(0.5f) - value * _perLarge, share);
        }
    }
}
