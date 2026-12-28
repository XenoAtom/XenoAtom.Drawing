using XenoAtom.Collections;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests when <see cref="ListUse"/> wants new lists.</summary>
[TestClass]
public sealed class ListUseTests
{
    private const long Large = 100 * ListUse.LargeSize;

    [TestMethod]
    public void AHugeFrame_IsForgottenOnce()
    {
        for (var before = 0; before < 2 * ListUse.FrameCount; before++)
        {
            var use = new ListUse();
            Assert.AreEqual(0, CountChanges(ref use, before, _ => 1000));
            Assert.IsFalse(use.EndFrame(Large));
            Assert.AreEqual(1, CountChanges(ref use, 2 * ListUse.FrameCount, _ => 1000), $"After {before} frames");
            Assert.AreEqual(0, CountChanges(ref use, 10 * ListUse.FrameCount, _ => 1000), $"After {before} frames");
        }
    }

    [TestMethod]
    public void ADiscardedPeak_DoesNotShrinkItsReplacement()
    {
        var use = new ListUse();
        Assert.IsFalse(use.EndFrame(16 * ListUse.LargeSize));
        Assert.IsFalse(use.EndFrame(ListUse.LargeSize));
        Assert.AreEqual(1, CountChanges(ref use, 2 * ListUse.FrameCount, _ => 64 << 10));
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(8)]
    public void OnlyConsecutiveQuietFramesCount(int ratio)
    {
        var use = new ListUse();
        var keep = Large / ratio;
        Assert.IsFalse(use.EndFrame(Large, maxTimesTooLarge: ratio));
        for (var round = 0; round < 2; round++)
        {
            for (var i = 1; i < 600; i++)
            {
                Assert.IsFalse(use.EndFrame(keep - 1, maxTimesTooLarge: ratio));
            }
            Assert.AreEqual(round == 1, use.EndFrame(round == 0 ? keep : keep - 1, maxTimesTooLarge: ratio));
        }
    }

    [TestMethod]
    public void AChangeInEachSecond_KeepsTheLists()
    {
        var use = new ListUse();
        Assert.AreEqual(0, CountChanges(ref use, 10_000, frame => frame / 60 % 2 == 0 ? Large : 0));
        Assert.AreEqual(0, CountChanges(ref use, 10_000, frame => frame % ListUse.FrameCount == 0 ? Large : 0));
    }

    [TestMethod]
    [DataRow(Large, Large / 4, 0)]
    [DataRow(Large, Large / 4 - 1, 1)]
    [DataRow(ListUse.LargeSize, 0L, 1)]
    [DataRow(ListUse.LargeSize - 1, 0L, 0)]
    public void OnlyLargeListsWithMuchUnusedRoom_AreReplaced(long largest, long later, int expected)
    {
        var use = new ListUse();
        Assert.AreEqual(0, CountChanges(ref use, ListUse.FrameCount, _ => largest));
        Assert.AreEqual(expected, CountChanges(ref use, 10 * ListUse.FrameCount, _ => later));
    }

    [TestMethod]
    public void AfterTheChange_OnlyTheNewListsCount()
    {
        // The lists get smaller in steps, as long as each step is worth it.
        var use = new ListUse();
        long[] sizes = [Large, Large / 10, Large / 90, Large / 1000];
        int[] expected = [0, 1, 1, 1];
        for (var i = 0; i < sizes.Length; i++)
        {
            Assert.AreEqual(expected[i], CountChanges(ref use, 5 * ListUse.FrameCount, _ => sizes[i]), $"Step {i}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SmallAreas_KeepTheListsOfTheLastLargeFrame(bool isComplete)
    {
        // It needs the same again, however long the window has only drawn a caret.
        var use = new ListUse();
        Assert.IsFalse(use.EndFrame(1000));
        Assert.IsFalse(use.EndFrame(Large, isComplete ? FrameExtent.Complete : FrameExtent.Large));
        Assert.AreEqual(0, CountChanges(ref use, 100 * ListUse.FrameCount, _ => 1000, FrameExtent.Small));
        Assert.AreEqual(1, CountChanges(ref use, 3 * ListUse.FrameCount, _ => 1000));
    }

    [TestMethod]
    public void AHugeFrameBeforeTheLastCompleteOne_IsForgottenWithSmallAreas()
    {
        var use = new ListUse();
        Assert.IsFalse(use.EndFrame(Large));
        Assert.IsFalse(use.EndFrame(Large, FrameExtent.Large));
        Assert.IsFalse(use.EndFrame(1000));
        Assert.AreEqual(1, CountChanges(ref use, 3 * ListUse.FrameCount, _ => 10, FrameExtent.Small));
    }

    [TestMethod]
    public void Shrink_KeepsTheItems()
    {
        var list = new UnsafeList<int>(1000);
        for (var i = 0; i < 10; i++)
        {
            list.Add(i);
        }
        ListUse.Shrink(ref list);
        CollectionAssert.AreEqual(Enumerable.Range(0, 10).ToArray(), list.AsSpan().ToArray());
        Assert.IsLessThan(100, list.Capacity);

        list.Clear();
        ListUse.Shrink(ref list);
        Assert.AreEqual(0, list.Count);
        list.Add(5);
        Assert.AreEqual(5, list[0]);
    }

    private static int CountChanges(ref ListUse use, int count, Func<int, long> getSize, FrameExtent extent = FrameExtent.Complete)
    {
        var result = 0;
        for (var i = 0; i < count; i++)
        {
            result += use.EndFrame(getSize(i), extent) ? 1 : 0;
        }
        return result;
    }
}
