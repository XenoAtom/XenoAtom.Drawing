using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
[TestCategory("Part3")]
public sealed class ImageCacheTests
{
    private const int MaxTextureSize = 4096;

    [TestMethod]
    public void SmallImages_ShareAPageWithoutTouching()
    {
        var random = new RandomNumbers(1);
        var cache = new ImageCache(MaxTextureSize);
        var bitmaps = new List<Bitmap>();
        var places = new Dictionary<ImagePage, List<Rect32>>();
        cache.BeginFrame();
        for (var i = 0; i < 1500; i++)
        {
            // Many icons, and some of all sizes.
            var size = random.NextInt(4) > 0 ? new Size32(16 << random.NextInt(3), 16 << random.NextInt(3)) : new(1 + random.NextInt(256), 1 + random.NextInt(256));
            var bitmap = CreateBitmap(size);
            bitmaps.Add(bitmap);
            ref var image = ref cache[cache.GetImage(bitmap, isFloat: i % 5 == 0, isLive: false)];
            Assert.AreEqual(size, image.Size);
            Assert.IsTrue(image.Page!.IsShared);
            Assert.AreEqual(i % 5 == 0, image.Page.IsFloat);
            Assert.IsLessThanOrEqualTo(image.Page.Levels, image.Levels);

            // Also in the smallest level, no pixel belongs to two images.
            var level = image.Levels - 1;
            Assert.AreEqual(new Point32(image.Place.X >> level << level, image.Place.Y >> level << level), image.Place);
            var pixels = (1 << level) - 1;
            var place = new Rect32(image.Place.X, image.Place.Y, image.Place.X + (size.Width + pixels & ~pixels), image.Place.Y + (size.Height + pixels & ~pixels));
            Assert.IsTrue(new Rect32(Point32.Zero, image.Page.Size).Contains(place), place.ToString());
            if (!places.TryGetValue(image.Page, out var others))
            {
                places.Add(image.Page, others = []);
            }
            foreach (var other in others)
            {
                Assert.IsTrue(Rect32.Intersect(place, other).IsEmpty, $"{place} and {other}");
            }
            others.Add(place);
        }
        cache.EndFrame();

        Assert.AreEqual(bitmaps.Count, cache.Count);
        Assert.AreEqual(bitmaps.Count, cache.NewImages.Length);
        Assert.HasCount(places.Count, cache.Pages);
        Assert.AreEqual(512, cache.Pages[0].Size.Width);

        // The images of a page follow each other.
        var orders = new List<long>();
        foreach (var index in cache.NewImages)
        {
            orders.Add(cache[index].Page!.Order);
        }
        CollectionAssert.AreEqual(orders.Order().ToArray(), orders);
        cache.OnUploaded();

        // They have their places in the next frame too.
        var count = cache.Pages.Count;
        cache.BeginFrame();
        foreach (var bitmap in bitmaps)
        {
            cache.GetImage(bitmap, isFloat: false, isLive: false);
        }
        Assert.IsTrue(cache.NewImages.IsEmpty);
        Assert.HasCount(count, cache.Pages);
    }

    [TestMethod]
    public void LargeAndLiveImages_HaveTheirOwnPage()
    {
        var cache = new ImageCache(1024);
        var (large, live) = (CreateBitmap(new(257, 3)), new WritableBitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque));
        cache.BeginFrame();
        var indices = new[] { cache.GetImage(large, false, false), cache.GetImage(live, false, true), cache.GetImage(live, false, true) };
        cache.EndFrame();
        Assert.AreEqual(indices[1], indices[2]);
        Assert.HasCount(2, cache.Pages);
        CollectionAssert.AreEqual(new[] { indices[0] }, cache.NewImages.ToArray());
        CollectionAssert.AreEqual(new[] { indices[1] }, cache.LiveImages.ToArray());
        Assert.IsFalse(cache.Pages.Any(page => page.IsShared));
        Assert.IsTrue(cache[indices[0]].Page!.CanReset);
        Assert.IsFalse(cache[indices[1]].Page!.CanReset);

        // All levels down to one pixel
        Assert.AreEqual((new Size32(257, 3), 9), (cache[indices[0]].Size, cache[indices[0]].Levels));
        Assert.AreEqual((new Size32(8, 8), 4), (cache[indices[1]].Size, cache[indices[1]].Levels));

