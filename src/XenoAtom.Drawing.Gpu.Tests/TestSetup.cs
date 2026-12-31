// The tests have parameters of types that are internal in the backend for Metal, so their classes are internal too.
[assembly: DiscoverInternals]

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>What all tests of this project need before the first one.</summary>
[TestClass]
internal static class TestSetup
{
    /// <summary>The frames of all tests find a filter or a picture that reads something which it did not name.</summary>
    [AssemblyInitialize]
    public static void Initialize(TestContext _) => LayerPlan.ChecksSources = true;
}
