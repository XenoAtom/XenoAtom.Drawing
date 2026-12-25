using System.Reflection;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class AssemblyTests
{
    [TestMethod]
    public void Primitives_DependOnlyOnTheBaseLibrariesAndCollections()
    {
        var assembly = Assembly.Load("XenoAtom.Drawing.Primitives");
        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            var isAllowed = reference.Name!.StartsWith("System.", StringComparison.Ordinal) || reference.Name == "XenoAtom.Collections";
            Assert.IsTrue(isAllowed, $"The library must not depend on {reference.Name}.");
        }
    }
}