        // Without room for a shared page, a small image has its own too.
        cache = new ImageCache(100);
        cache.BeginFrame();
        ref var small = ref cache[cache.GetImage(CreateBitmap(new(99, 100)), false, false)];
        Assert.IsFalse(small.Page!.IsShared);
        Assert.AreEqual(new Size32(99, 100), small.Page.Size);
    }

    [TestMethod]
    [DataRow(65536, 1)]
    [DataRow(1, 65536)]
    public void TheLargestImage_FitsThePairsOfTheShaders(int width, int height)
    {
        var cache = new ImageCache(65536);
        cache.BeginFrame();
        var bitmap = CreateBitmap(new(width, height));
        var large = cache[cache.GetImage(bitmap, false, false)].Large!;
        cache.Use(large);
        var size = cache[cache.GetWholeImage(large)].Size;
        Assert.AreEqual(new Size32(Math.Max(1, width / 2), Math.Max(1, height / 2)), size);
        var packed = GpuImage.Pack(size.Width, size.Height);
        Assert.AreEqual(size, new Size32((int)(packed & 0xFFFF), (int)(packed >> 16)));
    }

    [TestMethod]
    public void TwoMissingParts_LeaveTheImageOnlyOnce()
    {
        var cache = new ImageCache(256);
        cache.BeginFrame();
        var bitmap = CreateBitmap(new(512, 4));
        var image = cache[cache.GetImage(bitmap, false, false)].Large!;
        cache.Use(image);
        for (var y = 0; y < 2; y++)
        {
            Assert.IsTrue(LargeImageDraw.TryCreate(image, cache.WindowLimits, new(0, y, 512, y + 1), Matrix3x2F64.CreateScale(8, 1),
                ImageFilter.Nearest, new(0, 0, 64, 4), new(64, 4), default, out var draw));
            Assert.IsTrue(cache.GetWindow(image, draw).Window!.IsCrop);
        }
        var copy = cache[cache.GetSmallCopy(image)].Page!;
        Assert.IsFalse(image.Pages.Any(page => page.CanReset));
        foreach (var page in image.Pages.Where(page => page != copy).ToArray())
        {
            cache.Fail(page);
        }
        cache.BeginFrame();
        Assert.AreEqual(0, cache.Count);
        Assert.IsEmpty(cache.Pages);
        var first = cache.GetImage(bitmap, false, false);
        var second = cache.GetImage(CreateBitmap(new(20, 20)), false, false);
        Assert.AreNotEqual(first, second);
        Assert.AreEqual(bitmap.Id, cache[first].Id);
    }

    [TestMethod]
    public void TooManyBytes_OldestPagesLeave()
    {
        // Three images fit, without smaller levels.
        var bitmaps = Enumerable.Range(0, 5).Select(_ => CreateBitmap(new(300, 300))).ToArray();
        var cache = new ImageCache(MaxTextureSize, 3 * ImageLevels.GetBytes(new(300, 300), 1, isFloat: false));
        Draw(0, 1);
        Draw(1, 2);
        Assert.HasCount(3, cache.Pages);
        Assert.IsEmpty(cache.OldPages);

        Draw(3);
        Assert.HasCount(1, cache.OldPages);
        AssertCached(false, true, true, true, false);

        // What a frame needs stays, even if it is too much.
        Draw(0, 1, 2, 3, 4);
        AssertCached(true, true, true, true, true);
        Draw(4);
        Assert.HasCount(3, cache.Pages);
        Assert.AreEqual(3 * ImageLevels.GetBytes(new(300, 300), 1, isFloat: false), cache.Bytes);

        void Draw(params int[] indices)
        {
            cache.BeginFrame();
            foreach (var index in indices)
            {
                var image = cache.GetImage(bitmaps[index], false, false);
                Assert.AreEqual(bitmaps[index].Id, cache[image].Id);
            }
            cache.EndFrame();
            foreach (var index in indices)
            {
                Assert.IsNotNull(cache[cache.GetImage(bitmaps[index], false, false)].Page);
            }
            cache.OnUploaded();
        }

        void AssertCached(params bool[] expected)
        {
            var count = cache.Count;
            Assert.AreEqual(expected.Count(isCached => isCached), count);
            cache.BeginFrame();
            for (var i = 0; i < expected.Length; i++)
            {
                if (expected[i])
                {
                    cache.GetImage(bitmaps[i], false, false);
                }
            }
            Assert.IsTrue(cache.NewImages.IsEmpty);
            Assert.AreEqual(count, cache.Count);
        }
    }

    [TestMethod]
    public void SmallerLevels_NeedMemoryFromTheFirstDrawThatReadsThem()
    {
        var cache = new ImageCache(MaxTextureSize);
        var (small, large) = (CreateBitmap(new(100, 80)), CreateBitmap(new(300, 200)));
        long shared = ImageLevels.GetBytes(new(512, 512), 7, isFloat: false), alone = 300 * 200 * 4;
        foreach (var (levels, bytes) in new[] { (false, alone), (true, ImageLevels.GetBytes(new(300, 200), 9, isFloat: false)), (false, ImageLevels.GetBytes(new(300, 200), 9, isFloat: false)) })
        {
            cache.BeginFrame();
            foreach (var bitmap in new[] { small, large })
            {
                var index = cache.GetImage(bitmap, false, false);
                if (levels)
                {
                    cache.UseLevels(index);
                    cache.UseLevels(index);
                }
                Assert.AreEqual(levels, cache.NeedsLevels(cache[index]));
            }
            cache.EndFrame();
            Assert.AreEqual(shared + bytes, cache.Bytes);
            Assert.AreEqual(levels ? 2 : 0, cache.ImagesWithoutLevels.Length);
        }
    }

    [TestMethod]
    public void LostImages_LeaveWithTheirPages()
    {
        var cache = new ImageCache(MaxTextureSize);
        cache.BeginFrame();
        var kept = CreateBitmap(new(64, 64));
        AddLost(cache, 63, new(64, 64)); // More than a half of the first page
        cache.GetImage(kept, false, false);
        AddLost(cache, 1, new(300, 300));
        cache.EndFrame();
        cache.OnUploaded();
        Assert.HasCount(2, cache.Pages);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        for (var i = 0; i < 200; i++)
        {
            cache.BeginFrame();
            cache.EndFrame();
        }
        Assert.AreEqual(0, cache.Count);
        Assert.HasCount(0, cache.Pages);
        Assert.HasCount(2, cache.OldPages);

        // The one that is still there gets a place in a new page.
        cache.BeginFrame();
        cache.GetImage(kept, false, false);
        Assert.AreEqual(1, cache.NewImages.Length);
        Assert.HasCount(1, cache.Pages);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void AddLost(ImageCache cache, int count, Size32 size)
        {
            for (var i = 0; i < count; i++)
            {
                cache.GetImage(CreateBitmap(size), false, false);
            }
        }
    }

    [TestMethod]
    public void WithoutMemory_AnImageHasNoPage_UntilTheNextFrame()
    {
        var cache = new ImageCache(MaxTextureSize);
        var (small, large, live) = (CreateBitmap(new(8, 8)), CreateBitmap(new(300, 300)), new WritableBitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque));
        cache.BeginFrame();
        cache.GetImage(small, false, false);
        cache.Fail(cache[cache.GetImage(large, false, false)].Page!);
        cache.Fail(cache[cache.GetImage(live, false, true)].Page!);
        cache.OnUploaded();
        Assert.IsTrue(cache.HasFailedImages);
        Assert.HasCount(2, cache.OldPages);

        // The frame is built again, without them.
        Assert.IsNotNull(cache[cache.GetImage(small, false, false)].Page);
        Assert.IsNull(cache[cache.GetImage(large, false, false)].Page);
        Assert.IsNull(cache[cache.GetImage(live, false, true)].Page);
        Assert.IsTrue(cache.NewImages.IsEmpty);
        cache.EndFrame();

        cache.BeginFrame();
        Assert.IsFalse(cache.HasFailedImages);
        Assert.AreEqual(1, cache.Count);
        Assert.IsNotNull(cache[cache.GetImage(large, false, false)].Page);
        Assert.IsNotNull(cache[cache.GetImage(live, false, true)].Page);
        Assert.AreEqual(1, cache.NewImages.Length);
        Assert.AreEqual(1, cache.LiveImages.Length);
    }

    [TestMethod]
    public void AfterAFrameThatFailed_ClearForgetsTheNewImages()
    {
        // The upload has thrown, and nobody has the images any more.
        var cache = new ImageCache(MaxTextureSize);
        cache.BeginFrame();
        AddLost(cache);
        cache.EndFrame();
        cache.Clear();
        Assert.HasCount(2, cache.OldPages);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var kept = CreateBitmap(new(64, 64));
        for (var i = 0; i < 200; i++)
        {
            cache.BeginFrame();
            cache.GetImage(kept, false, false);
            cache.EndFrame();
            Assert.AreEqual(1, cache.NewImages.Length);
            Assert.IsNotNull(cache[cache.NewImages[0]].Page);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void AddLost(ImageCache cache)
        {
            cache.GetImage(CreateBitmap(new(64, 64)), false, false);
            cache.GetImage(CreateBitmap(new(300, 300)), false, false);
        }
    }

    [TestMethod]
    public void TwoListsOfPhotos_ReuseAllTheirPages()
    {
        const int Count = 65;
        var size = new Size32(300, 10);
        var cache = new ImageCache(MaxTextureSize, Count * ImageLevels.GetBytes(size, 1, false));
        var photos = Enumerable.Range(0, 2 * Count).Select(_ => CreateBitmap(size)).ToArray();
        DrawBoth();
        Assert.AreEqual(0, AllocatedBytes.Count(DrawBoth, DrawBoth));

        void DrawBoth()
        {
            for (var start = 0; start < photos.Length; start += Count)
            {
                cache.BeginFrame();
                foreach (var photo in photos.AsSpan(start, Count))
                {
                    cache.GetImage(photo, false, false);
                }
                cache.EndFrame();
                ImageStore.DisposeOldPages(cache);
                cache.OnUploaded();
            }
        }
    }

    [TestMethod]
    public void SameImages_AllocateNothing()
    {
        var bitmaps = Enumerable.Range(1, 300).Select(i => CreateBitmap(new(i, 20))).ToArray();
        var cache = new ImageCache(MaxTextureSize);
        for (var i = 0; i < 3; i++)
        {
            Draw();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 300; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw()
        {
            cache.BeginFrame();
            foreach (var bitmap in bitmaps)
            {
                cache.GetImage(bitmap, false, false);
            }
            cache.EndFrame();
            cache.OnUploaded();
        }
    }

    [TestMethod]
    public void SubframeEndFrame_KeepsPagesUsedInPreviousFrameUntilLastPart()
    {
        var cache = new ImageCache(MaxTextureSize, maxBytes: 1536 << 10);
        var mainBitmap = CreateBitmap(new(512, 512)); // 1 MiB
        var staleBitmap = CreateBitmap(new(512, 512)); // 1 MiB
        var subBitmap = CreateBitmap(new(512, 512)); // 1 MiB

        // Frame 1: staleBitmap used.
        cache.BeginFrame();
        cache.BeginFrame(isPart: true);
        cache.GetImage(staleBitmap, false, false);
        cache.EndFrame(isLastPart: true);

        // Frame 2: mainBitmap used (staleBitmap is no longer used -> evicted at last part).
        cache.BeginFrame();
        cache.BeginFrame(isPart: true);
        cache.GetImage(mainBitmap, false, false);
        cache.EndFrame(isLastPart: true);
        var mainPage = cache.Find(mainBitmap).Page!;
        Assert.Contains(mainPage, cache.Pages);

        // Frame 3, part 1 (e.g. PictureImage sub-pass): uses subBitmap -> exceeds 1.5 MiB budget, but must keep mainBitmap from Frame 2.
        cache.BeginFrame();
        cache.BeginFrame(isPart: true);
        cache.GetImage(subBitmap, false, false);
        cache.EndFrame(isLastPart: false);
        Assert.Contains(mainPage, cache.Pages);

        // Frame 3, part 2 (main pass): uses mainBitmap -> stays.
        cache.BeginFrame(isPart: true);
        cache.GetImage(mainBitmap, false, false);
        cache.EndFrame(isLastPart: true);
        Assert.Contains(mainPage, cache.Pages);

        // Frame 4: only subBitmap is used -> mainBitmap IS evicted at last part.
        cache.BeginFrame();
        cache.BeginFrame(isPart: true);
        cache.GetImage(subBitmap, false, false);
        cache.EndFrame(isLastPart: true);
        Assert.DoesNotContain(mainPage, cache.Pages);
    }

    [TestMethod]
    public void FailedSmallCopyAndWholeImage_DoesNotDuplicateFreeIndex()
    {
        // Regression for Astra Finding 1: when both small-copy and whole-image uploads fail on a LargeImage,
        // removing the parent removes WholeImageKey; BeginFrame must not push wholeIndex onto _freeIndices a second time.
        var cache = new ImageCache(MaxTextureSize, maxBytes: 2L << 20);
        var largeBitmap = CreateBitmap(new(1024, 1024));
        cache.BeginFrame();
        var parentIndex = cache.GetImage(largeBitmap, isFloat: false, isLive: false);
        var large = cache[parentIndex].Large;
        Assert.IsNotNull(large, "Expected LargeImage under 2 MiB budget.");
        cache.Use(large);
        var smallIndex = cache.GetSmallCopy(large);
        var wholeIndex = cache.GetWholeImage(large);
        var smallPage = cache[smallIndex].Page!;
        var wholePage = cache[wholeIndex].Page!;
        cache.EndFrame();

        // Both uploads fail in the same frame, queueing smallIndex, parentIndex, and wholeIndex in _failedImages.
        cache.Fail(smallPage);
        cache.Fail(wholePage);

        // Next frame removes all failed entries; two newly added images must receive distinct cache indices.
        cache.BeginFrame();
        var a = CreateBitmap(new(64, 64));
        var b = CreateBitmap(new(64, 64));
        var indexA = cache.GetImage(a, isFloat: false, isLive: false);
        var indexB = cache.GetImage(b, isFloat: false, isLive: false);
        Assert.AreNotEqual(indexA, indexB, "Duplicate free index caused two images to share a cache slot.");
        Assert.AreEqual(a.Id, cache[indexA].Id);
        Assert.AreEqual(b.Id, cache[indexB].Id);
        cache.EndFrame();
    }

    private static Bitmap CreateBitmap(Size32 size) => Bitmap.Create(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (_, _) => { });
}
