using System.Diagnostics;
using XenoAtom.Drawing.Testing;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

[TestClass]
public sealed class ShapingLoopTests
{
    internal const string Argument = "marks-in-a-circle";

    [TestMethod]
    public void MarksInACircle_ComeToAnEnd()
    {
        if (hb_version_atleast(15, 1, 0) == 0)
        {
            Assert.Inconclusive("HarfBuzz 15.0 never ends here. See what to do for a newer one in Directory.Packages.props.");
        }

        // Nothing can stop a thread that hangs in native code, so this is another process.
        using var process = Process.Start("dotnet", [typeof(ShapingLoopTests).Assembly.Location, Argument]);
        var hasEnded = process.WaitForExit(TimeSpan.FromSeconds(60));
        if (!hasEnded)
        {
            process.Kill();
        }
        Assert.IsTrue(hasEnded, "HarfBuzz does not end.");
        Assert.AreEqual(0, process.ExitCode);
    }

    /// <summary>
    /// Shapes a text with a font that ties A to B, B to C, and C to A again, because its two rules skip other glyphs. The mark D stands on C, and HarfBuzz follows
    /// the ties from there to find its place. This is the font <c>CursiveCycle</c> of the tests of HarfBuzz.
    /// </summary>
    internal static void ShapeMarksInACircle()
    {
        const ushort rightToLeft = 1, ignoreMarks = 8;
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        using var shaper = new TextShaper();
        var glyphs = shaper.ShapeGlyphs("ABCD", 0, 4, new Font(FontFace.Load(data), 16), false, UnicodeScript.Latin, null).Glyphs;
        ushort a = (ushort)glyphs[0].Id, b = (ushort)glyphs[1].Id, c = (ushort)glyphs[2].Id, d = (ushort)glyphs[3].Id;

        // B and D are marks.
        var classes = FontBuilder.CreateWords(1, 0, 12, 0, 0, 0, /* From A on */ 1, a, 4, 1, 3, 1, 3);
        var places = FontBuilder.CreateLayout(
            "mark",
            FontBuilder.CreateLookup(3, rightToLeft, 1, 18, 3, 28, 28, 28, 28, 28, 28, /* The coverage */ 1, 3, a, b, c, /* The point of all */ 1, 100, 50),
            FontBuilder.CreateLookup(3, ignoreMarks, 1, 14, 2, 22, 22, 22, 22, /* The coverage */ 1, 2, a, c, /* The point of both */ 1, 100, 50),
            FontBuilder.CreateLookup(4, 0, 1, 12, 18, 1, 24, 36, /* The mark */ 1, 1, d, /* Its base */ 1, 1, c, /* Their points */ 1, 0, 6, 1, 100, 50, 1, 4, 1, 100, 50));
        var face = FontFace.Load(FontBuilder.WithTable(FontBuilder.WithTable(data, "GDEF", classes), "GPOS", places));
        Assert.AreEqual(4, shaper.Shape("ABCD", new(0, 4), new Font(face, 16), new ShapingOptions()).GlyphCount);
    }
}
