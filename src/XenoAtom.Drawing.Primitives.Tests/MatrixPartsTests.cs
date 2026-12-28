// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public class MatrixPartsTests
{
    private const int Rounds = 2000;

    [TestMethod]
    public void Decompose_GivesTheMatrixAgain()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < Rounds; i++)
        {
            var matrix = new Matrix3x2F64(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());
            var parts = Decompose(matrix);
            Near(matrix, parts.ToMatrix());
            Assert.AreEqual(matrix.Translation, parts.Translation);
            Assert.AreEqual(matrix.Determinant < 0, parts.Scale.Width * parts.Scale.Height < 0, $"{matrix} gives {parts}");
            Assert.IsLessThanOrEqualTo(parts.Scale.Width * parts.Scale.Height < 0 ? Math.PI / 2 : Math.PI, Math.Abs(parts.Rotation));
        }

        // Small numbers have many matrices with zeros, equal numbers and axes on one line.
        var refused = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var matrix = new Matrix3x2F64(random.NextSmall(), random.NextSmall(), random.NextSmall(), random.NextSmall(), random.NextSmall(), random.NextSmall());
            var isLine = matrix.Determinant == 0 && matrix.Transform(new SizeF64(1, 0)) != default && matrix.Transform(new SizeF64(0, 1)) != default;
            Assert.AreEqual(!isLine, matrix.TryDecompose(out var parts), $"{matrix}");
            if (isLine)
            {
                refused++;
                Assert.AreEqual(default, parts);
            }
            else
            {
                Near(matrix, parts.ToMatrix());
            }
        }
        Assert.IsGreaterThan(20, refused);
    }

    [TestMethod]
    public void Decompose_FindsTheParts()
    {
        var random = new RandomNumbers(2);
        for (var i = 0; i < Rounds; i++)
        {
            // Two negative factors would come back as half a turn, and a mirrored matrix has the smaller rotation.
            var mirror = random.NextInt(3);
            var limit = mirror == 0 ? 3.1 : 1.5;
            var expected = new MatrixPartsF64(
                new(random.Next(0.1, 9) * (mirror == 1 ? -1 : 1), random.Next(0.1, 9) * (mirror == 2 ? -1 : 1)),
                random.Next(-2, 2), random.Next(-limit, limit), new(random.Next(-99, 99), random.Next(-99, 99)));
            var matrix = Matrix3x2F64.CreateScale(expected.Scale.Width, expected.Scale.Height)
                * Matrix3x2F64.CreateSkew(Math.Atan(expected.Skew), 0)
                * Matrix3x2F64.CreateRotation(expected.Rotation)
                * Matrix3x2F64.CreateTranslation(expected.Translation);
            Near(matrix, expected.ToMatrix());

            var parts = Decompose(matrix);
            Assert.AreEqual(expected.Scale.Width, parts.Scale.Width, 1e-13);
            Assert.AreEqual(expected.Scale.Height, parts.Scale.Height, 1e-13);
            Assert.AreEqual(expected.Skew, parts.Skew, 1e-13);
            Assert.AreEqual(expected.Rotation, parts.Rotation, 1e-13);
            Assert.AreEqual(expected.Translation, parts.Translation);
        }
    }

    [TestMethod]
    public void ScalesAndQuarters_AreExact()
    {
        double[] factors = [1, 0.1, 3, 5e-324, 1e-200, 1e300, double.MaxValue];
        foreach (var x in factors)
        {
            foreach (var y in factors)
            {
                Check(new(x, y), 0, new(x, y), 0);
                Check(new(-x, y), 0, new(-x, y), 0);
                Check(new(x, -y), 0, new(x, -y), 0);
                Check(new(-x, -y), 0, new(x, y), Math.PI);
                Check(new(x, y), 1, new(x, y), Math.PI / 2);
                Check(new(x, y), -1, new(x, y), -Math.PI / 2);
                Check(new(x, y), 2, new(x, y), Math.PI);
                Check(new(x, y), -2, new(x, y), Math.PI);
                Check(new(-x, y), 2, new(x, -y), 0);
            }
            Check(new(x, 0), 0, new(x, 0), 0);
            Check(new(0, x), 0, new(0, x), 0);
            Check(new(-x, 0), 0, new(-x, 0), 0);
            Check(new(0, -x), 0, new(0, -x), 0);
            Check(new(x, 0), 1, new(x, 0), Math.PI / 2);
            Check(new(0, x), 1, new(0, x), Math.PI / 2);
        }
        Check(default, 0, default, 0);
        Check(default, 1, default, 0);
        Assert.AreEqual(MatrixPartsF64.Identity, Decompose(Matrix3x2F64.Identity));
        Assert.AreEqual(Matrix3x2F64.Identity, MatrixPartsF64.Identity.ToMatrix());

        static void Check(SizeF64 scale, int quarters, SizeF64 expectedScale, double expectedRotation)
        {
            var matrix = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * Matrix3x2F64.CreateRotation(quarters * (Math.PI / 2)) * Matrix3x2F64.CreateTranslation(3, 4);
            var parts = Decompose(matrix);
            Assert.AreEqual(new MatrixPartsF64(expectedScale, expectedRotation, new(3, 4)), parts);
            Assert.AreEqual(matrix, parts.ToMatrix());

            // The text shows the sign of a zero, which a user does not expect.
            Assert.DoesNotContain("-0,", parts.ToString());
        }
    }

    [TestMethod]
    public void Decompose_RefusesLinesAndSpecialNumbers()
    {
        Matrix3x2F64[] matrices =
        [
            new(1, 2, 3, 6, 0, 0),
            new(1, 2, -1, -2, 0, 0),
            new(1, 0, 1, 0, 0, 0),
            new(0.1, 0.3, 0.7 * 0.1, 0.7 * 0.3, 0, 0),
            new(1e-300, 1e-300, 1e300, 1e300, 0, 0),
            new(1, 1, 1, 1 + 1e-16, 0, 0),
            new(double.MaxValue, double.MaxValue, 0, 1, 0, 0),
        ];
        foreach (var matrix in matrices)
        {
            Assert.IsFalse(matrix.TryDecompose(out var parts), $"{matrix}");
            Assert.AreEqual(default, parts);
        }

        foreach (var special in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            foreach (var other in (double[])[0, 1, special])
            {
                Assert.IsFalse(new Matrix3x2F64(special, other, 0, 1, 0, 0).TryDecompose(out _));
                Assert.IsFalse(new Matrix3x2F64(other, special, 0, 0, 0, 0).TryDecompose(out _));
                Assert.IsFalse(new Matrix3x2F64(1, 0, special, other, 0, 0).TryDecompose(out _));
                Assert.IsFalse(new Matrix3x2F64(0, 0, other, special, 0, 0).TryDecompose(out _));
                Assert.IsFalse(new Matrix3x2F64(1, 0, 0, 1, special, other).TryDecompose(out _));
                Assert.IsFalse(new Matrix3x2F64(0, 0, 0, 0, other, special).TryDecompose(out _));
            }
        }
    }

    [TestMethod]
    public void NearestTo_IsTheSameMatrix_WithAShortWay()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < Rounds; i++)
        {
            var (parts, other) = (Next(random, 20), Next(random, 20));
            var nearest = parts.NearestTo(other);
            Near(parts.ToMatrix(), nearest.ToMatrix());
            Assert.IsLessThanOrEqualTo(Math.PI + 1e-14, Math.Abs(nearest.Rotation - other.Rotation));
            Assert.AreEqual((parts.Skew, parts.Translation), (nearest.Skew, nearest.Translation));
            Assert.IsFalse(nearest.Scale.Width * other.Scale.Width < 0 && nearest.Scale.Height * other.Scale.Height < 0);
            Assert.AreEqual(nearest, nearest.NearestTo(other));
        }

        // Exactly half a turn is as short as the other way around, and stays.
        var half = new MatrixPartsF64(new(1, 1), Math.PI, default);
        Assert.AreEqual(half, half.NearestTo(MatrixPartsF64.Identity));
        Assert.AreEqual(half with { Rotation = -Math.PI }, (half with { Rotation = -Math.PI }).NearestTo(MatrixPartsF64.Identity));

        // A mirror of the other direction is a mirror of this one and half a turn. A single one stays, and a lost direction has no sign.
        Check(new(-1, 1), new(1, -1), new(1, -1), Math.PI);
        Check(new(-1, -1), new(1, 1), new(1, 1), Math.PI);
        Check(new(-1, 0), new(1, 1), new(1, 0), Math.PI);
        Check(new(-1, 1), new(1, 1), new(-1, 1), 0);
        Check(new(0, 0), new(-1, -1), new(0, 0), 0);
        Check(new(1, 1), new(0, 0), new(1, 1), 0);

        static void Check(SizeF64 scale, SizeF64 other, SizeF64 expectedScale, double expectedRotation)
            => Assert.AreEqual(new MatrixPartsF64(expectedScale, expectedRotation, default), new MatrixPartsF64(scale, 0, default).NearestTo(new(other, 0, default)));
    }

    [TestMethod]
    public void Lerp_IsExactAtBothEnds_AndKeepsTheSize()
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < Rounds; i++)
        {
            var (start, end) = (Next(random, 20), Next(random, 20));
            Assert.AreEqual(start, MatrixPartsF64.Lerp(start, end, 0));
            Assert.AreEqual(end, MatrixPartsF64.Lerp(start, end, 1));
            Assert.AreEqual(start, MatrixPartsF64.Lerp(start, start, 0.7));

            // With the same scale and no skew at both ends, only the angle changes on the way.
            var scale = start.Scale;
            var turned = MatrixPartsF64.Lerp(start with { Skew = 0 }, end with { Scale = scale, Skew = 0 }, random.Next(0, 1)).ToMatrix();
            Assert.AreEqual(Math.Abs(scale.Width), turned.Transform(new SizeF64(1, 0)).Length, 1e-13);
            Assert.AreEqual(Math.Abs(scale.Height), turned.Transform(new SizeF64(0, 1)).Length, 1e-13);
        }

        // Two turns stay two turns: after an eighth of the way, it is a quarter.
        var twoTurns = MatrixPartsF64.Identity with { Rotation = 2 * Math.Tau };
        Assert.AreEqual(Matrix3x2F64.CreateRotation(Math.PI / 2), MatrixPartsF64.Lerp(MatrixPartsF64.Identity, twoTurns, 0.125).ToMatrix());
    }

    [TestMethod]
    public void BetweenMatricesWithoutASkew_IsAsInCss()
    {
        var random = new RandomNumbers(5);
        var count = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var (start, end) = ((Next(random, 3) with { Skew = 0 }).ToMatrix(), (Next(random, 3) with { Skew = 0 }).ToMatrix());
            var (from, to) = (Decompose(start), Decompose(end));
            to = to.NearestTo(from);
            if (Math.Abs(Math.Abs(to.Rotation - from.Rotation) - Math.PI) < 1e-6)
            {
                continue; // Both ways are as short, and rounding errors decide.
            }

            count++;
            foreach (var amount in (double[])[0, 0.25, 0.5, 0.9, 1])
            {
                var expected = InterpolateAsInCss(start, end, amount);
                var actual = MatrixPartsF64.Lerp(from, to, amount).ToMatrix();
                Assert.IsLessThan(1e-11, Distance(expected, actual), $"from {start} to {end}, {amount}: {expected} but was {actual}");
            }
        }
        Assert.IsGreaterThan(Rounds * 9 / 10, count);
    }

    // The pseudo code of https://www.w3.org/TR/css-transforms-1/#interpolation-of-2d-matrices, with radians, and without the rest of the matrix that
    // only a skew leaves.
    private static Matrix3x2F64 InterpolateAsInCss(Matrix3x2F64 start, Matrix3x2F64 end, double amount)
    {
        var (scaleA, angleA) = Decompose(start);
        var (scaleB, angleB) = Decompose(end);
        if ((scaleA.Width < 0 && scaleB.Height < 0) || (scaleA.Height < 0 && scaleB.Width < 0))
        {
            scaleA = new(-scaleA.Width, -scaleA.Height);
            angleA += angleA < 0 ? Math.PI : -Math.PI;
        }

        angleA = angleA == 0 ? Math.Tau : angleA;
        angleB = angleB == 0 ? Math.Tau : angleB;
        if (Math.Abs(angleA - angleB) > Math.PI)
        {
            if (angleA > angleB)
            {
                angleA -= Math.Tau;
            }
            else
            {
                angleB -= Math.Tau;
            }
        }

        double Between(double a, double b) => a + (b - a) * amount;
        return Matrix3x2F64.CreateScale(Between(scaleA.Width, scaleB.Width), Between(scaleA.Height, scaleB.Height))
            * Matrix3x2F64.CreateRotation(Between(angleA, angleB))
            * Matrix3x2F64.CreateTranslation(Between(start.M31, end.M31), Between(start.M32, end.M32));

        static (SizeF64 Scale, double Angle) Decompose(Matrix3x2F64 matrix)
        {
            var (row0x, row0y, row1x, row1y) = (matrix.M11, matrix.M12, matrix.M21, matrix.M22);
            var scale = (X: Math.Sqrt(row0x * row0x + row0y * row0y), Y: Math.Sqrt(row1x * row1x + row1y * row1y));
            if (row0x * row1y - row0y * row1x < 0)
            {
                if (row0x < row1y)
                {
                    scale.X = -scale.X;
                }
                else
                {
                    scale.Y = -scale.Y;
                }
            }
            return (new(scale.X, scale.Y), Math.Atan2(row0y / scale.X, row0x / scale.X));
        }
    }

    private static MatrixPartsF64 Decompose(Matrix3x2F64 matrix)
    {
        Assert.IsTrue(matrix.TryDecompose(out var parts), $"{matrix}");
        return parts;
    }

    private static MatrixPartsF64 Next(RandomNumbers random, double maxRotation) => new(
        new(random.Next(0.1, 5) * (random.NextInt(2) * 2 - 1), random.Next(0.1, 5) * (random.NextInt(2) * 2 - 1)),
        random.Next(-2, 2), random.Next(-maxRotation, maxRotation), new(random.Next(-99, 99), random.Next(-99, 99)));

    // An error is as large as the rounding errors of the longest number in its row.
    private static void Near(Matrix3x2F64 expected, Matrix3x2F64 actual)
    {
        Check(new(expected.M11, expected.M12), new(actual.M11, actual.M12));
        Check(new(expected.M21, expected.M22), new(actual.M21, actual.M22));
        Check(expected.Translation, actual.Translation);

        void Check(SizeF64 row, SizeF64 other) => Assert.IsLessThanOrEqualTo(row.Length * 1e-14, (row - other).Length, $"{expected} but was {actual}");
    }

    private static double Distance(Matrix3x2F64 a, Matrix3x2F64 b)
        => Math.Max(Math.Max(Math.Abs(a.M11 - b.M11), Math.Abs(a.M12 - b.M12)), Math.Max(Math.Max(Math.Abs(a.M21 - b.M21), Math.Abs(a.M22 - b.M22)), (a.Translation - b.Translation).Length));
}
