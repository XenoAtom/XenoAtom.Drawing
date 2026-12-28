// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// One pixel, or the part of it that is inside of a rectangle: GetCoverageOfShape and GetMaskOfShape of the shader, with its names.
internal readonly partial struct CellShape
{
    /// <summary>Computes the coverage of a part of a pixel.</summary>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The part.</param>
    /// <returns>How much of the part is covered.</returns>
    public float GetCoverage(int left, int top, in PixelBox box)
    {
        var position = GetCenter(left, top, box);
        Vector2 gradientX = new(_shape.Matrix.X * box.Width, _shape.Matrix.Z * box.Height), gradientY = new(_shape.Matrix.Y * box.Width, _shape.Matrix.W * box.Height);
        bool isRight = position.X >= _shape.Split.X, isBottom = position.Y >= _shape.Split.Y;
        var side = new Vector2(isRight ? 1 : -1, isBottom ? 1 : -1);
        var radius = GetRadius(isRight, isBottom);
        var coverage = GetRoundedRect(position, gradientX, gradientY, _shape.HalfSize, radius, side);
        if (_hasInner)
        {
            coverage -= GetRoundedRect(position, gradientX, gradientY, _shape.HalfSize - _shape.Inset, Vector2.Max(radius - _shape.Inset, Vector2.Zero), side);
        }
        return Math.Clamp(coverage, 0, 1);
    }

    /// <summary>Finds the samples that are inside, in a part of a pixel.</summary>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The part.</param>
    /// <returns>A bit for each of the 16 samples.</returns>
    public uint GetMask(int left, int top, in PixelBox box)
    {
        var center = GetCenter(left, top, box);
        var matrix = _shape.Matrix;
        var radius = GetRadius(center.X >= _shape.Split.X, center.Y >= _shape.Split.Y);
        var mask = 0u;
        for (var i = 0; i < TileCoverage.SampleCount; i += Vector128<float>.Count)
        {
            var columns = (PixelBox.GetSampleColumns(i) - Vector128.Create(0.5f)) * box.Width;
            var rows = (PixelBox.GetSampleRows(i) - Vector128.Create(0.5f)) * box.Height;
            var x = Vector128.Create(center.X) + matrix.X * columns + matrix.Z * rows;
            var y = Vector128.Create(center.Y) + matrix.Y * columns + matrix.W * rows;
            x = Vector128.ConditionalSelect(Vector128.GreaterThanOrEqual(x, Vector128.Create(_shape.Split.X)), x, -x);
            y = Vector128.ConditionalSelect(Vector128.GreaterThanOrEqual(y, Vector128.Create(_shape.Split.Y)), y, -y);
            var isInside = IsInRoundedRect(x, y, _shape.HalfSize, radius);
            if (_hasInner)
            {
                isInside = Vector128.AndNot(isInside, IsInRoundedRect(x, y, _shape.HalfSize - _shape.Inset, Vector2.Max(radius - _shape.Inset, Vector2.Zero)));
            }
            mask |= isInside.ExtractMostSignificantBits() << i;
        }
        return mask;
    }

    private Vector2 GetCenter(int left, int top, in PixelBox box)
    {
        float columns = left - _shape.X + (box.Left + box.Width * 0.5f), rows = top - _shape.Y + (box.Top + box.Height * 0.5f);
        var matrix = _shape.Matrix;
        return new(matrix.X * columns + matrix.Z * rows + _shape.Offset.X, matrix.Y * columns + matrix.W * rows + _shape.Offset.Y);
    }

    private static float GetRoundedRect(Vector2 position, Vector2 gradientX, Vector2 gradientY, Vector2 halfSize, Vector2 radius, Vector2 side)
    {
        var width = GetHalfPlane(position.X - halfSize.X, gradientX) - GetHalfPlane(position.X + halfSize.X, gradientX);
        var height = GetHalfPlane(position.Y - halfSize.Y, gradientY) - GetHalfPlane(position.Y + halfSize.Y, gradientY);
        var coverage = Math.Max(width, 0) * Math.Max(height, 0);
        var fromCenter = position * side - (halfSize - radius);
        if (Math.Min(radius.X, radius.Y) > 0 && Math.Min(fromCenter.X, fromCenter.Y) > 0)
        {
            var unit = fromCenter / radius;
            var distance = unit.Length();
            var normal = unit / (radius * distance) * side;
            var gradient = normal.X * gradientX + normal.Y * gradientY;
            var scale = (gradientX.X * gradientY.Y - gradientX.Y * gradientY.X) / (radius.X * radius.Y);
            coverage = Math.Min(coverage, GetHalfPlane(distance - 1 + scale * scale / (24 * Vector2.Dot(gradient, gradient)), gradient));
        }
        return coverage;
    }

    private static float GetHalfPlane(float value, Vector2 gradient)
    {
        gradient = Vector2.Abs(gradient);
        float large = Math.Max(gradient.X, gradient.Y), small = Math.Min(gradient.X, gradient.Y), distance = Math.Abs(value);
        if (distance <= (large - small) * 0.5f)
        {
            return 0.5f - value / large;
        }
        var rest = Math.Max((large + small) * 0.5f - distance, 0);
        var share = rest * rest / Math.Max(2 * large * small, 1e-30f);
        return value > 0 ? share : 1 - share;
    }

    private static Vector128<float> IsInRoundedRect(Vector128<float> x, Vector128<float> y, Vector2 halfSize, Vector2 radius)
    {
        var zero = Vector128<float>.Zero;
        var cornerX = VectorHelper.Max(x - Vector128.Create(halfSize.X - radius.X), zero) / Math.Max(radius.X, 1e-30f);
        var cornerY = VectorHelper.Max(y - Vector128.Create(halfSize.Y - radius.Y), zero) / Math.Max(radius.Y, 1e-30f);
        var isInCorner = Vector128.LessThanOrEqual(cornerX * cornerX + cornerY * cornerY, Vector128<float>.One);
        var isInRect = Vector128.LessThanOrEqual(VectorHelper.Max(x - Vector128.Create(halfSize.X), y - Vector128.Create(halfSize.Y)), zero);
        var isNoCorner = Vector128.LessThanOrEqual(VectorHelper.Min(cornerX, cornerY), zero);
        return isInRect & (isInCorner | isNoCorner);
    }
}
