using System.Reflection;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class AssemblyTests
{
    [TestMethod]
    public void Primitives_DependOnlyOnTheBaseLibraries()
    {
        var assembly = Assembly.Load("XenoAtom.Drawing.Primitives");
        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            Assert.IsTrue(reference.Name!.StartsWith("System.", StringComparison.Ordinal), $"The library must not depend on {reference.Name}.");
        }
    }
}
