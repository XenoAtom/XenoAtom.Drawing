// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>What a shape covers of a cell.</summary>
internal enum CellPart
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
internal readonly struct CellShape
{
    private const int TileSize = TileBuilder.TileSize;

    private readonly GpuShape _shape;
    private readonly bool _hasInner;

    // How far the corners of a cell are from its middle in the space of the shape: the first two corners for x, then for y. The other two are at
    // the opposite places. The larger distances have a pixel more on each side, the smaller ones half a pixel.
    private readonly Vector4 _reach;

    /// <summary>Prepares a shape.</summary>
    public CellShape(in GpuShape shape)
    {
        _shape = shape;
        var inner = shape.HalfSize - shape.Inset;
        _hasInner = Math.Min(inner.X, inner.Y) > 0;
        var matrix = shape.Matrix;
        _reach = new(matrix.X + matrix.Z, matrix.X - matrix.Z, matrix.Y + matrix.W, matrix.Y - matrix.W);
    }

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
    public void Compute(int left, int top, TileBox box, Span<float> coverage)
    {
        ref var result = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        var matrix = _shape.Matrix;
        var outer = new Sides(matrix, _shape.HalfSize, Vector2.Zero);
        var inner = new Sides(matrix, _shape.HalfSize - _shape.Inset, _shape.Inset);
        var firstRow = Vector128.Create(top - _shape.Y + 0.5f) + Vector128.Create(0f, 1, 2, 3);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var x = left - _shape.X + column + 0.5f;
            Vector128<float> startX = Vector128.Create(matrix.X * x + _shape.Offset.X), startY = Vector128.Create(matrix.Y * x + _shape.Offset.Y);
            for (var row = box.Top & ~3; row <= box.LastRow; row += 4)
            {
                var y = firstRow + Vector128.Create((float)row);
                Vector128<float> positionX = startX + y * matrix.Z, positionY = startY + y * matrix.W;
                var value = GetRoundedRect(positionX, positionY, outer);
                if (_hasInner)
                {
                    value -= GetRoundedRect(positionX, positionY, inner);
                }
                Vector128.MinNative(Vector128.MaxNative(value, Vector128<float>.Zero), Vector128<float>.One).StoreUnsafe(ref result, (nuint)(column * TileSize + row));
            }
        }
    }

    // How much of each pixel is in a rounded rectangle.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector128<float> GetRoundedRect(Vector128<float> x, Vector128<float> y, in Sides sides)
    {
        var width = sides.X.Get(x - Vector128.Create(sides.HalfSize.X)) - sides.X.Get(x + Vector128.Create(sides.HalfSize.X));
        var height = sides.Y.Get(y - Vector128.Create(sides.HalfSize.Y)) - sides.Y.Get(y + Vector128.Create(sides.HalfSize.Y));
        var coverage = Vector128.MaxNative(width, Vector128<float>.Zero) * Vector128.MaxNative(height, Vector128<float>.Zero);

        // On which side of the point where the corners meet each pixel is, and the radii of this corner.
        Vector128<float> isRight = Vector128.GreaterThanOrEqual(x, Vector128.Create(_shape.Split.X)), isBottom = Vector128.GreaterThanOrEqual(y, Vector128.Create(_shape.Split.Y));
        var radiusX = Vector128.MaxNative(Select(isRight, isBottom, _shape.RadiusX.AsVector128()) - Vector128.Create(sides.Inset.X), Vector128<float>.Zero);
        var radiusY = Vector128.MaxNative(Select(isRight, isBottom, _shape.RadiusY.AsVector128()) - Vector128.Create(sides.Inset.Y), Vector128<float>.Zero);
        Vector128<float> sideX = GetSide(isRight), sideY = GetSide(isBottom);
        var fromCenterX = x * sideX - (Vector128.Create(sides.HalfSize.X) - radiusX);
        var fromCenterY = y * sideY - (Vector128.Create(sides.HalfSize.Y) - radiusY);
        var isCorner = Vector128.GreaterThan(Vector128.MinNative(Vector128.MinNative(radiusX, radiusY), Vector128.MinNative(fromCenterX, fromCenterY)), Vector128<float>.Zero);
        return isCorner == Vector128<float>.Zero ? coverage : CutCorner(coverage, isCorner, fromCenterX, fromCenterY, radiusX, radiusY, sideX, sideY);
    }

    // In a corner, where the ellipse is a circle with the radius 1. The line that touches it is moved by the mean distance to it in the pixel.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector128<float> CutCorner(Vector128<float> coverage, Vector128<float> isCorner, Vector128<float> fromCenterX, Vector128<float> fromCenterY,
        Vector128<float> radiusX, Vector128<float> radiusY, Vector128<float> sideX, Vector128<float> sideY)
    {
        var matrix = _shape.Matrix;
        Vector128<float> unitX = fromCenterX / radiusX, unitY = fromCenterY / radiusY;
        var distance = Vector128.Sqrt(unitX * unitX + unitY * unitY);
        Vector128<float> normalX = unitX / (radiusX * distance) * sideX, normalY = unitY / (radiusY * distance) * sideY;
        var gradientX = normalX * matrix.X + normalY * matrix.Y;
        var gradientY = normalX * matrix.Z + normalY * matrix.W;
        var scale = Vector128.Create(matrix.X * matrix.W - matrix.Z * matrix.Y) / (radiusX * radiusY);
        var value = distance - Vector128<float>.One + scale * scale / ((gradientX * gradientX + gradientY * gradientY) * 24);
        var share = new HalfPlane(gradientX, gradientY).Get(value);
        return Vector128.ConditionalSelect(isCorner, Vector128.MinNative(coverage, share), coverage);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetSide(Vector128<float> isPositive) => Vector128.ConditionalSelect(isPositive, Vector128<float>.One, Vector128.Create(-1f));

    // The value of one of the four corners.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Select(Vector128<float> isRight, Vector128<float> isBottom, Vector128<float> corners)
        => Vector128.ConditionalSelect(isBottom,
            Vector128.ConditionalSelect(isRight, Vector128.Create(corners[2]), Vector128.Create(corners[3])),
            Vector128.ConditionalSelect(isRight, Vector128.Create(corners[1]), Vector128.Create(corners[0])));

    // The four straight sides of a rectangle.
    private readonly struct Sides(Vector4 matrix, Vector2 halfSize, Vector2 inset)
    {
        public readonly HalfPlane X = new(Vector128.Create(matrix.X), Vector128.Create(matrix.Z));
        public readonly HalfPlane Y = new(Vector128.Create(matrix.Y), Vector128.Create(matrix.W));
        public readonly Vector2 HalfSize = halfSize;
        public readonly Vector2 Inset = inset;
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
