using System.Globalization;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

/// <summary>Compares the tables with the files of Unicode, for all code points. Nothing here is shared with the generator.</summary>
/// <remarks>Where Unicode has a property in two files, the generator reads one and these tests the other.</remarks>
[TestClass]
public sealed class UnicodeDataTests
{
    private const int CodePointCount = 0x110000;

    [TestMethod]
    public void BidiClass_IsThatOfTheFile() =>
        Check("DerivedBidiClass.txt", "bc", properties => properties.BidiClass.ToString());

    [TestMethod]
    public void GraphemeBreak_IsThatOfTheFile() =>
        Check("GraphemeBreakProperty.txt", null, properties => properties.GraphemeBreak.ToString());

    [TestMethod]
    public void WordBreak_IsThatOfTheFile() =>
        Check("WordBreakProperty.txt", null, properties => properties.WordBreak.ToString());

    [TestMethod]
    public void Script_IsThatOfTheFile() =>
        Check("Scripts.txt", null, properties => properties.Script.ToString());

    [TestMethod]
    public void SentenceBreak_IsThatOfTheFile() =>
        Check("SentenceBreakProperty.txt", null, properties => properties.SentenceBreak.ToString());

    [TestMethod]
    public void VerticalOrientation_IsThatOfTheFile() =>
        Check("VerticalOrientation.txt", null, properties => properties.VerticalOrientation.ToString());

