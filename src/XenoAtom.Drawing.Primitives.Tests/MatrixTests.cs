using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Matrices against exact arithmetic.</summary>
[TestClass]
public sealed class MatrixTests
{
    private const int Rounds = 5_000;
    private static readonly double s_roundingError = Math.ScaleB(1, -53);

    [TestMethod]
    public void Transform_IsExactUpToRounding()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < Rounds; i++)
        {
            var m = NextMatrix(random);
            var p = new PointF64(random.NextFinite(), random.NextFinite());
            var actual = m.Transform(p);
            Near((ExactNumber)p.X * m.M11 + (ExactNumber)p.Y * m.M21 + m.M31, Math.Abs(p.X * m.M11) + Math.Abs(p.Y * m.M21) + Math.Abs(m.M31), actual.X);
            Near((ExactNumber)p.X * m.M12 + (ExactNumber)p.Y * m.M22 + m.M32, Math.Abs(p.X * m.M12) + Math.Abs(p.Y * m.M22) + Math.Abs(m.M32), actual.Y);
            var vector = m.Transform((SizeF64)p);
            Near((ExactNumber)p.X * m.M11 + (ExactNumber)p.Y * m.M21, Math.Abs(p.X * m.M11) + Math.Abs(p.Y * m.M21), vector.Width);
            Near((ExactNumber)p.X * m.M12 + (ExactNumber)p.Y * m.M22, Math.Abs(p.X * m.M12) + Math.Abs(p.Y * m.M22), vector.Height);
        }
    }

    [TestMethod]
    public void Multiply_DoesTheLeftTransformFirst()
    {
        var random = new RandomNumbers(2);
        for (var i = 0; i < Rounds; i++)
        {
            var (a, b) = (NextMatrix(random), NextMatrix(random));
            var actual = a * b;
            Cell(a.M11, a.M12, 0, b, actual.M11, actual.M12);
            Cell(a.M21, a.M22, 0, b, actual.M21, actual.M22);
            Cell(a.M31, a.M32, 1, b, actual.M31, actual.M32);
            Assert.AreEqual(a, a * Matrix3x2F64.Identity);
            Assert.AreEqual(a, Matrix3x2F64.Identity * a);
        }
        var point = (Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(10, 0)).Transform(new PointF64(1, 1));
        Assert.AreEqual(new PointF64(12, 2), point);

        static void Cell(double x, double y, double w, Matrix3x2F64 m, double actualX, double actualY)
        {
            Near((ExactNumber)x * m.M11 + (ExactNumber)y * m.M21 + (ExactNumber)w * m.M31, Math.Abs(x * m.M11) + Math.Abs(y * m.M21) + Math.Abs(w * m.M31), actualX);
            Near((ExactNumber)x * m.M12 + (ExactNumber)y * m.M22 + (ExactNumber)w * m.M32, Math.Abs(x * m.M12) + Math.Abs(y * m.M22) + Math.Abs(w * m.M32), actualY);
        }
    }

    [TestMethod]
    public void TransformBounds_ContainsTheCorners_AndTouchesThem()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < Rounds; i++)
        {
            var m = random.NextInt(3) switch
            {
                0 => Matrix3x2F64.CreateScale(random.NextFinite(), random.NextFinite()) * Matrix3x2F64.CreateTranslation(random.NextFinite(), random.NextFinite()),
                1 => Matrix3x2F64.CreateRotation(random.NextInt(4) * Math.PI / 2, new(random.NextFinite(), random.NextFinite())),
                _ => NextMatrix(random),
            };
            var rect = RectF64.FromPoints(new(random.NextFinite(), random.NextFinite()), new(random.NextFinite(), random.NextFinite()));
            if (random.NextInt(5) == 0)
            {
                rect = new RectF64(rect.TopLeft, rect.TopRight); // Without a height, as the bounds of a line
            }

            PointF64[] corners = [m.Transform(rect.TopLeft), m.Transform(rect.TopRight), m.Transform(rect.BottomRight), m.Transform(rect.BottomLeft)];
            var expected = new RectF64(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));
            Assert.AreEqual(expected, m.TransformBounds(rect), $"{rect} by {m}");
        }
    }

    [TestMethod]
    public void TransformBounds_OfSpecialRectangles()
    {
        const double infinity = double.PositiveInfinity;
        var plane = new RectF64(-infinity, -infinity, infinity, infinity);
        Assert.AreEqual(plane, Matrix3x2F64.Identity.TransformBounds(plane));
        Assert.AreEqual(plane, Matrix3x2F64.CreateTranslation(5, 6).TransformBounds(plane));
        Assert.AreEqual(plane, Matrix3x2F64.CreateRotation(0.5).TransformBounds(plane));
        Assert.AreEqual(plane, Matrix3x2F64.CreateRotation(Math.PI / 2).TransformBounds(plane));
        Assert.AreEqual(new RectF64(1, 20, infinity, 40), new Matrix3x2F64(1, 0, 0, 2, 1, 0).TransformBounds(new RectF64(0, 10, infinity, 20)));
        Assert.AreEqual(new RectF64(-20, 0, -10, infinity), Matrix3x2F64.CreateRotation(Math.PI / 2).TransformBounds(new RectF64(0, 10, infinity, 20)));
        Assert.AreEqual(RectF64.Empty, Matrix3x2F64.Identity.TransformBounds(new RectF64(5, 0, 1, 1)));
        Assert.AreEqual(RectF64.Empty, Matrix3x2F64.Identity.TransformBounds(new RectF64(double.NaN, 0, 1, 1)));
        Assert.AreEqual(new RectF64(5, 6, 5, 6), Matrix3x2F64.CreateTranslation(5, 6).TransformBounds(RectF64.Empty));
        Assert.AreEqual(plane, new Matrix3x2F64(double.NaN, double.NaN, double.NaN, double.NaN, 0, 0).TransformBounds(new RectF64(0, 0, 1, 1)));

        // Every number, special ones included, gives a rectangle that is not less than the corners that can be computed.
        var random = new RandomNumbers(4);
        for (var i = 0; i < Rounds; i++)
        {
            var m = new Matrix3x2F64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var rect = new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var bounds = m.TransformBounds(rect);
            if (!(rect.Left <= rect.Right && rect.Top <= rect.Bottom))
            {
                Assert.AreEqual(RectF64.Empty, bounds);
                continue;
            }
            foreach (var corner in new[] { rect.TopLeft, rect.TopRight, rect.BottomRight, rect.BottomLeft })
            {
                var transformed = m.Transform(corner);
                Assert.IsFalse(transformed.X < bounds.Left || transformed.X > bounds.Right || transformed.Y < bounds.Top || transformed.Y > bounds.Bottom, $"{rect} by {m}: {bounds} without {transformed}");
                Assert.IsFalse(double.IsNaN(bounds.Left) || double.IsNaN(bounds.Top) || double.IsNaN(bounds.Right) || double.IsNaN(bounds.Bottom));
            }
        }
    }

    [TestMethod]
    public void TryInvert_TakesTheTransformBack()
    {
        var random = new RandomNumbers(5);
        var inverted = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var m = NextMatrix(random);
            var size = Math.Max(Math.Max(Math.Abs(m.M11), Math.Abs(m.M12)), Math.Max(Math.Abs(m.M21), Math.Abs(m.M22)));
            var condition = size * size / Math.Abs(m.Determinant);
            if (!m.TryInvert(out var inverse))
            {
                Assert.IsGreaterThan(1e10, condition, $"{m}");
                continue;
            }

            // The error of the product grows with the condition of the matrix, as for every way to compute it.
            inverted++;
            var product = m * inverse;
            var tolerance = condition * 1e-14;
            var translation = (Math.Abs(m.M31) + Math.Abs(m.M32)) / size;
            Assert.AreEqual(1, product.M11, tolerance, $"{m}");
            Assert.AreEqual(0, product.M12, tolerance, $"{m}");
            Assert.AreEqual(0, product.M21, tolerance, $"{m}");
            Assert.AreEqual(1, product.M22, tolerance, $"{m}");
            Assert.AreEqual(0, product.M31, tolerance * translation, $"{m}");
            Assert.AreEqual(0, product.M32, tolerance * translation, $"{m}");
        }
        Assert.IsGreaterThan(Rounds * 9 / 10, inverted);
    }

    [TestMethod]
    public void TryInvert_ComparesWithTheSizeOfTheElements()
    {
        // The size alone never matters.
        foreach (var scale in new[] { 1e-300, 1e-160, 1e-24, 1, 1e24, 1e160, 1e300 })
        {
            Assert.IsTrue(Matrix3x2F64.CreateScale(scale).TryInvert(out var inverse), $"{scale}");
            Assert.AreEqual(1 / scale, inverse.M11);
            Assert.IsTrue((Matrix3x2F64.CreateRotation(0.3) * Matrix3x2F64.CreateScale(scale)).TryInvert(out inverse), $"{scale}");
            Assert.AreEqual(Math.Cos(0.3), inverse.M11 * scale, 1e-14);
        }
        Assert.IsTrue(Matrix3x2F64.CreateScale(1e-200, 1e200).TryInvert(out _));
        Assert.IsTrue((Matrix3x2F64.CreateScale(1, 1e-9) * Matrix3x2F64.CreateRotation(0.7)).TryInvert(out _));

        // A line, a point, and numbers that are only different from a line by rounding, at every size.
        foreach (var scale in new[] { 1e-150, 1, 1e150 })
        {
            Refuses(new Matrix3x2F64(1, 2, 2, 4, 5, 6) * Matrix3x2F64.CreateScale(scale));
            Refuses(new Matrix3x2F64(0.1, 0.3, 0.1 * 3, 0.3 * 3, 0, 0) * Matrix3x2F64.CreateScale(scale));
            Refuses(Matrix3x2F64.CreateScale(scale, 0));
        }
        Refuses(default);
        Refuses(new(double.NaN, 0, 0, 1, 0, 0));
        foreach (var number in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Refuses(new(number, 2, 3, 4, 0, 0));
            Refuses(new(1, number, 3, 4, 0, 0));
            Refuses(new(1, 2, number, 4, 0, 0));
            Refuses(new(1, 2, 3, number, 0, 0));
        }
        Refuses(new(1, 0, 0, 1, double.PositiveInfinity, 0));
        Refuses(new(double.PositiveInfinity, 1, 1, 1, 0, 0));
        Refuses(Matrix3x2F64.CreateScale(double.PositiveInfinity, 1));
        Refuses(Matrix3x2F64.CreateScale(1, double.NegativeInfinity));
        Refuses(Matrix3x2F64.CreateScale(double.Epsilon));

        static void Refuses(Matrix3x2F64 matrix)
        {
            Assert.IsFalse(matrix.TryInvert(out var inverse), $"{matrix}");
            Assert.AreEqual(default, inverse);
        }
    }

    [TestMethod]
    public void Rotation_ByQuartersIsExact()
    {
        for (var quarters = -40; quarters <= 40; quarters++)
        {
            foreach (var radians in new[] { quarters * Math.PI / 2, quarters * (Math.PI / 2), Math.PI / 180 * (90 * quarters) })
            {
                var m = Matrix3x2F64.CreateRotation(radians);
                Assert.IsTrue(m.IsAxisAligned, $"{quarters}");
                Assert.AreEqual(1, Math.Abs(m.M11) + Math.Abs(m.M12));
                Assert.AreEqual((quarters & 1) == 0, m.IsScaleTranslation);
                Assert.AreEqual((quarters & 3) == 0, m.IsIdentity);
                Assert.AreEqual(Math.Cos(radians), m.M11, 1e-13);
                Assert.AreEqual(Math.Sin(radians), m.M12, 1e-13);
            }
        }

        // An angle beside a quarter stays what it is.
        Assert.IsFalse(Matrix3x2F64.CreateRotation(Math.PI / 2 + 1e-12).IsAxisAligned);
        Assert.IsFalse(Matrix3x2F64.CreateRotation(1e-12).IsAxisAligned);
        Assert.AreEqual(Math.Sin(0.3), Matrix3x2F64.CreateRotation(0.3).M12);
        Assert.IsFalse(Matrix3x2F64.CreateRotation(double.NaN).IsFinite);
        Assert.IsFalse(Matrix3x2F64.CreateRotation(double.PositiveInfinity).IsFinite);
        Assert.IsTrue(Matrix3x2F64.CreateRotation(1e300).IsFinite);

        // No number is a negative zero, which looks odd as a text.
        Assert.AreEqual("1, 0, 0, 1, 0, 0", Matrix3x2F64.CreateRotation(0).ToString());
        Assert.IsTrue(Matrix3x2F64.CreateScale(2).TryInvert(out var half));
        Assert.AreEqual("0.5, 0, 0, 0.5, 0, 0", half.ToString());

        // To the right on a screen: the x axis goes to the y axis.
        Assert.AreEqual(new PointF64(0, 1), Matrix3x2F64.CreateRotation(Math.PI / 2).Transform(new PointF64(1, 0)));
        var center = new PointF64(3, 4);
        Assert.AreEqual(center, Matrix3x2F64.CreateRotation(Math.PI, center).Transform(center));
        Assert.AreEqual(new PointF64(3, 5), Matrix3x2F64.CreateRotation(Math.PI / 2, center).Transform(new PointF64(4, 4)));
        Assert.AreEqual(new PointF64(5, 4), Matrix3x2F64.CreateScale(2, 3, center).Transform(new PointF64(4, 4)));
        Assert.AreEqual(1.5, Matrix3x2F64.CreateSkew(Math.Atan(0.5), 0).Transform(new PointF64(1, 1)).X, 1e-15);
        Assert.AreEqual(1.5, Matrix3x2F64.CreateSkew(0, Math.Atan(0.5)).Transform(new PointF64(1, 1)).Y, 1e-15);
    }

    [TestMethod]
    public void Kind_LooksAtEachNumber()
    {
        double[] values = [0, -0.0, 1, 2, double.NaN];
        var random = new RandomNumbers(6);
        for (var i = 0; i < Rounds; i++)
        {
            double Next() => values[random.NextInt(values.Length)];
            var m = new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next());
            var isScale = m.M12 == 0 && m.M21 == 0;
            var isTranslation = isScale && m.M11 == 1 && m.M22 == 1;
            Assert.AreEqual(isScale, m.IsScaleTranslation, $"{m}");
            Assert.AreEqual(isTranslation, m.IsTranslation, $"{m}");
            Assert.AreEqual(isTranslation && m.M31 == 0 && m.M32 == 0, m.IsIdentity, $"{m}");
            Assert.AreEqual(isScale || (m.M11 == 0 && m.M22 == 0), m.IsAxisAligned, $"{m}");
            Assert.AreEqual(!m.ToString().Contains("NaN", StringComparison.Ordinal), m.IsFinite, $"{m}");
            Assert.AreEqual(m.IsFinite, m == new Matrix3x2F64(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32));
            Assert.IsTrue(m.Equals((object)m) && m.GetHashCode() == Matrix3x2F64.Parse(m.ToString()).GetHashCode());
            Assert.AreEqual(new SizeF64(m.M31, m.M32), m.Translation);
            Assert.AreEqual(m.M11 * m.M22 - m.M12 * m.M21, m.Determinant);
        }
    }

    [TestMethod]
    public void CreateFromRects_PutsOneRectangleOntoTheOther()
    {
        Assert.AreEqual(new Matrix3x2F64(0.5, 0, 0, 2, -4, 0), Matrix3x2F64.CreateFromRects(new(10, 20, 30, 40), new(1, 40, 11, 80)));
        var random = new RandomNumbers(11);
        for (var i = 0; i < Rounds; i++)
        {
            var source = RectF64.FromSize(random.Next(-100, 100), random.Next(-100, 100), random.Next(1, 100), random.Next(1, 100));
            var destination = RectF64.FromSize(random.Next(-100, 100), random.Next(-100, 100), random.Next(0, 100), random.Next(0, 100));
            var matrix = Matrix3x2F64.CreateFromRects(source, destination);
            Assert.IsLessThan(1e-10, (matrix.Transform(source.TopLeft) - destination.TopLeft).Length);
            Assert.IsLessThan(1e-10, (matrix.Transform(source.BottomRight) - destination.BottomRight).Length);
            Assert.AreEqual(Matrix3x2F64.Identity, Matrix3x2F64.CreateFromRects(source, source));
        }

        foreach (var empty in (RectF64[])[default, new(5, 5, 5, 9), new(5, 5, 9, 5)])
        {
            Assert.IsFalse(Matrix3x2F64.CreateFromRects(empty, new(0, 0, 10, 10)).IsFinite, $"{empty}");
            Assert.IsFalse(Matrix3x2F64.CreateFromRects(empty, empty).IsFinite, $"{empty}");
        }
    }

    [TestMethod]
    public void F32_IsTheRoundedMatrix()
    {
        var random = new RandomNumbers(7);
        for (var i = 0; i < Rounds; i++)
        {
            var m = NextMatrix(random);
            var n = (Matrix3x2F32)m;
            Assert.AreEqual(new Matrix3x2F32((float)m.M11, (float)m.M12, (float)m.M21, (float)m.M22, (float)m.M31, (float)m.M32), n);
            Assert.AreEqual((n.M11, n.M12, n.M21, n.M22, n.M31, n.M32), ((float)m.M11, (float)m.M12, (float)m.M21, (float)m.M22, (float)m.M31, (float)m.M32));
            Assert.AreEqual(n, (Matrix3x2F32)(Matrix3x2F64)n);
            Assert.AreEqual(n, (Matrix3x2F32)(Matrix3x2)n);
            Assert.AreEqual((Matrix3x2)n, (Matrix3x2)m);
            Assert.AreEqual((Matrix3x2F64)n, (Matrix3x2F64)(Matrix3x2)n);
            var p = new PointF32(random.NextInt(100), random.NextInt(100));
            Assert.AreEqual(new PointF32(p.X * n.M11 + p.Y * n.M21 + n.M31, p.X * n.M12 + p.Y * n.M22 + n.M32), n.Transform(p));
            var other = (Matrix3x2F32)NextMatrix(random);
            Assert.IsTrue(n == (Matrix3x2F32)m && n != other && n.GetHashCode() == ((Matrix3x2F32)m).GetHashCode());
        }
        Assert.AreEqual((Matrix3x2F32)Matrix3x2F64.Identity, Matrix3x2F32.Identity);
        Assert.AreEqual(Matrix3x2.Identity, (Matrix3x2)Matrix3x2F32.Identity);
    }

    [TestMethod]
    public void Lerp_IsExactAtBothEnds()
    {
        var random = new RandomNumbers(8);
        for (var i = 0; i < 100; i++)
        {
            var (a, b) = (NextMatrix(random), NextMatrix(random));
            Assert.AreEqual(a, Matrix3x2F64.Lerp(a, b, 0));
            Assert.AreEqual(b, Matrix3x2F64.Lerp(a, b, 1));
            Assert.AreEqual(a, Matrix3x2F64.Lerp(a, a, 0.7));
        }
    }

    private static Matrix3x2F64 NextMatrix(RandomNumbers random) => new(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());

    // Three products and two sums: at most three rounding errors, each relative to what was added.
    private static void Near(ExactNumber expected, double size, double actual)
        => Assert.IsTrue(((ExactNumber)actual - expected).Abs() <= size * 3 * s_roundingError, $"{expected} but was {actual}");
}
