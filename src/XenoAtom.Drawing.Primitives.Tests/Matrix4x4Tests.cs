using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>4×4 matrices against exact arithmetic and CSS conventions.</summary>
[TestClass]
public sealed class Matrix4x4Tests
{
    private const int Rounds = 2_000;
    private static readonly double s_roundingError = Math.ScaleB(1, -53);

    [TestMethod]
    public void Transform_IsExactUpToRounding()
    {
        var random = new RandomNumbers(101);
        for (var i = 0; i < Rounds; i++)
        {
            var m = NextMatrix(random);
            var p = new PointF64(random.NextFinite(), random.NextFinite());
            var actual = m.Transform(p);
            Near((ExactNumber)p.X * m.M11 + (ExactNumber)p.Y * m.M21 + m.M41, Math.Abs(p.X * m.M11) + Math.Abs(p.Y * m.M21) + Math.Abs(m.M41), actual.X);
            Near((ExactNumber)p.X * m.M12 + (ExactNumber)p.Y * m.M22 + m.M42, Math.Abs(p.X * m.M12) + Math.Abs(p.Y * m.M22) + Math.Abs(m.M42), actual.Y);
            Near((ExactNumber)p.X * m.M13 + (ExactNumber)p.Y * m.M23 + m.M43, Math.Abs(p.X * m.M13) + Math.Abs(p.Y * m.M23) + Math.Abs(m.M43), actual.Z);
            Near((ExactNumber)p.X * m.M14 + (ExactNumber)p.Y * m.M24 + m.M44, Math.Abs(p.X * m.M14) + Math.Abs(p.Y * m.M24) + Math.Abs(m.M44), actual.W);

            var z = random.NextFinite();
            var actual3 = m.Transform(p.X, p.Y, z);
            Near((ExactNumber)p.X * m.M11 + (ExactNumber)p.Y * m.M21 + (ExactNumber)z * m.M31 + m.M41, Math.Abs(p.X * m.M11) + Math.Abs(p.Y * m.M21) + Math.Abs(z * m.M31) + Math.Abs(m.M41), actual3.X, 4);
            Near((ExactNumber)p.X * m.M12 + (ExactNumber)p.Y * m.M22 + (ExactNumber)z * m.M32 + m.M42, Math.Abs(p.X * m.M12) + Math.Abs(p.Y * m.M22) + Math.Abs(z * m.M32) + Math.Abs(m.M42), actual3.Y, 4);
            Near((ExactNumber)p.X * m.M13 + (ExactNumber)p.Y * m.M23 + (ExactNumber)z * m.M33 + m.M43, Math.Abs(p.X * m.M13) + Math.Abs(p.Y * m.M23) + Math.Abs(z * m.M33) + Math.Abs(m.M43), actual3.Z, 4);
            Near((ExactNumber)p.X * m.M14 + (ExactNumber)p.Y * m.M24 + (ExactNumber)z * m.M34 + m.M44, Math.Abs(p.X * m.M14) + Math.Abs(p.Y * m.M24) + Math.Abs(z * m.M34) + Math.Abs(m.M44), actual3.W, 4);
        }
    }

