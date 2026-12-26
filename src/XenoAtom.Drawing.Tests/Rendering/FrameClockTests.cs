namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests what a <see cref="FrameClock"/> finds too old.</summary>
[TestClass]
public sealed class FrameClockTests
{
    private const int MaxAge = 10;

    private FrameClock _clock;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatNothingUses_IsOldAfterSomeFrames(bool areComplete)
    {
        var extent = areComplete ? FrameExtent.Complete : FrameExtent.Small;
        _clock.Begin(FrameExtent.Small);
        FrameUse unused = _clock.Use(default), used = unused;
        for (var age = 1; age <= 3 * MaxAge; age++)
        {
            _clock.Begin(extent);
            Assert.AreEqual(age > MaxAge, IsOld(unused), $"Age {age}");
            Assert.IsFalse(IsOld(used));
            used = _clock.Use(used);
        }
    }

    [TestMethod]
    public void WhatTheLastCompleteFrameHasUsed_IsNeverOld()
    {
        _clock.Begin(FrameExtent.Complete);
        FrameUse usedOnce = _clock.Use(default), usedByAreas = usedOnce;
        for (var i = 0; i < 1000; i++)
        {
            _clock.Begin(FrameExtent.Small);
            Assert.IsFalse(IsOld(usedOnce) || IsOld(usedByAreas));
            usedByAreas = i < 500 ? _clock.Use(usedByAreas) : usedByAreas;
        }

        // At its beginning, the next one has not used anything yet. What it leaves out can go after it.
        _clock.Begin(FrameExtent.Complete);
        Assert.IsFalse(IsOld(usedOnce) || IsOld(usedByAreas));
        usedByAreas = _clock.Use(usedByAreas);
        _clock.Begin(FrameExtent.Small);
        Assert.IsTrue(IsOld(usedOnce));
        Assert.IsFalse(IsOld(usedByAreas));
    }

    [TestMethod]
    public void WhatTheLastLargeFrameHasUsed_IsNeverOldEither()
    {
        // The toolbar is only in the complete frame, and the part that scrolls gets something new.
        _clock.Begin(FrameExtent.Complete);
        FrameUse toolbar = _clock.Use(default), both = toolbar;
        _clock.Begin(FrameExtent.Large);
        FrameUse first = _clock.Use(default), second = first;
        both = _clock.Use(both);
        BeginSmallFrames();
        Assert.IsFalse(IsOld(toolbar) || IsOld(both) || IsOld(first) || IsOld(second));

        _clock.Begin(FrameExtent.Large);
        second = _clock.Use(second);
        _clock.Begin(FrameExtent.Small);
        second = _clock.Use(second); // That a small area uses it too does not matter
        BeginSmallFrames();
        Assert.IsFalse(IsOld(toolbar) || IsOld(both) || IsOld(second));
        Assert.IsTrue(IsOld(first));

        // After a complete frame, only this one counts.
        _clock.Begin(FrameExtent.Complete);
        toolbar = _clock.Use(toolbar);
        BeginSmallFrames();
        Assert.IsTrue(IsOld(both) && IsOld(second));
        Assert.IsFalse(IsOld(toolbar));

        void BeginSmallFrames()
        {
            for (var i = 0; i < 10 * MaxAge; i++)
            {
                _clock.Begin(FrameExtent.Small);
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatSmallAreasUse_StaysAfterALargeFrameWithoutIt(bool isComplete)
    {
        // The next large frame can find something else for the same purpose, but the small areas use this one again and again.
        var extent = isComplete ? FrameExtent.Complete : FrameExtent.Large;
        _clock.Begin(extent);
        var use = _clock.Use(default);
        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < 10 * MaxAge; i++)
            {
                _clock.Begin(FrameExtent.Small);
                Assert.IsFalse(IsOld(use), $"Round {round}, frame {i}");
                use = _clock.Use(use);
            }
            _clock.Begin(extent);
        }
        for (var age = 2; age <= 3 * MaxAge; age++)
        {
            _clock.Begin(FrameExtent.Small);
            Assert.AreEqual(age > MaxAge, IsOld(use), $"Age {age}");
        }
    }

    [TestMethod]
    public void AfterTheLargestNumber_TheRuleIsTheSame()
    {
        // Two clocks with the same frames. The numbers of the second one begin again after 100 frames.
        object late = new FrameClock();
        typeof(FrameClock).GetProperty(nameof(FrameClock.Frame))!.SetValue(late, uint.MaxValue - 100);
        _clock = (FrameClock)late;
        var expected = new FrameClock();
        var random = new Random(1);
        var uses = new (FrameUse Expected, FrameUse Actual)[20];
        var oldCount = 0;
        for (var frame = 0; frame < 1000; frame++)
        {
            // Nothing keeps what the frame with the number 0 has used, so it is a small one.
            var extent = _clock.Frame == uint.MaxValue ? FrameExtent.Small : random.Next(20) switch { 0 => FrameExtent.Complete, 1 => FrameExtent.Large, _ => FrameExtent.Small };
            expected.Begin(extent);
            _clock.Begin(extent);
            foreach (ref var use in uses.AsSpan())
            {
                Assert.AreEqual(frame > 0 && expected.IsOld(use.Expected, MaxAge), frame > 0 && IsOld(use.Actual), $"Frame {frame}");
                oldCount += IsOld(use.Actual) ? 1 : 0;
                if (frame == 0 || random.Next(20) == 0)
                {
                    use = (expected.Use(use.Expected), _clock.Use(use.Actual));
                }
            }
        }
        Assert.IsGreaterThan(1000, oldCount);
        Assert.IsLessThan(1000u, _clock.Frame);
    }

    [TestMethod]
    public void Extent_IsTheShareOfTheTarget()
    {
        var size = new Size32(40, 10);
        var all = new Rect32(0, 0, 40, 10);
        Assert.AreEqual(FrameExtent.Complete, FrameClock.GetExtent(PixelArea.Everything.Intersect(all), size));
        Assert.AreEqual(FrameExtent.Complete, FrameClock.GetExtent(all, size));
        Assert.AreEqual(FrameExtent.Large, FrameClock.GetExtent(new Rect32(0, 0, 40, 9), size));
        Assert.AreEqual(FrameExtent.Large, FrameClock.GetExtent(new Rect32(3, 0, 13, 10), size));
        Assert.AreEqual(FrameExtent.Small, FrameClock.GetExtent(new Rect32(3, 0, 12, 10), size));

        // Two rectangles that are far from each other count together, and a huge target has more pixels than an int.
        var huge = new Size32(60_000, 60_000);
        var areas = new PixelArea(new Rect32(0, 0, 60_000, 10_000)).Union(new Rect32(0, 50_000, 60_000, 60_000));
        Assert.AreEqual(2, areas.Count);
        Assert.AreEqual(FrameExtent.Large, FrameClock.GetExtent(areas, huge));
        Assert.AreEqual(FrameExtent.Small, FrameClock.GetExtent(new Rect32(0, 0, 60_000, 10_000), huge));
    }

    private bool IsOld(FrameUse lastUse) => _clock.IsOld(lastUse, MaxAge);
}
