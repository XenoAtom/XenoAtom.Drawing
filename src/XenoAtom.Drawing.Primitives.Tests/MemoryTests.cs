using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests;

/// <summary>What an array of values looks like for a batch kernel or a GPU.</summary>
[TestClass]
public sealed class MemoryTests
{
    [TestMethod]
    public void Memory_HasTheNumbersInOrder()
    {
        CheckMemory<PointF64, double>([new(1, 2), new(3, 4)], [1, 2, 3, 4]);
        CheckMemory<PointF32, float>([new(1, 2), new(3, 4)], [1, 2, 3, 4]);
        CheckMemory<Point32, int>([new(1, 2), new(3, 4)], [1, 2, 3, 4]);
        CheckMemory<SizeF64, double>([new(1, 2), new(3, 4)], [1, 2, 3, 4]);
        CheckMemory<SizeF32, float>([new(1, 2), new(3, 4)], [1, 2, 3, 4]);
        CheckMemory<Size32, int>([new(1, 2), new(3, 4)], [1, 2, 3, 4]);
        CheckMemory<InsetsF64, double>([new(1, 2, 3, 4)], [1, 2, 3, 4]);
        CheckMemory<RectF64, double>([new(1, 2, 3, 4)], [1, 2, 3, 4]);
        CheckMemory<RectF32, float>([new(1, 2, 3, 4)], [1, 2, 3, 4]);
        CheckMemory<Rect32, int>([new(1, 2, 3, 4)], [1, 2, 3, 4]);
        CheckMemory<Matrix3x2F64, double>([new(1, 2, 3, 4, 5, 6)], [1, 2, 3, 4, 5, 6]);
        CheckMemory<MatrixPartsF64, double>([new(new(1, 2), 3, 4, new(5, 6))], [1, 2, 3, 4, 5, 6]);
        CheckMemory<Matrix3x2F32, float>([new(1, 2, 3, 4, 5, 6)], [1, 2, 3, 4, 5, 6]);
        CheckMemory<Matrix4x4F64, double>([new(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16)], [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]);
        CheckMemory<Color, float>([Color.FromLinear(1, 2, 3, 4), Color.FromLinear(5, 6, 7)], [1, 2, 3, 4, 5, 6, 7, 1]);
        CheckMemory<ColorRgba8, byte>([new(1, 2, 3, 4), new(5, 6, 7)], [1, 2, 3, 4, 5, 6, 7, 255]);

        static void CheckMemory<T, TScalar>(T[] values, TScalar[] expected) where T : unmanaged where TScalar : unmanaged
        {
            Assert.AreEqual(expected.Length * Unsafe.SizeOf<TScalar>(), values.Length * Unsafe.SizeOf<T>(), typeof(T).Name);
            CollectionAssert.AreEqual(expected, MemoryMarshal.Cast<T, TScalar>(values).ToArray(), typeof(T).Name);
        }
    }
}
