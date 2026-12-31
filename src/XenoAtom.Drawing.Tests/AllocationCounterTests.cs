using System.Runtime;

namespace XenoAtom.Drawing.Testing;

/// <summary>What the tests that count the allocated bytes of a thread rely on. This file is a part of each test project.</summary>
[TestClass]
[TestCategory("Part1")]
public class AllocationCounterTests
{
    [TestMethod]
    public void BackgroundCollections_AreOff()
        => Assert.AreEqual(GCLatencyMode.Batch, GCSettings.LatencyMode, "They change the counter of a thread that allocates nothing: see src/Directory.Build.props");

    [TestMethod]
    public void ThreadsOfThePool_StayAlive()
        => Assert.AreEqual("-1", AppContext.GetData("System.Threading.ThreadPool.ThreadsToKeepAlive")?.ToString(), "Starting one again allocates in the thread that has work for it: see src/Directory.Build.props");
}
