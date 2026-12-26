namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What all tests of this project need before the first one.</summary>
[TestClass]
public static class TestSetup
{
    /// <summary>The frames of all tests find a filter or a picture that reads something which it did not name.</summary>
    [AssemblyInitialize]
    public static void Initialize(TestContext _) => LayerPlan.ChecksSources = true;
}
