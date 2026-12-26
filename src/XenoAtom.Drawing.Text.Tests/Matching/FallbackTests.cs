using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Matching;

[TestClass]
public sealed class FallbackTests
{
    private const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

    private static readonly FontFace[] s_faces = [.. TestFonts.All.Select(GetFace)];
    private static readonly FontCollection s_all = FontCollection.FromFaces(s_faces);

    [TestMethod]
    [DataRow("\u0633\u0644\u0627\u0645", TestFonts.Arabic)]
    [DataRow("\u0628\u0650", TestFonts.Arabic)]
    [DataRow("\u05E9\u05C1\u05B8", TestFonts.Hebrew)]
    [DataRow("\u0915\u094D\u0937", TestFonts.Devanagari)]
    [DataRow("\u0E17\u0E35\u0E48", TestFonts.Thai)]
    [DataRow("\u65E5\u672C\u8A9E", TestFonts.Japanese)]
    [DataRow("\u304B\u3099", TestFonts.Japanese)]
    [DataRow(Family, TestFonts.EmojiLayers)]
    [DataRow("\U0001F44D\U0001F3FB", TestFonts.EmojiLayers)]
    [DataRow("\U0001F1EB\U0001F1F7", TestFonts.EmojiLayers)]
    [DataRow("e\u0301", TestFonts.NotoSans)]
    [DataRow("\u0301", TestFonts.NotoSans)]
    public void Find_GivesAFontThatHasTheWholeText(string text, string expected)
    {
        // No font has all of them, so the one that asks is one without the text.
        var asking = expected == TestFonts.NotoSans ? TestFonts.Thai : TestFonts.NotoSans;
        var font = Find(s_all, text, new Font(GetFace(asking), 16));
        Assert.IsNotNull(font);
        Assert.AreSame(GetFace(expected), font.Face);
    }

    [TestMethod]
    public void Find_KeepsTheSizeTheFeaturesAndTheStyle()
    {
        var font = new Font(GetFace(TestFonts.NotoSans), 21.5, new FontOptions { Variations = [new("wght", 650)], Features = [new("kern", 0)] });
        var found = Find(s_all, "\u0633\u0644\u0627\u0645", font);
        Assert.IsNotNull(found);
        Assert.AreEqual(21.5, found.Size);
        Assert.AreEqual(new FontFeature("kern", 0), found.Options.Features.ToArray().Single());
        Assert.AreEqual((FontWeight)650, found.Style.Weight);
    }

    [TestMethod]
    public void Find_TakesADigitFromAFontForText_AndAKeycapFromAFontForEmoji()
    {
        var collection = FontCollection.FromFaces(GetFace(TestFonts.EmojiLayers), GetFace(TestFonts.NotoSans));
        var font = new Font(FontFace.Load(FontBuilder.WithoutTables(ReadFont(TestFonts.Hebrew), "cmap")), 16);
        Assert.AreSame(GetFace(TestFonts.NotoSans), Find(collection, "1", font)?.Face);
        Assert.AreSame(GetFace(TestFonts.EmojiLayers), Find(collection, "1\uFE0F\u20E3", font)?.Face);
    }

    [TestMethod]
    public void Find_LetsTheShaperDecideAboutASequence()
    {
        // Without its table GSUB, the font has a man, a woman and a girl, but not the family.
        var parts = FontFace.Load(FontBuilder.WithoutTables(ReadFont(TestFonts.EmojiLayers), "GSUB"));
        var whole = GetFace(TestFonts.EmojiBitmaps);
        var font = new Font(GetFace(TestFonts.NotoSans), 16);
        Assert.AreSame(whole, Find(FontCollection.FromFaces(parts, whole), Family, font)?.Face);
        Assert.AreSame(whole, Find(FontCollection.Combine(FontCollection.FromFaces(parts), FontCollection.FromFaces(whole)), Family, font)?.Face);

        // The parts are better than nothing, and right for a single one.
        Assert.AreSame(parts, Find(FontCollection.FromFaces(parts), Family, font)?.Face);
        Assert.AreSame(parts, Find(FontCollection.FromFaces(parts, whole), "\U0001F468", font)?.Face);
    }

    [TestMethod]
    [DataRow("ja", "Noto Sans JP")]
    [DataRow("ja-JP", "Noto Sans JP")]
    [DataRow("ko", "Noto Sans KR")]
    [DataRow("zh", "Noto Sans SC")]
    [DataRow("zh-Hans-HK", "Noto Sans SC")]
    [DataRow("zh-CN-x-HK", "Noto Sans SC")]
    [DataRow("zh-TW-x-Hans", "Noto Sans TC")]
    [DataRow("zh-Hant", "Noto Sans TC")]
    [DataRow("zh-tw", "Noto Sans TC")]
    [DataRow("zh-HK", "Noto Sans HK")]
    [DataRow("zh-Hant-HK", "Noto Sans HK")]
    [DataRow("yue", "Noto Sans HK")]
    [DataRow("jam", "Noto Sans SC")]
    [DataRow("en", "Noto Sans SC")]
    [DataRow("", "Noto Sans SC")]
    [DataRow(null, "Noto Sans SC")]
    public void Find_ChoosesTheFontForHanWithTheLanguage(string? language, string expected)
    {
        var han = ReadFont(TestFonts.Japanese);
        string[] families = ["Another Font", "Noto Sans HK", "Noto Sans KR", "Noto Sans TC", "Noto Sans JP", "Noto Sans SC"];
        var collection = FontCollection.FromFaces([.. families.Select(family => FontFace.Load(FontBuilder.WithStyle(han, family)))]);
        Assert.AreEqual(expected, Find(collection, "\u6587\u5B57", new Font(GetFace(TestFonts.NotoSans), 16), language)?.Face.FamilyName);
    }

