using System.Reflection;
using XenoAtom.Drawing.MetalShaderGenerator;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests what the generator in <c>eng/metal</c> has written.</summary>
[TestClass]
[TestCategory("Part1")]
internal sealed class CompiledShadersTests
{
    [TestMethod]
    public void Shaders_AreThoseOfTheSources()
    {
        var folder = typeof(CompiledShadersTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(attribute => attribute.Key == "ShaderFolder").Value!;
        if (!Directory.Exists(folder))
        {
            Assert.Inconclusive("The sources are not on this computer.");
        }
        Assert.AreEqual(CompiledShaders.SourceHash, ShaderSources.GetHash(folder), "A shader has changed: run the generator, as eng/metal/readme.md says.");
    }
}
