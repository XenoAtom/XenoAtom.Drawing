using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class PooledBufferTests
{
    [TestMethod]
    public void Span_HasTheLength()
    {
        foreach (var length in new[] { 0, 1, 7, 16, 1000 })
        {
            Check<byte>(length, i => (byte)i);
            Check<char>(length, i => (char)i);
            Check<bool>(length, i => i % 3 == 0);
            Check<Vector4>(length, i => new(i, 1, 2, -i));
            Check<(byte, int, bool)>(length, i => ((byte)i, -i, true));
        }

        static void Check<T>(int length, Func<int, T> getValue) where T : unmanaged
        {
            using var buffer = new PooledBuffer<T>(length);
            Assert.AreEqual(length, buffer.Length);
            Assert.AreEqual(length, buffer.Span.Length);
            for (var i = 0; i < length; i++)
            {
                buffer.Span[i] = getValue(i);
            }
            for (var i = 0; i < length; i++)
            {
                Assert.AreEqual(getValue(i), buffer.Span[i]);
            }
        }
    }

    [TestMethod]
    public void AllTypes_UseTheSameMemory()
    {
        const int byteCount = 1 << 16;
        UseOthers(16);
        Assert.AreEqual(0, AllocatedBytes.Count(static () => Use<int>(byteCount), static () => UseOthers(byteCount)));

        static void UseOthers(int byteCount)
        {
            Use<byte>(byteCount);
            Use<char>(byteCount);
            Use<ulong>(byteCount);
            Use<Vector4>(byteCount);
            Use<(byte, int)>(byteCount);
        }

        static void Use<T>(int byteCount) where T : unmanaged
        {
            using var buffer = new PooledBuffer<T>(byteCount / Unsafe.SizeOf<T>());
            buffer.Span.Clear();
        }
    }

    [TestMethod]
    public void SecondDispose_DoesNothing()
    {
        PooledBuffer<int> first = new(1000), second = new(1000);
        (first, second) = (second, first);
        for (var i = 0; i < 2; i++)
        {
            first.Dispose();
            second.Dispose();
            Assert.AreEqual(0, first.Length);
            Assert.IsTrue(first.Span.IsEmpty);
        }

        // It has nothing after a length that is wrong for new memory, and gives nothing back.
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => first.Rent(-1));
        first.Dispose();
        CheckPool();

        // The memory from before a larger one was given back once.
        first.Rent(1000);
        first.Grow(first.Span, 1001);
        first.Rent(5000);
        first.Dispose();
        first.Dispose();
        CheckPool();

        // If an array is in the pool two times, two of these have the same one.
        static void CheckPool()
        {
            foreach (var length in new[] { 1000, 2000, 5000 })
            {
                var buffers = new PooledBuffer<int>[4];
                for (var i = 0; i < buffers.Length; i++)
                {
                    buffers[i].Rent(length);
                    buffers[i].Span.Fill(i);
                }
                for (var i = 0; i < buffers.Length; i++)
                {
                    Assert.IsFalse(buffers[i].Span.ContainsAnyExcept(i), $"The array of buffer {i} with {length} numbers is in the pool two times.");
                    buffers[i].Dispose();
                }
            }
        }
    }

    [TestMethod]
    public void Rent_KeepsMemoryThatIsLongEnough()
    {
        var buffer = default(PooledBuffer<ulong>);
        buffer.Rent(1000);
        buffer.Span.Fill(1);
        ref var start = ref buffer.Span[0];
        buffer.Rent(10);
        Assert.AreEqual(10, buffer.Length);
        Assert.IsTrue(Unsafe.AreSame(ref start, ref buffer.Span[0]));
        buffer.Rent(1000);
        Assert.IsTrue(Unsafe.AreSame(ref start, ref buffer.Span[0]));
        buffer.Rent(5000);
        Assert.AreEqual(5000, buffer.Span.Length);
        buffer.Dispose();
    }

    [TestMethod]
    public void RentAtLeast_HasAllOfTheArray()
    {
        // The pool decides how long its arrays are. A value has 12 bytes, so some bytes are left at the end.
        var array = ArrayPool<byte>.Shared.Rent(100 * 12);
        ArrayPool<byte>.Shared.Return(array);

        using var buffer = default(PooledBuffer<Vector3>);
        buffer.RentAtLeast(100);
        Assert.AreEqual(array.Length / 12, buffer.Length);
        Assert.AreEqual(array.Length / 12, buffer.Span.Length);
    }

    [TestMethod]
    public void Grow_KeepsTheValues()
    {
        // The list begins in other memory, and then grows from its own.
        Span<int> list = stackalloc int[3];
        var buffer = default(PooledBuffer<int>);
        for (var i = 0; i < 10_000; i++)
        {
            if (i == list.Length)
            {
                buffer.Grow(list, i + 1);
                Assert.IsGreaterThanOrEqualTo(2 * i, buffer.Length);
                list = buffer.Span;
            }
            list[i] = i;
        }
        for (var i = 0; i < 10_000; i++)
        {
            Assert.AreEqual(i, list[i]);
        }

        buffer.Grow(buffer.Span[..5], 100_000);
        Assert.IsGreaterThanOrEqualTo(100_000, buffer.Length);
        CollectionAssert.AreEqual((int[])[0, 1, 2, 3, 4], buffer.Span[..5].ToArray());
        buffer.Dispose();
    }

    [TestMethod]
    public void Grow_GivesTheOldMemoryBack()
    {
        Assert.AreEqual(0, AllocatedBytes.Count(GrowOften, GrowOften));

        // Other tests can have left some arrays in the pool, but not so many.
        static void GrowOften()
        {
            for (var i = 0; i < 100; i++)
            {
                using var buffer = new PooledBuffer<int>(3000);
                buffer.Grow(buffer.Span, 3001);
            }
        }
    }

    [TestMethod]
    public void WrongLengths_Throw()
    {
        Check<byte>();
        Check<int>();
        Check<Vector4>();

        static void Check<T>() where T : unmanaged
        {
            foreach (var length in new[] { -1, int.MinValue, PooledBuffer<T>.MaxLength + 1, int.MaxValue })
            {
                var buffer = new PooledBuffer<T>(10);
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PooledBuffer<T>(length));
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.Rent(length));
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.RentAtLeast(length));

                // The memory from before is still there.
                Assert.AreEqual(10, buffer.Length);
                buffer.Dispose();
            }
        }
    }
}
