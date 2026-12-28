// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public class EqualityTests
{
    /// <summary>
    /// The JIT makes other code when both sides are the same value. With AVX-512, it was wrong: a value was not equal to itself.
    /// </summary>
    [TestMethod]
    public void Values_AreEqualToThemselves()
    {
        double[] numbers = [0, -1.5, 1e300, double.PositiveInfinity, double.NaN];
        foreach (var number in numbers)
        {
            var other = (float)number;
            CheckSame(new PointF64(number, 1));
            CheckSame(new PointF32(other, 1));
            CheckSame(new SizeF64(number, 1));
            CheckSame(new InsetsF64(number, 1, 2, 3));
            CheckSame(new RectF64(number, 1, 2, 3));
            CheckSame(new RectF32(other, 1, 2, 3));
            CheckSame(new RoundedRectF64(new RectF64(0, 1, 2, 3), Math.Abs(number)));
            CheckSame(new Matrix3x2F64(1, number, 3, 4, 5, 6));
            CheckSame(new Matrix3x2F32(1, other, 3, 4, 5, 6));
            CheckSame(new MatrixPartsF64(new(1, 2), 3, number, new(5, 6)));
            CheckSame(new Matrix4x4F64(1, number, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16));
            CheckSame(Color.FromLinear(other, 0.25f, 0.5f, 1));
        }
        CheckSame(new Point32(1, 2));
        CheckSame(new Size32(1, 2));
        CheckSame(new Rect32(1, 2, 3, 4));
        CheckSame(new ColorRgba8(1, 2, 3, 4));
    }

    private static void CheckSame<T>(T value) where T : struct, IEquatable<T> => Assert.IsTrue(EqualsItself(value), $"{typeof(T).Name} {value}");

    // Optimized at once, as a hot loop is after a while.
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static bool EqualsItself<T>(T value) where T : struct, IEquatable<T> => value.Equals(value);
}
