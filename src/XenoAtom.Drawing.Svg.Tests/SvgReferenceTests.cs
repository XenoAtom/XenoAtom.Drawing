using XenoAtom.Drawing.Testing.Svg;

namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>Draws the files of web-platform-tests, and compares each one with its reference.</summary>
[TestClass]
public sealed class SvgReferenceTests
{
    [TestMethod]
    public void Files_LookAsTheirReferences()
    {
        // XENOATOM_DRAWING_SVG_OUTPUT is a folder for all results and for pictures of what differs, here in the folder "Wpt"
        var folder = Environment.GetEnvironmentVariable("XENOATOM_DRAWING_SVG_OUTPUT");
        var results = SvgReferenceSuite.Run(folder is null ? null : Directory.CreateDirectory(Path.Combine(folder, "Wpt")).FullName);
        Assert.AreEqual("", string.Join(Environment.NewLine, results.Where(result => result.Outcome == SvgOutcome.Different).Select(result => $"{result.Name}: {result.Text}")));

        // Without the counts, nobody would see that the reader gives up a file
        int Count(SvgOutcome outcome) => results.Count(result => result.Outcome == outcome);
        Assert.AreEqual((296, 25, 102), (Count(SvgOutcome.Same), Count(SvgOutcome.Explained), Count(SvgOutcome.NotSupported)));
    }
}
