namespace XenoAtom.Drawing.Tests.Bitmaps;

[TestClass]
public sealed class WritableBitmapTests
{
    private static WritableBitmap Create(int width = 10, int height = 8) => new(new(width, height), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);

    private static Rect32 GetChanges(WritableBitmap bitmap, long revision)
    {
        using var reader = bitmap.LockRead();
        return reader.GetChangesSince(revision);
    }

    [TestMethod]
    public void NewBitmap_IsBlack()
    {
        var opaque = new WritableBitmap(new(5, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        CollectionAssert.AreEqual(Enumerable.Range(0, 5).SelectMany(_ => new byte[] { 0, 0, 0, 255 }).ToArray(), opaque.ToBitmap().Pixels.ToArray());
        var transparent = new WritableBitmap(new(5, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        CollectionAssert.AreEqual(new byte[20], transparent.ToBitmap().Pixels.ToArray());
        Assert.AreEqual("WritableBitmap 5 × 1, Rgba8Srgb, PremultipliedLinear", transparent.ToString());
    }

    [TestMethod]
    public void Bitmaps_AreCopiedInBothDirections()
    {
        var bitmap = TestImages.CreateRandom(new Random(1), new(7, 5), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight);
        var writable = new WritableBitmap(bitmap);
        var copy = writable.ToBitmap();
        TestImages.AssertEqual(bitmap, copy);
        using (var writer = writable.LockWrite())
        {
            writer.GetRow(0).Fill(1);
        }
        TestImages.AssertEqual(bitmap, copy);
        Assert.IsFalse(bitmap.Pixels.SequenceEqual(writable.ToBitmap().Pixels));
        Assert.ThrowsExactly<ArgumentNullException>(() => new WritableBitmap(null!));
    }

    [TestMethod]
    public void ASharedSnapshot_DetachesBeforeGivingOutTheFirstRow()
    {
        var bitmap = Create(2, 1);
        bitmap.Write(new(0, 0, 2, 1), [11, 12], 2);
        var revision = bitmap.Revision;
        var first = bitmap.Snapshot();
        var second = bitmap.Snapshot();
        using (var reader = bitmap.LockRead())
        {
            Assert.IsTrue(first.Pixels == reader.Pixels && second.Pixels == reader.Pixels);
        }
        Assert.AreEqual(revision, bitmap.Revision);
        using (var writer = bitmap.LockWrite(new(0, 0, 1, 1)))
        {
            writer.GetRow(0)[0] = 4;
            Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.Snapshot());
        }
        var third = bitmap.Snapshot();
        bitmap.Write(new(1, 0, 2, 1), [5], 1);
        Assert.IsTrue(first.Pixels.SequenceEqual((byte[])[11, 12]));
        Assert.IsTrue(second.Pixels.SequenceEqual(first.Pixels));
        Assert.IsTrue(third.Pixels.SequenceEqual((byte[])[4, 12]));
        Assert.IsTrue(bitmap.ToBitmap().Pixels.SequenceEqual((byte[])[4, 5]));
    }

    [TestMethod]
    public void AWriteOfAllPixels_ReplacesTheArraySharedWithASnapshot()
    {
        var bitmap = Create(2, 2);
        var all = new Rect32(0, 0, 2, 2);
        bitmap.Write(all, [1, 2, 3, 4], 2);
        var old = bitmap.Snapshot();
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.Write(all, [10, 20], 2));
        using (var reader = bitmap.LockRead())
        {
            Assert.IsTrue(old.Pixels == reader.Pixels);
        }
        bitmap.Write(all, [5, 6, 0, 7, 8], 3);
        Assert.IsTrue(old.Pixels.SequenceEqual((byte[])[1, 2, 3, 4]));
        var next = bitmap.Snapshot();
        bitmap.Write(all, next.Pixels, 2);
        using var result = bitmap.LockRead();
        Assert.IsTrue(result.Pixels.SequenceEqual((byte[])[5, 6, 7, 8]));
        Assert.IsTrue(result.Pixels != next.Pixels);
    }

    [TestMethod]
    public void Writer_ReachesOnlyItsArea()
    {
        var bitmap = Create();
        using (var writer = bitmap.LockWrite(new Rect32(2, 3, 5, 5)))
        {
            Assert.AreEqual(new Rect32(2, 3, 5, 5), writer.Area);
            for (var y = 0; y < 2; y++)
            {
                Assert.AreEqual(3, writer.GetRow(y).Length);
                writer.GetRow(y).Fill((byte)(y + 1));
            }
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            {
                // A second writer shows the check, because a lambda cannot use the first one.
                using var other = Create().LockWrite(new Rect32(0, 0, 1, 2));
                other.GetRow(2);
            });
        }

        var pixels = bitmap.ToBitmap();
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 10; x++)
            {
                var expected = x is >= 2 and < 5 && y is 3 or 4 ? y - 2 : 0;
                Assert.AreEqual(x is >= 2 and < 5 ? expected : 0, pixels.GetRow(y)[x], $"{x}, {y}");
            }
        }
    }

    [TestMethod]
    public void Write_CopiesPixels()
    {
        var bitmap = new WritableBitmap(new(4, 3), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        bitmap.Write(new Rect32(1, 1, 3, 3), [1, 2, 3, 4, 5, 6, 7, 8, 0, 9, 10, 11, 12, 13, 14, 15, 16], 9);
        var pixels = bitmap.ToBitmap();
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255, 1, 2, 3, 255, 5, 6, 7, 255, 0, 0, 0, 255 }, pixels.GetRow(1).ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255, 9, 10, 11, 255, 13, 14, 15, 255, 0, 0, 0, 255 }, pixels.GetRow(2).ToArray());
        Assert.AreEqual(new Rect32(1, 1, 3, 3), GetChanges(bitmap, 1));

        Assert.ThrowsExactly<ArgumentException>(() => bitmap.Write(new Rect32(0, 0, 2, 2), new byte[15], 8));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.Write(new Rect32(0, 0, 2, 2), new byte[16], 7));
    }

    [TestMethod]
    public void WrongAreas_AreRefused()
    {
        var bitmap = Create();
        foreach (var area in new Rect32[] { new(0, 0, 11, 1), new(0, 0, 1, 9), new(-1, 0, 1, 1), new(0, -1, 1, 1), new(3, 3, 3, 4), new(5, 5, 4, 6), default, new(int.MinValue, 0, int.MaxValue, 1) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.LockWrite(area), area.ToString());
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.Write(area, new byte[100], 10), area.ToString());
        }

        // None of them has kept the lock or counted as a change.
        Assert.AreEqual(1, bitmap.Revision);
        bitmap.LockWrite().Dispose();
    }

    [TestMethod]
    public void Changes_AreThoseSinceARevision()
    {
        var bitmap = Create();
        var whole = new Rect32(0, 0, 10, 8);
        var first = bitmap.Revision;
        Assert.AreEqual(1, first);
        Assert.AreEqual(Rect32.Empty, GetChanges(bitmap, first));
        Assert.AreEqual(whole, GetChanges(bitmap, 0));

        bitmap.LockWrite(new Rect32(1, 1, 2, 2)).Dispose();
        var second = bitmap.Revision;
        Assert.IsGreaterThan(first, second);
        bitmap.LockWrite(new Rect32(4, 5, 6, 7)).Dispose();
        var third = bitmap.Revision;
        Assert.AreEqual(new Rect32(1, 1, 6, 7), GetChanges(bitmap, first));
        Assert.AreEqual(new Rect32(4, 5, 6, 7), GetChanges(bitmap, second));
        Assert.AreEqual(Rect32.Empty, GetChanges(bitmap, third));

        // A revision that this bitmap never had.
        Assert.AreEqual(whole, GetChanges(bitmap, third + 1));
        Assert.AreEqual(whole, GetChanges(bitmap, -5));
        Assert.AreEqual(whole, GetChanges(bitmap, long.MinValue));
    }

    [TestMethod]
    public void Changes_ThatNobodySawAreOne()
    {
        // A thousand small changes between two frames do not make the bitmap forget the areas.
        var bitmap = Create(100, 100);
        var before = bitmap.Revision;
        for (var i = 0; i < 1000; i++)
        {
            bitmap.LockWrite(Rect32.FromSize(20 + i % 10, 30 + i % 7, 2, 3)).Dispose();
        }
        Assert.AreEqual(new Rect32(20, 30, 31, 39), GetChanges(bitmap, before));
        Assert.AreEqual(before + 1, bitmap.Revision);
    }

    [TestMethod]
    public void Changes_OfAnOldRevisionAreTheWholeBitmap()
    {
        var random = new Random(1);
        var bitmap = Create(50, 40);
        var areas = new List<Rect32> { default, default };
        for (var i = 0; i < 100; i++)
        {
            var (x, y) = (random.Next(45), random.Next(35));
            var area = Rect32.FromSize(x, y, random.Next(1, 6), random.Next(1, 6));
            bitmap.LockWrite(area).Dispose();
            areas.Add(area);
            var revision = bitmap.Revision;
            Assert.AreEqual(areas.Count - 1, revision);
            for (var since = 0; since <= revision; since++)
            {
                var expected = since == 0 || revision - since > WritableBitmap.HistoryLength ? new Rect32(0, 0, 50, 40) : areas.Skip(since + 1).Aggregate(Rect32.Empty, Rect32.Union);
                Assert.AreEqual(expected, GetChanges(bitmap, since), $"{since} of {revision}");
            }
        }
    }

    [TestMethod]
    public void SameThread_CannotEnterTwice()
    {
        var bitmap = Create();
        using (var reader = bitmap.LockRead())
        {
            Assert.AreEqual(80, reader.Pixels.Length);
            Assert.AreEqual(10, reader.GetRow(7).Length);
            Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.LockWrite());
            Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.LockRead());
            Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.ToBitmap());

            // The number is always there.
            Assert.AreEqual(1, bitmap.Revision);
        }
        bitmap.LockWrite().Dispose();
    }

    [TestMethod]
    public void AfterDispose_NothingIsReachable()
    {
        var bitmap = Create();
        var writer = bitmap.LockWrite();
        writer.Dispose();
        writer.Dispose();
        Assert.AreEqual(2, bitmap.Revision);
        try
        {
            writer.GetRow(0);
            Assert.Fail("The writer still gives pixels.");
        }
        catch (ObjectDisposedException)
        {
        }

        var reader = bitmap.LockRead();
        reader.Dispose();
        reader.Dispose();
        try
        {
            _ = reader.Pixels;
            Assert.Fail("The reader still gives pixels.");
        }
        catch (ObjectDisposedException)
        {
        }
    }

    [TestMethod]
    public void WriterCopies_EndOnlyTheirOwnChange()
    {
        var bitmap = Create();
        var writer = bitmap.LockWrite();
        var copy = writer;
        writer.Dispose();
        var revision = bitmap.Revision;
        var area = new Rect32(1, 1, 2, 2);
        using (var next = bitmap.LockWrite(area))
        {
            try
            {
                copy.GetRow(0);
                Assert.Fail("A disposed writer still gives pixels of a later change.");
            }
            catch (ObjectDisposedException)
            {
            }
            copy.Dispose();
            Assert.AreEqual(revision, bitmap.Revision);
            Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.LockRead());
        }
        Assert.AreEqual(area, GetChanges(bitmap, revision));
    }

    [TestMethod]
    public void ReaderCopies_CannotReadALaterChange()
    {
        var bitmap = Create();
        var reader = bitmap.LockRead();
        var copy = reader;
        reader.Dispose();
        using var writer = bitmap.LockWrite();
        try
        {
            _ = copy.Pixels;
            Assert.Fail("A disposed reader still gives pixels while a writer has them.");
        }
        catch (ObjectDisposedException)
        {
        }
        copy.Dispose();
        Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.LockRead());
    }

    [TestMethod]
    public void ManyThreads_NeverSeeAHalfOfAChange()
    {
        // Each change fills the bitmap with one value. A reader that copies only the changes always has a bitmap with one value.
        var bitmap = Create(64, 64);
        var isDone = false;
        var writers = Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 3000; i++)
            {
                using var writer = bitmap.LockWrite();
                var value = (byte)(writer.GetRow(0)[0] + 1);
                for (var y = 0; y < 64; y++)
                {
                    writer.GetRow(y).Fill(value);
                }
            }
        })).ToArray();
        var readers = Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
        {
            var copy = new byte[64 * 64];
            var revision = 0L;
            // A reader can start after both writers have finished. It still has to see their last change.
            while (!Volatile.Read(ref isDone) || revision != bitmap.Revision)
            {
                if (bitmap.Revision == revision)
                {
                    continue;
                }
                using (var reader = bitmap.LockRead())
                {
                    var area = reader.GetChangesSince(revision);
                    Assert.IsGreaterThan(revision, reader.Revision);
                    Assert.IsFalse(area.IsEmpty);
                    for (var y = area.Top; y < area.Bottom; y++)
                    {
                        reader.GetRow(y)[area.Left..area.Right].CopyTo(copy.AsSpan(y * 64 + area.Left));
                    }
                    revision = reader.Revision;
                }
                Assert.IsFalse(copy.AsSpan().ContainsAnyExcept(copy[0]));
            }
            Assert.AreEqual((byte)(6000 % 256), copy[0]);
        })).ToArray();
        Task.WaitAll(writers);
        Volatile.Write(ref isDone, true);
        Task.WaitAll(readers);
        Assert.AreEqual((byte)(6000 % 256), bitmap.ToBitmap().Pixels[0]);
    }

    [TestMethod]
    public void PeakLuminance_IsCopiedValidatedAndKept()
    {
        var pixels = new byte[2 * 2 * 8];
        var hdr = new Bitmap(new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, pixels) { PeakLuminance = 1000 };
        var updated = hdr.WithPeakLuminance(4000);
        Assert.AreEqual(4000, updated.PeakLuminance);
        Assert.IsTrue(hdr.Pixels.SequenceEqual(updated.Pixels));
        Assert.AreSame(hdr, hdr.WithPeakLuminance(1000));
        Assert.IsNull(hdr.WithPeakLuminance(null).PeakLuminance);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hdr.WithPeakLuminance(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hdr.WithPeakLuminance(double.NaN));

        var sdr = new Bitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[2 * 2 * 4]);
        Assert.AreSame(sdr, sdr.WithPeakLuminance(null));
        Assert.ThrowsExactly<ArgumentException>(() => sdr.WithPeakLuminance(1000));

        var writable = new WritableBitmap(hdr);
        Assert.AreEqual(1000, writable.PeakLuminance);
        Assert.AreEqual(1000, writable.Snapshot().PeakLuminance);
        Assert.AreEqual(1000, writable.ToBitmap().PeakLuminance);

        var explicitWritable = new WritableBitmap(new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque) { PeakLuminance = 2000 };
        Assert.AreEqual(2000, explicitWritable.PeakLuminance);
        Assert.AreEqual(2000, explicitWritable.Snapshot().PeakLuminance);
        Assert.AreEqual(2000, explicitWritable.ToBitmap().PeakLuminance);

        Assert.ThrowsExactly<ArgumentException>(() => new WritableBitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque) { PeakLuminance = 1000 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WritableBitmap(new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque) { PeakLuminance = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WritableBitmap(new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque) { PeakLuminance = double.PositiveInfinity });
    }
}
