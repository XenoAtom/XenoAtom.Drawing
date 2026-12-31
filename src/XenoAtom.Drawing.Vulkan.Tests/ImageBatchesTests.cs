namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
[TestCategory("Part6")]
public sealed class ImageBatchesTests
{
    private static readonly DrawRange s_all = new(0, int.MaxValue);

    [TestMethod]
    public void WithoutImages_ThereIsOneBatch()
    {
        var batches = new ImageBatches(4);
        batches.Begin();
        Assert.AreEqual((0, 1), batches.AddPass([s_all]));
        Assert.AreEqual(1, batches.Batches.Length);
        Assert.AreEqual(0, batches.Batches[0].FirstDraw);
        Assert.AreEqual(0, batches.Batches[0].PageCount);
        Assert.AreEqual((0, 0), ImageBatches.GetInstances(batches.Batches[0], []));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(16)]
    [DataRow(1000)]
    public void EachImage_HasItsTexture_InTheBatchOfItsDraw(int maxTextures)
    {
        var random = new Random(maxTextures);
        ImagePage[] pages = [.. Enumerable.Range(0, 40).Select(i => new ImagePage(i, new(8, 8), 1, isFloat: false, isShared: false))];
        var batches = new ImageBatches(maxTextures);
        for (var frame = 0; frame < 50; frame++)
        {
            batches.Begin();
            var instances = new List<GpuInstance>();
            var drawCount = random.Next(1, 200);
            for (var draw = 0; draw < drawCount; draw++)
            {
                for (var i = random.Next(1 + Math.Min(3, maxTextures)); i > 0; i--)
                {
                    batches.Add(draw, pages[random.Next(1 + random.Next(pages.Length))], draw, 1); // A draw can have several images, or one of them twice
                }
                for (var i = random.Next(4); i > 0; i--)
                {
                    // The kind is beside the number of the draw.
                    instances.Add(i == 1 ? GpuInstance.CreateSolid(0, 0, 1, 1, draw) : GpuInstance.CreateShape(0, 0, 1, 1, 0, isTurned: true, draw));
                }
            }
            var pass = batches.AddPass([s_all]);
            Assert.AreEqual((0, batches.Batches.Length), pass);

            // The batches have all instances, in their order.
            var all = instances.ToArray();
            var last = 0;
            for (var i = 0; i < batches.Batches.Length; i++)
            {
                var batch = batches.Batches[i];
                var endDraw = i == batches.Batches.Length - 1 ? drawCount : batches.Batches[i + 1].FirstDraw;
                Assert.IsLessThanOrEqualTo(maxTextures, batch.PageCount);
                var (first, end) = ImageBatches.GetInstances(batch, all);
                Assert.AreEqual(last, first);
                foreach (var instance in all[first..end])
                {
                    Assert.IsTrue(instance.DrawIndex >= batch.FirstDraw && instance.DrawIndex < endDraw);
                }
                last = end;

                var batchPages = batches.Pages.GetRange(batch.FirstPage, batch.PageCount);
                CollectionAssert.AllItemsAreUnique(batchPages);
                foreach (var use in batches.Uses)
                {
                    if (use.Draw >= batch.FirstDraw && use.Draw < endDraw)
                    {
                        Assert.AreSame(use.Page, batchPages[use.Slot]);
                    }
                }
            }
            Assert.AreEqual(all.Length, last);
        }
    }

