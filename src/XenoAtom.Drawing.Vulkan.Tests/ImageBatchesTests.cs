namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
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
                if (random.Next(3) > 0)
                {
                    batches.Add(draw, pages[random.Next(1 + random.Next(pages.Length))], draw, 1);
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
}
