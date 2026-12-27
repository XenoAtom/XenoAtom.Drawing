namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class ImageVersionsTests
{
    [TestMethod]
    public void EachNumber_HasItsVersion()
    {
        var versions = new ImageVersions<string>();
        var (a, b, other) = (versions.Add(1, 0.5, "a"), versions.Add(1, 0.25, "b"), versions.Add(2, 0.5, "other"));
        Assert.AreEqual(3, versions.Count);
        Assert.AreSame(a, versions.Find(1, 0.5));
        Assert.AreSame(b, versions.Find(1, 0.25));
        Assert.AreSame(other, versions.Find(2, 0.5));
        Assert.IsNull(versions.Find(1, 1));
        Assert.IsNull(versions.Find(3, 0.5));
        Assert.IsNull(versions.FindOldest(3));
    }

    [TestMethod]
    public void TheOldestVersion_CanGetAnotherNumber()
    {
        var versions = new ImageVersions<string>();
        var (a, b, c) = (versions.Add(1, 1, "a"), versions.Add(1, 2, "b"), versions.Add(1, 3, "c"));
        Assert.AreSame(a, versions.FindOldest(1));
        versions.Use(a, 1);
        Assert.AreSame(b, versions.FindOldest(1));
        versions.Use(b, 4);
        Assert.AreEqual(4, b.Number);
        Assert.AreSame(b, versions.Find(1, 4));
        Assert.IsNull(versions.Find(1, 2));
        Assert.AreSame(c, versions.FindOldest(1));
        versions.Remove(c);
        Assert.AreSame(a, versions.FindOldest(1));
        versions.Remove(a);
        versions.Remove(b);
        Assert.IsNull(versions.FindOldest(1));
        Assert.AreEqual(0, versions.Count);
        Assert.AreEqual("d", versions.Add(1, 4, "d").Value); // The image can come back
    }

    [TestMethod]
    public void AMovingNumber_AllocatesNothing()
    {
        var versions = new ImageVersions<string>();
        for (var i = 0; i < 20; i++)
        {
            versions.Add(1, i, "");
        }
        Move(20);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Move(200);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        var count = 0;
        foreach (var version in versions)
        {
            Assert.IsGreaterThanOrEqualTo(380, version.Number);
            count++;
        }
        Assert.AreEqual(20, count);

        void Move(int first)
        {
            for (var i = first; i < first + 200; i++)
            {
                versions.Use(versions.FindOldest(1)!, i);
            }
        }
    }
}