    [TestMethod]
    public void Multiply_DoesTheLeftTransformFirst()
    {
        var random = new RandomNumbers(102);
        for (var i = 0; i < Rounds; i++)
        {
            var (a, b) = (NextMatrix(random), NextMatrix(random));
            var actual = a * b;
            Row(a.M11, a.M12, a.M13, a.M14, b, actual.M11, actual.M12, actual.M13, actual.M14);
            Row(a.M21, a.M22, a.M23, a.M24, b, actual.M21, actual.M22, actual.M23, actual.M24);
            Row(a.M31, a.M32, a.M33, a.M34, b, actual.M31, actual.M32, actual.M33, actual.M34);
            Row(a.M41, a.M42, a.M43, a.M44, b, actual.M41, actual.M42, actual.M43, actual.M44);
            Assert.AreEqual(a, a * Matrix4x4F64.Identity);
            Assert.AreEqual(a, Matrix4x4F64.Identity * a);
        }

        // First scale, then translate: (1, 2, 3) -> (2, 6, 12) -> (12, 26, 42).
        var combined = Matrix4x4F64.CreateScale(2, 3, 4) * Matrix4x4F64.CreateTranslation(10, 20, 30);
        Assert.AreEqual((12.0, 26.0, 42.0, 1.0), combined.Transform(1, 2, 3));

        static void Row(double a0, double a1, double a2, double a3, in Matrix4x4F64 b, double r0, double r1, double r2, double r3)
        {
            Near((ExactNumber)a0 * b.M11 + (ExactNumber)a1 * b.M21 + (ExactNumber)a2 * b.M31 + (ExactNumber)a3 * b.M41, Math.Abs(a0 * b.M11) + Math.Abs(a1 * b.M21) + Math.Abs(a2 * b.M31) + Math.Abs(a3 * b.M41), r0, 4);
            Near((ExactNumber)a0 * b.M12 + (ExactNumber)a1 * b.M22 + (ExactNumber)a2 * b.M32 + (ExactNumber)a3 * b.M42, Math.Abs(a0 * b.M12) + Math.Abs(a1 * b.M22) + Math.Abs(a2 * b.M32) + Math.Abs(a3 * b.M42), r1, 4);
            Near((ExactNumber)a0 * b.M13 + (ExactNumber)a1 * b.M23 + (ExactNumber)a2 * b.M33 + (ExactNumber)a3 * b.M43, Math.Abs(a0 * b.M13) + Math.Abs(a1 * b.M23) + Math.Abs(a2 * b.M33) + Math.Abs(a3 * b.M43), r2, 4);
            Near((ExactNumber)a0 * b.M14 + (ExactNumber)a1 * b.M24 + (ExactNumber)a2 * b.M34 + (ExactNumber)a3 * b.M44, Math.Abs(a0 * b.M14) + Math.Abs(a1 * b.M24) + Math.Abs(a2 * b.M34) + Math.Abs(a3 * b.M44), r3, 4);
        }
    }

    [TestMethod]
    public void Multiply_SimdPathsMatchScalar()
    {
        var random = new RandomNumbers(106);
        for (var i = 0; i < 500; i++)
        {
            var a = i < 250 ? NextMatrix(random) : NextAnyMatrix(random);
            var b = i < 250 ? NextMatrix(random) : NextAnyMatrix(random);
            var v128 = Matrix4x4F64.MultiplyVector128(a, b);
            var v256 = Matrix4x4F64.MultiplyVector256(a, b);
            var scalar = MultiplyScalar(a, b);
            Assert.AreEqual(scalar, v128);
            Assert.AreEqual(scalar, v256);
        }

        static Matrix4x4F64 NextAnyMatrix(RandomNumbers r) => new(
            r.NextAny(), r.NextAny(), r.NextAny(), r.NextAny(),
            r.NextAny(), r.NextAny(), r.NextAny(), r.NextAny(),
            r.NextAny(), r.NextAny(), r.NextAny(), r.NextAny(),
            r.NextAny(), r.NextAny(), r.NextAny(), r.NextAny());

        static Matrix4x4F64 MultiplyScalar(in Matrix4x4F64 l, in Matrix4x4F64 r) => new(
            l.M11 * r.M11 + l.M12 * r.M21 + l.M13 * r.M31 + l.M14 * r.M41,
            l.M11 * r.M12 + l.M12 * r.M22 + l.M13 * r.M32 + l.M14 * r.M42,
            l.M11 * r.M13 + l.M12 * r.M23 + l.M13 * r.M33 + l.M14 * r.M43,
            l.M11 * r.M14 + l.M12 * r.M24 + l.M13 * r.M34 + l.M14 * r.M44,
            l.M21 * r.M11 + l.M22 * r.M21 + l.M23 * r.M31 + l.M24 * r.M41,
            l.M21 * r.M12 + l.M22 * r.M22 + l.M23 * r.M32 + l.M24 * r.M42,
            l.M21 * r.M13 + l.M22 * r.M23 + l.M23 * r.M33 + l.M24 * r.M43,
            l.M21 * r.M14 + l.M22 * r.M24 + l.M23 * r.M34 + l.M24 * r.M44,
            l.M31 * r.M11 + l.M32 * r.M21 + l.M33 * r.M31 + l.M34 * r.M41,
            l.M31 * r.M12 + l.M32 * r.M22 + l.M33 * r.M32 + l.M34 * r.M42,
            l.M31 * r.M13 + l.M32 * r.M23 + l.M33 * r.M33 + l.M34 * r.M43,
            l.M31 * r.M14 + l.M32 * r.M24 + l.M33 * r.M34 + l.M34 * r.M44,
            l.M41 * r.M11 + l.M42 * r.M21 + l.M43 * r.M31 + l.M44 * r.M41,
            l.M41 * r.M12 + l.M42 * r.M22 + l.M43 * r.M32 + l.M44 * r.M42,
            l.M41 * r.M13 + l.M42 * r.M23 + l.M43 * r.M33 + l.M44 * r.M43,
            l.M41 * r.M14 + l.M42 * r.M24 + l.M43 * r.M34 + l.M44 * r.M44);
    }

