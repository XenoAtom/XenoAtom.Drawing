using System.Runtime;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Tests that <see cref="AllocatedBytes"/> counts the right action, and never returns a number after a collection.</summary>
[TestClass]
public sealed class AllocatedBytesTests
{
    private static byte[]? s_last;

    [TestMethod]
    public void OnlyTheSecondAction_IsCounted()
    {
        Assert.AreEqual(0, AllocatedBytes.Count(() => Allocate(100_000), () => { }));
        Assert.IsInRange(1000, 1100, AllocatedBytes.Count(() => Allocate(100_000), () => Allocate(1000)));
        Assert.AreNotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
    }

    [TestMethod]
    public void CollectionInOneOfTheActions_IsAnError()
    {
        foreach (var action in (Action[])[() => GC.Collect(), () => AllocateMany(1 << 20), () => AllocateMany(1000)])
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => AllocatedBytes.Count(action, () => { }));
            Assert.ThrowsExactly<InvalidOperationException>(() => AllocatedBytes.Count(() => { }, action));
            Assert.AreNotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
        }

        // 200 MB, much more than there is room for without a collection
        static void AllocateMany(int length)
        {
            for (var i = 0; i < 200_000_000 / length; i++)
            {
                Allocate(length);
            }
        }
    }

    [TestMethod]
    public void ExceptionInOneOfTheActions_ReachesTheCaller()
    {
        Assert.ThrowsExactly<NotSupportedException>(() => AllocatedBytes.Count(() => throw new NotSupportedException(), () => { }));
        Assert.ThrowsExactly<NotSupportedException>(() => AllocatedBytes.Count(() => { }, () => throw new NotSupportedException()));
        Assert.AreNotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
        Assert.AreEqual(0, AllocatedBytes.Count(() => { }, () => { }));
    }

    [TestMethod]
    [DataRow(0, 1, 0)]
    [DataRow(1, 2, 0)]
    [DataRow(2, 3, 0)]
    [DataRow(3, 3, 1024)]
    public void OnlyWhatEachRunAllocates_IsCounted(int runsThatAllocate, int runs, int expected)
    {
        const int header = 24;
        var (preparedCount, runCount) = (0, 0);
        Assert.AreEqual(expected, AllocatedBytes.Count(() => preparedCount++, () =>
        {
            if (runCount++ < runsThatAllocate)
            {
                Allocate(1024 - header);
            }
        }));
        Assert.AreEqual((runs, runs), (preparedCount, runCount));
    }

    private static void Allocate(int length) => s_last = new byte[length];
}
