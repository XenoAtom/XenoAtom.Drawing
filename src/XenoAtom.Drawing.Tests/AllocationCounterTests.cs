using System.Runtime;

namespace XenoAtom.Drawing.Testing;

/// <summary>What the tests that count the allocated bytes of a thread rely on. This file is a part of each test project.</summary>
[TestClass]
public class AllocationCounterTests
{
    [TestMethod]
    public void BackgroundCollections_AreOff()
        => Assert.AreEqual(GCLatencyMode.Batch, GCSettings.LatencyMode, "They change the counter of a thread that allocates nothing: see src/Directory.Build.props");
}