    [TestMethod]
    public void TryInvert_TakesTheTransformBack()
    {
        var random = new RandomNumbers(103);
        var inverted = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var m = NextWellConditioned(random, i);
            if (!m.TryInvert(out var inverse))
            {
                continue;
            }

            inverted++;
            var product = m * inverse;
            var leftProduct = inverse * m;
            var norm = MaxAbs(m) * MaxAbs(inverse);
            var tolerance = Math.Max(1e-13, norm * 1e-13);
            AssertNearIdentity(product, tolerance, $"{m}");
            AssertNearIdentity(leftProduct, tolerance, $"{m}");
        }
        Assert.IsGreaterThan(Rounds * 95 / 100, inverted);

        // Random general 4x4 matrices against exact multiplication.
        var generalInverted = 0;
        for (var i = 0; i < Rounds; i++)
        {
            var m = NextMatrix(random);
            if (!m.TryInvert(out var inverse))
            {
                continue;
            }

            generalInverted++;
            var norm = MaxAbs(m) * MaxAbs(inverse);
            var tolerance = Math.Max(1e-12, norm * 1e-12);
            AssertNearIdentity(m * inverse, tolerance, $"{m}");
        }
        Assert.IsGreaterThan(Rounds * 8 / 10, generalInverted);
    }

    [TestMethod]
    public void TryInvert_HandlesExtremeScalesAndRejectsSingular()
    {
        // Uniform scales of any size.
        foreach (var scale in new[] { 1e-300, 1e-160, 1e-24, 1, 1e24, 1e160, 1e300 })
        {
            Assert.IsTrue(Matrix4x4F64.CreateScale(scale, scale, scale).TryInvert(out var inverse), $"{scale}");
            var expected = 1 / scale;
            Assert.AreEqual(expected, inverse.M11, Math.Abs(expected) * 1e-14);
            Assert.AreEqual(expected, inverse.M22, Math.Abs(expected) * 1e-14);
            Assert.AreEqual(expected, inverse.M33, Math.Abs(expected) * 1e-14);
            Assert.AreEqual(1.0, inverse.M44);

            var rotated = Matrix4x4F64.CreateRotationY(0.3) * Matrix4x4F64.CreateScale(scale, scale, scale);
            Assert.IsTrue(rotated.TryInvert(out inverse), $"{scale}");
            Assert.AreEqual(Math.Cos(0.3), inverse.M11 * scale, 1e-14);
        }

        // Mixed extreme scales and huge translations.
        Assert.IsTrue(Matrix4x4F64.CreateScale(1e-200, 1e200, 1e-100).TryInvert(out var mixed));
        Assert.AreEqual(1e200, mixed.M11, 1e200 * 1e-14);
        Assert.AreEqual(1e-200, mixed.M22, 1e-200 * 1e-14);
        Assert.AreEqual(1e100, mixed.M33, 1e100 * 1e-14);

        Assert.IsTrue(Matrix4x4F64.CreateTranslation(1e20, -1e15, 1e10).TryInvert(out var translated));
        Assert.AreEqual(Matrix4x4F64.CreateTranslation(-1e20, 1e15, -1e10), translated);

        Assert.IsTrue(Matrix4x4F64.CreateTranslation(1e300, 0, 0).TryInvert(out translated));
        Assert.AreEqual(Matrix4x4F64.CreateTranslation(-1e300, 0, 0), translated);

        // No negative zero in clean results.
        Assert.IsTrue(Matrix4x4F64.CreateScale(2, 2, 2).TryInvert(out var half));
        Assert.AreEqual("0.5, 0, 0, 0, 0, 0.5, 0, 0, 0, 0, 0.5, 0, 0, 0, 0, 1", half.ToString());

        // Regression cases for extreme exponent spreads and subnormal scales (direct component assertions).
        {
            // Singular matrix with identical rows whose unscaled 4-fold products would underflow.
            var h = Math.ScaleB(1, 358);
            Refuses(new Matrix4x4F64(
                h, 1, 0.5, 0,
                h, 2, 0, 0,
                h, 1, 0.5, 0,
                h, 0, 0, 1));
        }
        {
            // Invertible matrix with 2^1200 spread where a 2x2 minor would underflow without separated exponents.
            var h = Math.ScaleB(1, 600);
            var t = 1 / h;
            var m = new Matrix4x4F64(
                h, 1, 0, 0,
                0, 1, t, 0,
                0, 0, t, 0,
                0, 0, 0, 1);
            Assert.IsTrue(m.TryInvert(out var inv));
            Assert.AreEqual(new Matrix4x4F64(
                t, -t, t, 0,
                0, 1, -1, 0,
                0, 0, h, 0,
                0, 0, 0, 1), inv);
            Assert.AreEqual(Matrix4x4F64.Identity, m * inv);
        }
        {
            // Promoted 2D matrix with 2^1200 spread in row 0.
            var h = Math.ScaleB(1, 600);
            var t = 1 / h;
            Matrix4x4F64 m = new Matrix3x2F64(h, t, 0, t, 0, 0);
            Assert.IsTrue(m.TryInvert(out var inv));
            Assert.AreEqual(new Matrix4x4F64(
                t, -t, 0, 0,
                0, h, 0, 0,
                0, 0, 1, 0,
                0, 0, 0, 1), inv);
            Assert.AreEqual(Matrix4x4F64.Identity, m * inv);
        }
        {
            // Subnormal scale 2^-1023 whose inverse 2^1023 is finite.
            var t = Math.ScaleB(1, -1023);
            var expectedScale = Math.ScaleB(1, 1023);
            Assert.IsTrue(Matrix4x4F64.CreateScale(t, t, t).TryInvert(out var invScale));
            Assert.AreEqual(Matrix4x4F64.CreateScale(expectedScale, expectedScale, expectedScale), invScale);

            var scaledIdentity = new Matrix4x4F64(
                t, 0, 0, 0,
                0, t, 0, 0,
                0, 0, t, 0,
                0, 0, 0, t);
            Assert.IsTrue(scaledIdentity.TryInvert(out var invScaledIdentity));
            Assert.AreEqual(new Matrix4x4F64(
                expectedScale, 0, 0, 0,
                0, expectedScale, 0, 0,
                0, 0, expectedScale, 0,
                0, 0, 0, expectedScale), invScaledIdentity);
        }

        // Singular and near-singular matrices at every scale.
        foreach (var scale in new[] { 1e-150, 1, 1e150 })
        {
            var s = Matrix4x4F64.CreateScale(scale, scale, scale);
            Refuses(new Matrix4x4F64(1, 2, 3, 4, 2, 4, 6, 8, 0, 1, 0, 0, 0, 0, 0, 1) * s);
            Refuses(new Matrix4x4F64(0.1, 0.3, 0.7, 1.1, 0.1 * 3, 0.3 * 3, 0.7 * 3, 1.1 * 3, 1, 0, 2, 0, 0, 1, 0, 1) * s);
            Refuses(Matrix4x4F64.CreateScale(scale, 0, scale));
            Refuses(Matrix4x4F64.CreateScale(scale, scale, 0));
        }

        // Zero, NaN, infinity, and overflowing inverse.
        Refuses(default);
        Refuses(Matrix4x4F64.CreateScale(double.Epsilon, 1, 1));
        Refuses(Matrix4x4F64.CreateScale(double.PositiveInfinity, 1, 1));
        Refuses(Matrix4x4F64.CreateScale(1, double.NegativeInfinity, 1));
        Refuses(Matrix4x4F64.CreateTranslation(double.PositiveInfinity, 0, 0));
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Refuses(new Matrix4x4F64(bad, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1));
            Refuses(new Matrix4x4F64(1, bad, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1));
            Refuses(new Matrix4x4F64(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, bad, 0, 0, 0, 1));
            Refuses(new Matrix4x4F64(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, bad));
        }

        static void Refuses(in Matrix4x4F64 matrix)
        {
            Assert.IsFalse(matrix.TryInvert(out var inverse), $"{matrix}");
            Assert.AreEqual(default, inverse);
        }
    }

    [TestMethod]
    public void Rotations_MatchCssAndSystemNumerics_AndQuartersAreExact()
    {
        for (var quarters = -16; quarters <= 16; quarters++)
        {
            var radians = quarters * (Math.PI / 2);
            var rx = Matrix4x4F64.CreateRotationX(radians);
            var ry = Matrix4x4F64.CreateRotationY(radians);
            var rz = Matrix4x4F64.CreateRotationZ(radians);

            Assert.AreEqual(rx, Matrix4x4F64.CreateRotation(1, 0, 0, radians));
            Assert.AreEqual(ry, Matrix4x4F64.CreateRotation(0, 1, 0, radians));
            Assert.AreEqual(rz, Matrix4x4F64.CreateRotation(0, 0, 1, radians));
            Assert.AreEqual((Matrix4x4F64)Matrix3x2F64.CreateRotation(radians), rz);
            Assert.AreEqual((quarters & 3) == 0, rx.IsIdentity);
            Assert.AreEqual((quarters & 3) == 0, ry.IsIdentity);
            Assert.AreEqual((quarters & 3) == 0, rz.IsIdentity);
        }

        // CSS directions: +X right, +Y down, +Z toward viewer.
        // rotateX(+90deg): bottom edge (0, 1, 0) tilts toward viewer (0, 0, 1).
        Assert.AreEqual((0.0, 0.0, 1.0, 1.0), Matrix4x4F64.CreateRotationX(Math.PI / 2).Transform(0, 1, 0));
        // rotateY(+90deg): right edge (1, 0, 0) tilts away (0, 0, -1), left edge (-1, 0, 0) toward viewer (0, 0, 1).
        Assert.AreEqual((0.0, 0.0, -1.0, 1.0), Matrix4x4F64.CreateRotationY(Math.PI / 2).Transform(1, 0, 0));
        // rotateZ(+90deg): right edge (1, 0, 0) turns clockwise to bottom (0, 1, 0).
        Assert.AreEqual((0.0, 1.0, 0.0, 1.0), Matrix4x4F64.CreateRotationZ(Math.PI / 2).Transform(1, 0, 0));

        // Arbitrary axes match System.Numerics.Matrix4x4.CreateFromAxisAngle and handle unnormalized / extreme / zero axes.
        var random = new RandomNumbers(104);
        for (var i = 0; i < 200; i++)
        {
            double ax = random.Next(-10, 10), ay = random.Next(-10, 10), az = random.Next(-10, 10);
            if (ax == 0 && ay == 0 && az == 0)
            {
                ax = 1;
            }
            var angle = random.Next(-Math.PI * 4, Math.PI * 4);
            var actual = Matrix4x4F64.CreateRotation(ax, ay, az, angle);
            var unit = Vector3.Normalize(new Vector3((float)ax, (float)ay, (float)az));
            var numerics = Matrix4x4.CreateFromAxisAngle(unit, (float)angle);
            AssertNearMatrix((Matrix4x4F64)numerics, actual, 1e-5);

            // Inverse rotation is the opposite angle.
            AssertNearIdentity(actual * Matrix4x4F64.CreateRotation(ax, ay, az, -angle), 1e-14, $"{actual}");
            // Scaling the axis does not change the rotation.
            AssertNearMatrix(actual, Matrix4x4F64.CreateRotation(ax * 1e200, ay * 1e200, az * 1e200, angle), 1e-14);
            AssertNearMatrix(actual, Matrix4x4F64.CreateRotation(ax * 1e-200, ay * 1e-200, az * 1e-200, angle), 1e-14);
        }

        Assert.AreEqual(Matrix4x4F64.Identity, Matrix4x4F64.CreateRotation(0, 0, 0, 0.7));
        Assert.IsFalse(Matrix4x4F64.CreateRotation(0, 0, 0, double.NaN).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreateRotation(double.NaN, 0, 1, 0.5).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreateRotation(double.PositiveInfinity, 0, 0, 0.5).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreateRotationX(double.NaN).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreateRotationY(double.PositiveInfinity).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreateRotationZ(double.NegativeInfinity).IsFinite);
        Assert.AreEqual("1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1", Matrix4x4F64.CreateRotationX(0).ToString());
        Assert.AreEqual("1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1", Matrix4x4F64.CreateRotationY(0).ToString());
        Assert.AreEqual("1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1", Matrix4x4F64.CreateRotationZ(0).ToString());
    }

    [TestMethod]
    public void Perspective_MatchesCss()
    {
        var p = Matrix4x4F64.CreatePerspective(500);
        Assert.AreEqual((10.0, 20.0, 0.0, 1.0), p.Transform(10, 20, 0));
        Assert.AreEqual((10.0, 20.0, 250.0, 0.5), p.Transform(10, 20, 250)); // Projected (20, 40): twice as large
        Assert.AreEqual((10.0, 20.0, 500.0, 0.0), p.Transform(10, 20, 500)); // At the viewer
        Assert.AreEqual((10.0, 20.0, 750.0, -0.5), p.Transform(10, 20, 750)); // Behind the viewer
        Assert.AreEqual((10.0, 20.0, -500.0, 2.0), p.Transform(10, 20, -500)); // Half as large

        var origin = new PointF64(300, 200);
        var withOrigin = Matrix4x4F64.CreatePerspective(500, origin);
        var composed = Matrix4x4F64.CreateTranslation(-origin.X, -origin.Y, 0) * p * Matrix4x4F64.CreateTranslation(origin.X, origin.Y, 0);
        AssertNearMatrix(composed, withOrigin, 1e-14);
        var atOrigin = withOrigin.Transform(origin.X, origin.Y, 250);
        Assert.AreEqual(origin.X, atOrigin.X / atOrigin.W, 1e-12);
        Assert.AreEqual(origin.Y, atOrigin.Y / atOrigin.W, 1e-12);

        // Infinite perspective is identity, 0 or NaN is not finite.
        Assert.AreEqual(Matrix4x4F64.Identity, Matrix4x4F64.CreatePerspective(double.PositiveInfinity));
        Assert.AreEqual(Matrix4x4F64.Identity, Matrix4x4F64.CreatePerspective(double.PositiveInfinity, origin));
        Assert.AreEqual("1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1", Matrix4x4F64.CreatePerspective(double.PositiveInfinity).ToString());
        Assert.IsFalse(Matrix4x4F64.CreatePerspective(0).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreatePerspective(double.NaN).IsFinite);
        Assert.IsFalse(Matrix4x4F64.CreatePerspective(0, origin).IsFinite);
    }

    [TestMethod]
    public void ConversionsAndQueries_MatchEveryElement()
    {
        var random = new RandomNumbers(105);
        for (var i = 0; i < 500; i++)
        {
            var m2 = new Matrix3x2F64(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());
            Matrix4x4F64 m4 = m2;
            var p = new PointF64(random.NextFinite(), random.NextFinite());
            var p2 = m2.Transform(p);
            var p4 = m4.Transform(p);
            Assert.AreEqual(p2.X, p4.X);
            Assert.AreEqual(p2.Y, p4.Y);
            Assert.AreEqual(0.0, p4.Z);
            Assert.AreEqual(1.0, p4.W);

            var m2b = new Matrix3x2F64(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());
            Matrix4x4F64 prod2 = m2 * m2b;
            AssertNearMatrix(prod2, m4 * (Matrix4x4F64)m2b, 1e-10 * (1 + MaxAbs(prod2)));

            var sys = (Matrix4x4)m4;
            Assert.AreEqual(sys, (Matrix4x4)(Matrix4x4F64)sys);
        }

        Assert.IsTrue(Matrix4x4F64.Identity.IsIdentity);
        Assert.IsTrue(Matrix4x4F64.Identity.IsFinite);
        Assert.IsFalse(default(Matrix4x4F64).IsIdentity);
        Assert.IsTrue(default(Matrix4x4F64).IsFinite);

        // Changing any single element breaks IsIdentity, and any NaN/infinity breaks IsFinite.
        for (var index = 0; index < 16; index++)
        {
            var values = new double[16];
            values[0] = values[5] = values[10] = values[15] = 1;
            values[index] = 2;
            var changed = FromArray(values);
            Assert.IsFalse(changed.IsIdentity, $"{index}");
            Assert.IsTrue(changed.IsFinite, $"{index}");
            Assert.IsTrue(changed == FromArray(values));
            Assert.IsTrue(changed != Matrix4x4F64.Identity);

            values[index] = double.NaN;
            var withNaN = FromArray(values);
            Assert.IsFalse(withNaN.IsIdentity, $"{index}");
            Assert.IsFalse(withNaN.IsFinite, $"{index}");
            Assert.IsFalse(withNaN == FromArray(values), $"{index}");
            Assert.IsTrue(withNaN.Equals(withNaN), $"{index}");
            Assert.IsTrue(withNaN.Equals((object)withNaN), $"{index}");

            values[index] = double.PositiveInfinity;
            Assert.IsFalse(FromArray(values).IsFinite, $"{index}");
        }
    }

    private static Matrix4x4F64 NextMatrix(RandomNumbers random) => new(
        random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(),
        random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(),
        random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(),
        random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());

    private static Matrix4x4F64 NextWellConditioned(RandomNumbers random, int index) => (index % 3) switch
    {
        0 => Matrix4x4F64.CreateTranslation(random.Next(-500, 500), random.Next(-500, 500), random.Next(-200, 200))
            * Matrix4x4F64.CreateRotation(random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-Math.PI, Math.PI))
            * Matrix4x4F64.CreatePerspective(random.Next(100, 2000), new(random.Next(-400, 400), random.Next(-400, 400))),
        1 => Matrix4x4F64.CreateScale(random.Next(0.2, 5), random.Next(0.2, 5), random.Next(0.2, 5))
            * Matrix4x4F64.CreateRotationX(random.Next(-Math.PI, Math.PI))
            * Matrix4x4F64.CreateRotationY(random.Next(-Math.PI, Math.PI))
            * Matrix4x4F64.CreateTranslation(random.Next(-1000, 1000), random.Next(-1000, 1000), random.Next(-500, 500)),
        _ => new Matrix4x4F64(
            random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-0.01, 0.01),
            random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-0.01, 0.01),
            random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-0.01, 0.01),
            random.Next(-100, 100), random.Next(-100, 100), random.Next(-100, 100), 1),
    };

    private static Matrix4x4F64 FromArray(double[] v) => new(
        v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15]);

    private static double MaxAbs(in Matrix4x4F64 m)
    {
        double[] values = [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];
        return values.Max(Math.Abs);
    }

    private static void AssertNearIdentity(in Matrix4x4F64 m, double tolerance, string message)
        => AssertNearMatrix(Matrix4x4F64.Identity, m, tolerance, message);

    private static void AssertNearMatrix(in Matrix4x4F64 expected, in Matrix4x4F64 actual, double tolerance, string message = "")
    {
        Assert.AreEqual(expected.M11, actual.M11, tolerance, message);
        Assert.AreEqual(expected.M12, actual.M12, tolerance, message);
        Assert.AreEqual(expected.M13, actual.M13, tolerance, message);
        Assert.AreEqual(expected.M14, actual.M14, tolerance, message);
        Assert.AreEqual(expected.M21, actual.M21, tolerance, message);
        Assert.AreEqual(expected.M22, actual.M22, tolerance, message);
        Assert.AreEqual(expected.M23, actual.M23, tolerance, message);
        Assert.AreEqual(expected.M24, actual.M24, tolerance, message);
        Assert.AreEqual(expected.M31, actual.M31, tolerance, message);
        Assert.AreEqual(expected.M32, actual.M32, tolerance, message);
        Assert.AreEqual(expected.M33, actual.M33, tolerance, message);
        Assert.AreEqual(expected.M34, actual.M34, tolerance, message);
        Assert.AreEqual(expected.M41, actual.M41, tolerance, message);
        Assert.AreEqual(expected.M42, actual.M42, tolerance, message);
        Assert.AreEqual(expected.M43, actual.M43, tolerance, message);
        Assert.AreEqual(expected.M44, actual.M44, tolerance, message);
    }

    private static void Near(ExactNumber expected, double size, double actual, int ulps = 3)
        => Assert.IsTrue(((ExactNumber)actual - expected).Abs() <= size * ulps * s_roundingError, $"{expected} but was {actual}");
}