    [TestMethod]
    public void ANewBatch_BeginsOnlyWithATextureThatHasNoPlace()
    {
        ImagePage[] pages = [.. Enumerable.Range(0, 3).Select(i => new ImagePage(i, new(8, 8), 1, isFloat: false, isShared: false))];
        var batches = new ImageBatches(2);
        batches.Begin();
        foreach (var (draw, page) in new[] { (0, 0), (2, 1), (3, 0), (5, 1), (7, 2), (8, 0), (9, 2), (12, 1) })
        {
            batches.Add(draw, pages[page], 0, 1);
        }
        batches.AddPass([s_all]);
        CollectionAssert.AreEqual(new[] { 0, 7, 12 }, Array.ConvertAll(batches.Batches.ToArray(), batch => batch.FirstDraw));
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 1, 0, 1, 0, 0 }, Array.ConvertAll(batches.Uses.ToArray(), use => use.Slot));
    }

    [TestMethod]
    [DataRow(1)] // Two places are free
    [DataRow(2)] // Exactly one
    [DataRow(3)] // None
    public void AllImagesOfADraw_AreInTheSameBatch(int before)
    {
        ImagePage[] pages = [.. Enumerable.Range(0, 5).Select(i => new ImagePage(i, new(8, 8), 1, isFloat: false, isShared: false))];
        var batches = new ImageBatches(3);
        batches.Begin();
        for (var i = 0; i < before; i++)
        {
            batches.Add(1, pages[i], i, 1);
        }
        batches.Add(7, pages[3], 10, 1);
        batches.Add(7, pages[4], 11, 1);
        batches.Add(7, pages[3], 12, 1);
        batches.AddPass([s_all]);

        var isSplit = before > 1;
        CollectionAssert.AreEqual(isSplit ? [0, 7] : new[] { 0 }, Array.ConvertAll(batches.Batches.ToArray(), batch => batch.FirstDraw));
        var slots = Array.ConvertAll(batches.Uses.ToArray(), use => use.Slot);
        var first = isSplit ? 0 : before;
        CollectionAssert.AreEqual(new[] { first, first + 1, first }, slots[before..]);
        var last = batches.Batches[^1];
        Assert.AreEqual(isSplit ? 2 : before + 2, last.PageCount);
        Assert.AreSame(pages[3], batches.Pages[last.FirstPage + first]);
        Assert.AreSame(pages[4], batches.Pages[last.FirstPage + first + 1]);
    }

    [TestMethod]
    public void ADrawWithTooManyImages_DoesNotHang()
    {
        // Nobody may add it, and there is no right result. The draws around it have all of their images.
        ImagePage[] pages = [.. Enumerable.Range(0, 5).Select(i => new ImagePage(i, new(8, 8), 1, isFloat: false, isShared: false))];
        var batches = new ImageBatches(2);
        batches.Begin();
        batches.Add(1, pages[0], 0, 1);
        for (var i = 0; i < pages.Length; i++)
        {
            batches.Add(5, pages[i], 1, 1);
        }
        batches.Add(6, pages[0], 2, 1);
        batches.Add(6, pages[1], 3, 1);
        batches.AddPass([s_all]);
        Assert.AreEqual(int.MaxValue, batches.Batches[^1].EndDraw);
        Assert.AreEqual(6, batches.Batches[^1].FirstDraw);
        CollectionAssert.AreEqual(new[] { 0, 1 }, Array.ConvertAll(batches.Uses[^2..].ToArray(), use => use.Slot));
    }

    [TestMethod]
    public void APageInTwoPasses_HasAPlaceInEachOfThem()
    {
        // The paint of each draw has the place of its own pass.
        ImagePage[] pages = [.. Enumerable.Range(0, 3).Select(i => new ImagePage(i, new(8, 8), 1, isFloat: false, isShared: false))];
        var batches = new ImageBatches(3);
        batches.Begin();
        batches.Add(0, pages[0], 0, 1);
        batches.Add(1, pages[1], 1, 1);
        batches.Add(2, pages[2], 2, 1);
        batches.Add(3, pages[1], 3, 1);
        Assert.AreEqual((0, 1), batches.AddPass([new(0, 2)]));
        Assert.AreEqual((1, 1), batches.AddPass([new(2, 4)]));
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 1 }, Array.ConvertAll(batches.Uses.ToArray(), use => use.Slot));
        batches.Add(4, pages[1], 4, 1);
        Assert.AreEqual((2, 1), batches.AddPass([new(4, 5)]));
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 1, 0 }, Array.ConvertAll(batches.Uses.ToArray(), use => use.Slot));
        Assert.AreSame(pages[1], batches.Pages[batches.Batches[2].FirstPage]);
    }

    [TestMethod]
    public void APageOfAnotherObject_GetsAPlace()
    {
        // A renderer that gives back its lists makes a new object, and keeps the pages with the images. One of them can come back much later.
        var page = new ImagePage(0, new(8, 8), 1, isFloat: false, isShared: false);
        for (var i = 0; i < 3; i++)
        {
            var batches = new ImageBatches(3);
            batches.Begin();
            batches.Add(0, page, 0, 1);
            batches.AddPass([s_all]);
            Assert.AreEqual(1, batches.Batches[0].PageCount);
            Assert.AreSame(page, batches.Pages.Single());
        }
    }
}