    [TestMethod]
    public void Find_TakesTheNearestStyle_WhenNoFamilyIsKnown()
    {
        var thai = ReadFont(TestFonts.Thai);
        var light = FontFace.Load(FontBuilder.WithStyle(thai, "First", 300));
        var bold = FontFace.Load(FontBuilder.WithStyle(thai, "Second", 700));
        var collection = FontCollection.FromFaces(light, bold);
        var face = GetFace(TestFonts.NotoSans);
        Assert.AreSame(light, Find(collection, "\u0E17", new Font(face, 16))?.Face);
        Assert.AreSame(bold, Find(collection, "\u0E17", new Font(face, 16, new FontOptions { Variations = [new("wght", 800)] }))?.Face);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("\u200D\uFE0F")]
    [DataRow("\n")]
    [DataRow("\u10A0")]
    [DataRow("\U0010FFFF")]
    [DataRow("\u05D0\u0E17")]
    public void Find_GivesNothing_WhenNoFontHasTheText(string text)
        => Assert.IsNull(Find(s_all, text, new Font(GetFace(TestFonts.NotoSans), 16)));

    [TestMethod]
    public void Find_ShowsHalfOfAPairAsTheReplacementCharacter()
    {
        var font = new Font(GetFace(TestFonts.Thai), 16);
        Assert.IsFalse(font.Face.HasCharacter(0xFFFD));
        foreach (var half in new[] { '\uD83D', '\uDC68' })
        {
            Assert.AreSame(GetFace(TestFonts.NotoSans), Find(s_all, half.ToString(), font)?.Face);
        }
    }

    [TestMethod]
    [DataRow(0xE000)]
    [DataRow(0xF8FF)]
    [DataRow(0xF0000)]
    [DataRow(0x10FFFD)]
    public void Find_GivesNothingForPrivateUse(int character)
    {
        var icons = FontFace.Load(FontBuilder.WithTable(ReadFont(TestFonts.Thai), "cmap", FontBuilder.CreateCharacters((character, 5), ('a', 6))));
        Assert.IsTrue(icons.HasCharacter(character));
        var font = new Font(GetFace(TestFonts.Hebrew), 16);
        Assert.AreSame(icons, Find(FontCollection.FromFaces(icons), "a", font)?.Face);
        Assert.IsNull(Find(FontCollection.FromFaces(icons), char.ConvertFromUtf32(character), font));
    }

    [TestMethod]
    public void Find_DoesNotDependOnEarlierQuestions()
    {
        string[] texts = [Family, "\u0633", "1", "\u05D0", "\u0E17", "\u65E5", "\u10A0", "\U0001F1EB", "\u0915\u094D\u0937"];
        var font = new Font(GetFace(TestFonts.NotoSans), 16);
        var forward = texts.Select(text => Find(FontCollection.FromFaces(s_faces), text, font)?.Face).ToArray();
        var shared = FontCollection.FromFaces(s_faces);
        var backward = texts.Reverse().Select(text => Find(shared, text, font)?.Face).Reverse().ToArray();
        CollectionAssert.AreEqual(forward, backward);
    }

    [TestMethod]
    public void Find_TakesAnyText()
    {
        var random = new Random(20261225);
        string[] pieces = ["a", "\u0301", "\u200D", "\uFE0F", "\uFE0E", "\U0001F468", "\U0001F3FB", "\U0001F1EB", "\uD83D", "\uDC68", "\u0633", "\u65E5", "\r\n", "\0"];
        var font = new Font(GetFace(TestFonts.Thai), 16);
        using var shaper = new TextShaper();
        for (var i = 0; i < 2000; i++)
        {
            var text = new StringBuilder();
            for (var length = random.Next(1, i % 100 == 0 ? 100 : 8); length > 0; length--)
            {
                text.Append(pieces[random.Next(pieces.Length)]);
            }

            var found = s_all.FindFallback(text.ToString(), font, null, shaper);
            if (found is not null)
            {
                Assert.IsFalse(shaper.Shape(text.ToString(), 0, text.Length, found, false, UnicodeScript.Common, null).HasMissingGlyphs, text.ToString());
            }
        }
    }

    [TestMethod]
    public void KnownFamilies_HaveAListForEachScript()
    {
        foreach (var script in Enum.GetValues<UnicodeScript>())
        {
            foreach (var family in KnownFamilies.GetScript(script, null))
            {
                Assert.AreNotEqual("", family.Trim(), script.ToString());
            }
        }
        CollectionAssert.Contains(KnownFamilies.GetScript(UnicodeScript.OldItalic, null).ToArray(), "Noto Sans Old Italic");
        CollectionAssert.Contains(KnownFamilies.GetScript(UnicodeScript.PhagsPa, null).ToArray(), "Noto Sans PhagsPa");
    }

    private static Font? Find(FontCollection collection, string text, Font font, string? language = null)
    {
        using var shaper = new TextShaper();
        return collection.FindFallback(text, font, language, shaper);
    }

    private static FontFace GetFace(string font) => Shaping.ShapingCase.GetFace(font);

    private static byte[] ReadFont(string font) => File.ReadAllBytes(TestFonts.GetPath(font));
}
