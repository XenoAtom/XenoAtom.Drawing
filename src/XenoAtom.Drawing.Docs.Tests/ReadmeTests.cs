namespace XenoAtom.Drawing.Docs.Tests;

[TestClass]
public class ReadmeTests
{
    /// <summary>The quick start of the readme is the sample, so that whoever copies it has a program that runs.</summary>
    [TestMethod]
    public void QuickStart_IsTheSample()
        => Assert.AreEqual(Repository.Read("samples/HelloDrawing/Program.cs").TrimEnd(), CodeExample.FromPage("readme.md").First().Text);
}