    [TestMethod]
    public void Joining_IsThatOfTheFile()
    {
        var types = ReadValues("DerivedJoiningType.txt", "jt");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var expected = types[codePoint] switch { "U" => JoiningKind.None, "T" => JoiningKind.Transparent, _ => JoiningKind.Joins };
            Assert.AreEqual(expected, UnicodeData.GetProperties(codePoint).Joining, $"U+{codePoint:X4}");
        }
        Assert.AreEqual(JoiningKind.None, UnicodeData.GetProperties(0x200C).Joining);
        Assert.AreEqual(JoiningKind.Joins, UnicodeData.GetProperties(0x200D).Joining);
        Assert.AreEqual(JoiningKind.Transparent, UnicodeData.GetProperties(0x200E).Joining);
    }

    [TestMethod]
    public void IsLetter_IsThatOfTheFile()
    {
        var categories = ReadValues("DerivedGeneralCategory.txt", "gc");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            Assert.AreEqual(categories[codePoint][0] == 'L', UnicodeData.GetProperties(codePoint).IsLetter, $"U+{codePoint:X4}");
        }
    }

    [TestMethod]
    public void AnEnclosingMark_MakesACharacterStandUpright()
    {
        var categories = ReadValues("DerivedGeneralCategory.txt", "gc");
        var isUpright = new bool[3];
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            if (categories[codePoint][0] == 'M')
            {
                TextAnalysis.GetUprights("a" + char.ConvertFromUtf32(codePoint), isUpright);
                Assert.AreEqual(categories[codePoint] == "Me", isUpright[0], $"U+{codePoint:X4}");
            }
        }
    }

    [TestMethod]
    public void LineBreakGroup_HasTheCharactersThatCssNames()
    {
        var classes = ReadValues("DerivedLineBreak.txt", "lb");
        var widths = ReadValues("DerivedEastAsianWidth.txt", "ea");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var expected = codePoint switch
            {
                0x3005 or 0x303B or 0x309D or 0x309E or 0x30FD or 0x30FE => LineBreakGroup.IterationMark,
                0x30FB or 0xFF1A or 0xFF1B or 0xFF65 or 0x203C or 0x2047 or 0x2048 or 0x2049 or 0xFF01 or 0xFF1F => LineBreakGroup.CenteredPunctuation,
                0x301C or 0x30A0 => LineBreakGroup.EastAsianHyphen,
                0x2010 or 0x2013 => LineBreakGroup.Hyphen,
                '!' or '/' or '|' => LineBreakGroup.KeepsLetter,
                _ when classes[codePoint] == "CJ" => LineBreakGroup.SmallKana,
                _ when classes[codePoint] is "PR" or "PO" && widths[codePoint] is "A" or "F" or "W" => LineBreakGroup.WideAffix,
                _ => LineBreakGroup.None,
            };
            Assert.AreEqual(expected, UnicodeData.GetProperties(codePoint).LineBreakGroup, $"U+{codePoint:X4}");
        }
    }

    /// <summary>The numbers are in programs that were compiled with an older version, so a new version of Unicode only adds some at the end.</summary>
    [TestMethod]
    public void Scripts_KeepTheirNumbers()
    {
        const string Names =
            "Common Inherited Unknown Adlam Ahom AnatolianHieroglyphs Arabic Armenian Avestan Balinese Bamum BassaVah Batak Bengali BeriaErfe Bhaiksuki "
        + "Bopomofo Brahmi Braille Buginese Buhid CanadianAboriginal Carian CaucasianAlbanian Chakma Cham Cherokee Chorasmian Coptic Cuneiform Cypriot "
        + "CyproMinoan Cyrillic Deseret Devanagari DivesAkuru Dogra Duployan EgyptianHieroglyphs Elbasan Elymaic Ethiopic Garay Georgian Glagolitic "
        + "Gothic Grantha Greek Gujarati GunjalaGondi Gurmukhi GurungKhema Han Hangul HanifiRohingya Hanunoo Hatran Hebrew Hiragana ImperialAramaic "
        + "InscriptionalPahlavi InscriptionalParthian Javanese Jurchen Kaithi Kannada Katakana Kawi KayahLi Kharoshthi KhitanSmallScript Khmer Khojki "
        + "Khudawadi KiratRai Lao Latin Lepcha Limbu LinearA LinearB Lisu Lycian Lydian Mahajani Makasar Malayalam Mandaic Manichaean Marchen "
        + "MasaramGondi Medefaidrin MeeteiMayek MendeKikakui MeroiticCursive MeroiticHieroglyphs Miao Modi Mongolian Mro Multani Myanmar Nabataean "
        + "NagMundari Nandinagari NewTaiLue Newa Nko Nushu NyiakengPuachueHmong Ogham OlChiki OlOnal OldHungarian OldItalic OldNorthArabian OldPermic "
        + "OldPersian OldSogdian OldSouthArabian OldTurkic OldUyghur Oriya Osage Osmanya PahawhHmong Palmyrene PauCinHau PhagsPa Phoenician "
        + "ProtoCuneiform PsalterPahlavi Rejang Runic Samaritan Saurashtra Seal Sharada Shavian Siddham Sidetic SignWriting Sinhala Sogdian "
        + "SoraSompeng Soyombo Sundanese Sunuwar SylotiNagri Syriac Tagalog Tagbanwa TaiLe TaiTham TaiViet TaiYo Takri Tamil Tangsa Tangut Telugu "
        + "Thaana Thai Tibetan Tifinagh Tirhuta Todhri TolongSiki Toto TuluTigalari Ugaritic Vai Vithkuqi Wancho WarangCiti Yezidi Yi ZanabazarSquare ";
        var names = Names.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        CollectionAssert.AreEqual(names, Enum.GetNames<UnicodeScript>().Take(names.Length).ToArray());
        CollectionAssert.AreEqual(Enumerable.Range(0, UnicodeData.ScriptCount).ToArray(), Enum.GetValues<UnicodeScript>().Select(static script => (int)script).ToArray());
    }

    [TestMethod]
    public void EastAsianWidth_IsThatOfTheFile()
    {
        var expected = ReadValues("DerivedEastAsianWidth.txt", "ea");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            Assert.AreEqual(expected[codePoint] is "F" or "W" or "H", UnicodeData.GetProperties(codePoint).IsEastAsian, $"U+{codePoint:X4}");
        }
    }

    [TestMethod]
    public void LineBreak_IsThatOfTheFileAfterRule1()
    {
        var classes = ReadValues("DerivedLineBreak.txt", "lb");
        var categories = ReadValues("DerivedGeneralCategory.txt", "gc");
        var emoji = ReadSet("emoji-data.txt", "Extended_Pictographic");
        var prevowels = ReadSet("PropList.txt", "Logical_Order_Exception");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var isMark = categories[codePoint] is "Mn" or "Mc";
            var isFutureEmoji = categories[codePoint] == "Cn" && emoji[codePoint];
            var expected = classes[codePoint];
            if (expected == "SA")
            {
                expected = isMark ? "CM" : prevowels[codePoint] ? "SAPrevowel" : "SA";
            }
            else if (expected is "AI" or "SG" or "XX" or "AL")
            {
                expected = codePoint == 0x25CC ? "DottedCircle" : isFutureEmoji ? "ALPictographic" : "AL";
            }
            else if (expected == "CJ")
            {
                expected = "NS";
            }
            else if (expected == "QU")
            {
                expected += categories[codePoint] == "Pi" ? "Initial" : categories[codePoint] == "Pf" ? "Final" : "";
            }
            else if (isFutureEmoji)
            {
                Assert.IsTrue(expected is "ID" or "EB", $"U+{codePoint:X4}: rule LB30b needs a class of its own for {expected}");
                expected = "EB";
            }
            Assert.AreEqual(expected, UnicodeData.GetProperties(codePoint).LineBreak.ToString(), $"U+{codePoint:X4}");
        }
    }

    [TestMethod]
    public void PropertiesOfRule9cAnd11_AreThoseOfTheFiles()
    {
        var conjunctBreaks = Enumerable.Repeat("None", CodePointCount).ToArray();
        foreach (var fields in ReadFields("DerivedCoreProperties.txt").Where(fields => fields[1] == "InCB"))
        {
            Fill(conjunctBreaks, fields[0], fields[2]);
        }
        var emoji = ReadSet("emoji-data.txt", "Extended_Pictographic");
        var presentations = ReadSet("emoji-data.txt", "Emoji_Presentation");
        var allEmoji = ReadSet("emoji-data.txt", "Emoji");
        var modifierBases = ReadSet("emoji-data.txt", "Emoji_Modifier_Base");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var properties = UnicodeData.GetProperties(codePoint);
            Assert.AreEqual(conjunctBreaks[codePoint], properties.IndicConjunctBreak.ToString(), $"U+{codePoint:X4}");
            Assert.AreEqual(emoji[codePoint], properties.IsExtendedPictographic, $"U+{codePoint:X4}");
            Assert.AreEqual(presentations[codePoint], properties.IsEmojiPresentation, $"U+{codePoint:X4}");
            Assert.AreEqual(allEmoji[codePoint], properties.IsEmoji, $"U+{codePoint:X4}");
            Assert.AreEqual(modifierBases[codePoint], properties.IsEmojiModifierBase, $"U+{codePoint:X4}");
        }
    }

    [TestMethod]
    public void CanHang_IsForSpacesAndInvisibleCharacters()
    {
        var bidiClasses = ReadValues("DerivedBidiClass.txt", "bc");
        var lineBreaks = ReadValues("DerivedLineBreak.txt", "lb");
        var categories = ReadValues("DerivedGeneralCategory.txt", "gc");
        var ignorables = ReadSet("DerivedCoreProperties.txt", "Default_Ignorable_Code_Point");
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var isSpace = bidiClasses[codePoint] is "WS" or "S" or "B" && lineBreaks[codePoint] != "GL";
            var isInvisible = ignorables[codePoint] && codePoint is not (0xAD or 0x115F or 0x1160 or 0x3164 or 0xFFA0);
            Assert.AreEqual(isSpace || isInvisible, UnicodeData.GetProperties(codePoint).CanHang, $"U+{codePoint:X4}");
        }
        foreach (var control in ReadSet("PropList.txt", "Bidi_Control").Index().Where(static character => character.Item))
        {
            Assert.IsTrue(UnicodeData.GetProperties(control.Index).CanHang, $"U+{control.Index:X4}");
        }
        Assert.IsTrue(new[] { ' ', '\t', '\n', '\u2028', '\u3000', '\u200B', '\uFE0F' }.All(static character => UnicodeData.GetProperties(character).CanHang));
        Assert.IsFalse(new[] { 'a', '\u00A0', '\u00AD', '\u0301', '\uD83D' }.Any(static character => UnicodeData.GetProperties(character).CanHang));

        // Each unit of a text is asked. The first one of a pair decides.
        var properties = new CharacterProperties[4];
        UnicodeData.GetProperties("\U000E0001\U0001F600", properties);
        CollectionAssert.AreEqual(new[] { true, true, false, true }, properties.Select(static character => character.CanHang).ToArray());
    }

    [TestMethod]
    public void Brackets_AreThoseOfTheFile()
    {
        var brackets = ReadFields("BidiBrackets.txt").ToDictionary(fields => ParseCodePoint(fields[0]), fields => (Partner: ParseCodePoint(fields[1]), Type: fields[2]));
        Assert.IsNotEmpty(brackets);
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var properties = UnicodeData.GetProperties(codePoint);
            if (brackets.TryGetValue(codePoint, out var bracket))
            {
                Assert.IsLessThan(0x10000, codePoint, "The code reads brackets from one UTF-16 unit.");
                Assert.AreEqual(bracket.Partner, codePoint + properties.BracketOffset, $"U+{codePoint:X4}");
                Assert.AreEqual(bracket.Type == "o", properties.IsOpeningBracket, $"U+{codePoint:X4}");
            }
            else
            {
                Assert.AreEqual(0, properties.BracketOffset, $"U+{codePoint:X4}");
                Assert.IsFalse(properties.IsOpeningBracket, $"U+{codePoint:X4}");
            }
        }
    }

    [TestMethod]
    public void ScriptExtensions_AreThoseOfTheFile()
    {
        var codes = ReadFields("PropertyValueAliases.txt").Where(fields => fields[0] == "sc").ToDictionary(fields => fields[2].Replace("_", ""), fields => fields[1]);
        var expected = new string[CodePointCount];
        foreach (var fields in ReadFields("ScriptExtensions.txt"))
        {
            Fill(expected, fields[0], string.Join(' ', fields[1].Split(' ').Order(StringComparer.Ordinal)));
        }
        var sets = new Dictionary<int, string>();
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            var set = UnicodeData.GetProperties(codePoint).ScriptExtensions;
            if (!sets.TryGetValue(set, out var actual))
            {
                actual = string.Join(' ', UnicodeData.GetScriptExtensions(set).ToArray().Select(script => codes[script.ToString()]).Order(StringComparer.Ordinal));
                sets.Add(set, actual);
            }
            Assert.AreEqual(expected[codePoint] ?? "", actual, $"U+{codePoint:X4}");
        }

        foreach (var script in Enum.GetValues<UnicodeScript>())
        {
            var tag = UnicodeData.GetScriptTag(script);
            Assert.AreEqual(codes[script.ToString()], $"{(char)(tag >> 24)}{(char)(tag >> 16 & 0xFF)}{(char)(tag >> 8 & 0xFF)}{(char)(tag & 0xFF)}");
        }
    }

    [TestMethod]
    public void GetProperties_OfText_HasOneValueForEachUnit()
    {
        const string Text = "a\U0001F600\uD83D\uDE00\uDE00\uD83Db\uD83D";
        var properties = UnicodeTestFile.GetProperties(Text);
        int[] expected = ['a', 0x1F600, -1, 0x1F600, -1, 0xDE00, 0xD83D, 'b', 0xD83D];
        for (var i = 0; i < Text.Length; i++)
        {
            Assert.AreEqual(expected[i] < 0, properties[i].IsTrailingUnit, $"{i}");
            if (expected[i] >= 0)
            {
                Assert.AreEqual(UnicodeData.GetProperties(expected[i]).Bits, properties[i].Bits, $"{i}");
            }
        }
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(CodePointCount)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void GetProperties_RefusesWhatIsNoCodePoint(int codePoint) =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnicodeData.GetProperties(codePoint));

    private static void Check(string file, string? property, Func<CharacterProperties, string> getValue)
    {
        var expected = ReadValues(file, property);
        for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
        {
            Assert.AreEqual(expected[codePoint], getValue(UnicodeData.GetProperties(codePoint)), $"U+{codePoint:X4}");
        }
    }

    // The lines "@missing" have the long names of the values, and the others mostly the short ones.
    private static string[] ReadValues(string file, string? property)
    {
        var aliases = property is null
            ? []
            : ReadFields("PropertyValueAliases.txt").Where(fields => fields[0] == property).ToDictionary(fields => fields[2], fields => fields[1]);
        var values = new string[CodePointCount];
        const string Missing = "# @missing:";
        foreach (var line in UnicodeTestFile.ReadAllLines(file).Where(line => line.StartsWith(Missing, StringComparison.Ordinal)))
        {
            Apply(line[Missing.Length..].Split(';', StringSplitOptions.TrimEntries));
        }
        foreach (var fields in ReadFields(file))
        {
            Apply(fields);
        }
        return values;

        void Apply(string[] fields) => Fill(values, fields[0], aliases.GetValueOrDefault(fields[1], fields[1]).Replace("_", ""));
    }

    private static bool[] ReadSet(string file, string property)
    {
        var set = new bool[CodePointCount];
        foreach (var fields in ReadFields(file).Where(fields => fields[1] == property))
        {
            Fill(set, fields[0], true);
        }
        return set;
    }

    private static IEnumerable<string[]> ReadFields(string file) =>
        UnicodeTestFile.ReadLines(file).Select(line => line.Split(';', StringSplitOptions.TrimEntries));

    private static void Fill<T>(T[] values, string range, T value)
    {
        var separator = range.IndexOf("..", StringComparison.Ordinal);
        var first = ParseCodePoint(separator < 0 ? range : range[..separator]);
        var last = separator < 0 ? first : ParseCodePoint(range[(separator + 2)..]);
        values.AsSpan(first..(last + 1)).Fill(value);
    }

    private static int ParseCodePoint(string value) => int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
