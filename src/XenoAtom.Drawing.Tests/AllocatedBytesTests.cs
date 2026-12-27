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
    [DataRow(6_192)]
    [DataRow(12_336)]
    [DataRow(24_624)]
    [DataRow(49_200)]
    [DataRow(98_352)]
    [DataRow(40)]
    [DataRow(536)]
    [DataRow(1_072)]
    [DataRow(1_584)]
    [DataRow(65_560)]
    public void TableOfCastsOrArraysOfThePool_AreNotCounted(int size)
    {
        const int header = 24;
        var (preparedCount, runCount) = (0, 0);
        Assert.AreEqual(0, AllocatedBytes.Count(() => preparedCount++, () => AllocateOnce(size)));
        Assert.AreEqual((2, 2), (preparedCount, runCount));

        // What each run allocates is none of them
        Assert.AreEqual(size, AllocatedBytes.Count(() => { }, () => Allocate(size - header)));

        // Another size counts at once
        (preparedCount, runCount) = (0, 0);
        Assert.AreEqual(size + 8, AllocatedBytes.Count(() => preparedCount++, () => AllocateOnce(size + 8)));
        Assert.AreEqual((1, 1), (preparedCount, runCount));

        void AllocateOnce(int bytes)
        {
            if (runCount++ == 0)
            {
                Allocate(bytes - header);
            }
        }
    }

    private static void Allocate(int length) => s_last = new byte[length];
}
